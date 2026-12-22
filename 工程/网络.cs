using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Threading;
using System.Linq;

static class Driver
{
    // 独立库名避免运行时按应用目录优先再次加载同名 DLL。
    internal const string Lib="NetworkController.WinDivert.dll";
    [DllImport(Lib,SetLastError=true)] internal static extern IntPtr WinDivertOpen(string filter,int layer,short priority,ulong flags);
    [DllImport(Lib,SetLastError=true)] internal static extern bool WinDivertRecv(IntPtr h,IntPtr packet,int capacity,out int length,[Out] byte[] addr);
    [DllImport(Lib,SetLastError=true)] internal static extern bool WinDivertSend(IntPtr h,byte[] packet,int length,IntPtr sent,byte[] addr);
    [DllImport(Lib)] internal static extern bool WinDivertShutdown(IntPtr h,int how);
    [DllImport(Lib)] internal static extern bool WinDivertClose(IntPtr h);
    [DllImport(Lib)] internal static extern bool WinDivertHelperCompileFilter(string filter,int layer,IntPtr obj,int size,IntPtr err,IntPtr pos);
    [DllImport(Lib)] internal static extern bool WinDivertHelperParsePacket(IntPtr packet,int length,IntPtr ip,IntPtr ipv6,out byte proto,IntPtr icmp,IntPtr icmp6,out IntPtr tcp,out IntPtr udp,out IntPtr payload,out int size,IntPtr next,IntPtr rest);
    [DllImport(Lib)] internal static extern bool WinDivertHelperCalcChecksums(byte[] packet,int length,[In,Out] byte[] addr,ulong flags);
}
sealed class Rules
{
    public int Pid,Direction,Delay,Jitter,Rate,Burst;
    public double Loss,Duplicate,Shuffle,Corrupt;
    public string Filter
    {
        get { return "!loopback"+(Pid==0?"":" and (tcp or udp)")+(Direction==1?" and outbound":Direction==2?" and inbound":""); }
    }
}
sealed class Engine : IDisposable
{
    sealed class Packet { public byte[] Data,Address; }
    readonly Rules rules;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly Random random=new Random();
    readonly Owners[] tables={new Owners(true,false),new Owners(false,false),new Owners(true,true),new Owners(false,true)};
    readonly SortedDictionary<long,Queue<Packet>> pending=new SortedDictionary<long,Queue<Packet>>();
    readonly object gate=new object();
    readonly AutoResetEvent changed=new AutoResetEvent(false);
    long bytes,nextSend;
    int queued;
    volatile bool closing;
    public volatile string Error;
    public long Seen,Dropped,Sent,Failed;
    public volatile bool Offline;
    IntPtr handle;
    Thread receiver,sender;
    public Engine(Rules settings,bool offline) { rules=settings; Offline=offline; }
    public void Start()
    {
        DriverFiles.Prepare();
        handle=Driver.WinDivertOpen(rules.Filter,0,0,0);
        if(handle==new IntPtr(-1))
        {
            int code=Marshal.GetLastWin32Error();
            handle=IntPtr.Zero;
            throw new Exception("网络驱动启动失败，系统错误 "+code+"。请检查管理员权限、驱动文件和安全软件的拦截记录。");
        }
        sender=new Thread(SendLoop){IsBackground=true};
        receiver=new Thread(ReceiveLoop){IsBackground=true};
        sender.Start();
        receiver.Start();
    }
    public void Switch(bool offline)
    {
        lock(gate)
        {
            Offline=offline;
            // 切断时清空待发包，恢复后不重放断网前的旧数据。
            if(offline)
            {
                Interlocked.Add(ref Dropped,queued);
                pending.Clear();
                queued=0;
                bytes=nextSend=0;
            }
        }
        changed.Set();
    }
    void Send(byte[] data,int length,byte[] addr)
    {
        if(closing) { return; }
        bool ok=Driver.WinDivertSend(handle,data,length,IntPtr.Zero,addr);
        if(ok) { Interlocked.Increment(ref Sent); }
        else
        {
            Interlocked.Increment(ref Failed);
            if(Failed>=20 && Failed*10>Sent) { Error="连续出现发包错误，控制已停止。"; }
        }
    }
    void ReceiveLoop()
    {
        const int capacity=65575;
        byte[] data=new byte[capacity],addr=new byte[80];
        GCHandle pinned=GCHandle.Alloc(data,GCHandleType.Pinned);
        IntPtr start=pinned.AddrOfPinnedObject(),nil=IntPtr.Zero;
        try
        {
            while(!closing && Error==null)
            {
                int length;
                bool received=Driver.WinDivertRecv(handle,start,capacity,out length,addr);
                if(closing) { break; }
                if(!received) { throw new Exception("接收网络包失败，系统错误 "+Marshal.GetLastWin32Error()); }
                int offset=0,size=0;
                if(rules.Pid!=0 || rules.Corrupt>0)
                {
                    IntPtr tcp,udp,payload;
                    byte protocol;
                    bool parsed=Driver.WinDivertHelperParsePacket(start,length,nil,nil,out protocol,nil,nil,out tcp,out udp,out payload,out size,nil,nil);
                    if(!parsed || (tcp==nil && udp==nil))
                    {
                        if(rules.Pid!=0) { Send(data,length,addr); continue; }
                        size=0;
                    }
                    else
                    {
                        if(rules.Pid!=0)
                        {
                            int index=((data[0]>>4)==6?2:0)+(tcp==nil?1:0);
                            int header=(int)((tcp==nil?udp:tcp).ToInt64()-start.ToInt64());
                            int owner=tables[index].Find(data,header,(addr[10]&2)!=0,clock.ElapsedMilliseconds);
                            if(owner!=rules.Pid) { Send(data,length,addr); continue; }
                        }
                        if(size>0) { offset=(int)(payload.ToInt64()-start.ToInt64()); }
                    }
                }
                Schedule(data,length,addr,offset,size);
            }
        }
        catch(Exception e) { if(!closing) { Error=e.Message; } }
        finally { pinned.Free(); }
    }
    bool Hit(double percent) { return percent>0 && random.NextDouble()*100<percent; }
    internal void Schedule(byte[] data,int length,byte[] addr,int offset,int size)
    {
        Interlocked.Increment(ref Seen);
        lock(gate)
        {
            if(Offline || Hit(rules.Loss))
            {
                Interlocked.Increment(ref Dropped);
                return;
            }
            if(size>0 && Hit(rules.Corrupt))
            {
                // 仅翻转传输层有效载荷的一位，保持包头与校验和有效。
                data[offset+random.Next(size)]^=1;
                Driver.WinDivertHelperCalcChecksums(data,length,addr,0);
            }
            long now=clock.ElapsedMilliseconds;
            long due=now+Math.Max(0,rules.Delay+random.Next(-rules.Jitter,rules.Jitter+1));
            if(Hit(rules.Shuffle)) { due+=random.Next(30,151); }
            if(rules.Burst>0) { due=(due/rules.Burst+1)*rules.Burst; }
            int copies=Hit(rules.Duplicate)?2:1;
            for(int i=0;i<copies;i++)
            {
                // 限制队列总量，带宽不足时采取尾丢弃，避免积压耗尽内存。
                if(queued>=16384 || bytes+length>32*1024*1024)
                {
                    Interlocked.Increment(ref Dropped);
                    continue;
                }
                if(rules.Rate>0)
                {
                    long finish=Math.Max(due*1000,nextSend)+(long)Math.Ceiling(length*1000000.0/(rules.Rate*1024));
                    if(finish>(now+30000)*1000) { Interlocked.Increment(ref Dropped); continue; }
                    nextSend=finish;
                    due=finish/1000;
                }
                if(due<=now && queued==0) { Send(data,length,addr); continue; }
                Queue<Packet> group;
                if(!pending.TryGetValue(due,out group))
                {
                    group=new Queue<Packet>();
                    pending.Add(due,group);
                }
                byte[] copy=new byte[length];
                Buffer.BlockCopy(data,0,copy,0,length);
                group.Enqueue(new Packet{Data=copy,Address=(byte[])addr.Clone()});
                bytes+=length;
                queued++;
            }
        }
        changed.Set();
    }
    public int Waiting { get { return Volatile.Read(ref queued); } }
    void SendLoop()
    {
        try
        {
            while(!closing && Error==null)
            {
                int wait=-1;
                lock(gate)
                {
                    if(queued>0)
                    {
                        var first=pending.First();
                        wait=(int)(first.Key-clock.ElapsedMilliseconds);
                        if(wait<=0)
                        {
                            Packet packet=first.Value.Dequeue();
                            if(first.Value.Count==0) { pending.Remove(first.Key); }
                            queued--;
                            bytes-=packet.Data.Length;
                            Send(packet.Data,packet.Data.Length,packet.Address);
                            continue;
                        }
                    }
                }
                changed.WaitOne(wait);
            }
        }
        catch(Exception e) { if(!closing) { Error=e.Message; } }
    }
    [DllImport("kernel32.dll")]
    static extern bool CancelIoEx(IntPtr handle,IntPtr request);
    int disposed;
    public void Dispose()
    {
        int previous=Interlocked.Exchange(ref disposed,1);
        if(previous!=0) { return; }
        closing=true;
        changed.Set();
        if(handle!=IntPtr.Zero)
        {
            // 先关闭收发并取消挂起的请求。即使驱动没有按时返回，也不能无限卡住窗口。
            Driver.WinDivertShutdown(handle,3);
            CancelIoEx(handle,IntPtr.Zero);
            if(receiver!=null && receiver.IsAlive) { receiver.Join(400); }
            if(sender!=null && sender.IsAlive) { sender.Join(400); }
            Driver.WinDivertClose(handle);
        }
        if((receiver==null || !receiver.IsAlive) && (sender==null || !sender.IsAlive)) { changed.Dispose(); }
    }
}
