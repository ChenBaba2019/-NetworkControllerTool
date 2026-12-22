using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Diagnostics;

// 网络层没有 PID。按协议和地址族分开查询，TCP 区分远端，UDP 按本地绑定匹配。
sealed class Owners
{
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(byte[] table, ref int size, bool sort, int family, int type, int reserved);
    [DllImport("iphlpapi.dll")] static extern int GetExtendedUdpTable(byte[] table, ref int size, bool sort, int family, int type, int reserved);
    readonly Dictionary<string,int> map = new Dictionary<string,int>();
    readonly bool tcp, six;
    byte[] buffer = new byte[16384];
    long updated = -1000;
    public Owners(bool isTcp, bool ipv6) { tcp=isTcp; six=ipv6; }
    static string Address(byte[] bytes,int offset,int length)
    {
        return Convert.ToBase64String(bytes,offset,length);
    }
    static int Port(byte[] bytes,int offset) { return bytes[offset]*256+bytes[offset+1]; }
    internal void Add(string key,int pid)
    {
        int previous;
        if(map.TryGetValue(key,out previous) && previous!=pid) { pid=-1; }
        map[key]=pid;
    }
    void Refresh(long now)
    {
        int family=six?23:2;
        int size=buffer.Length;
        for(int attempt=0;attempt<5;attempt++)
        {
            int result;
            if(tcp) { result=GetExtendedTcpTable(buffer,ref size,false,family,5,0); }
            else { result=GetExtendedUdpTable(buffer,ref size,false,family,1,0); }
            if(result==122) { buffer=new byte[size+4096]; size=buffer.Length; continue; }
            if(result!=0) { throw new Exception("无法查询端口归属，系统错误 "+result); }
            map.Clear();
            // Windows 的 IPv4 TCP 行以状态开头，IPv6 行则在地址之后存放状态。
            int stride=tcp?(six?56:24):(six?28:12);
            int len=six?16:4;
            int count=BitConverter.ToInt32(buffer,0);
            for(int row=4;row<4+stride*count;row+=stride)
            {
                int local=row+(tcp&&!six?4:0);
                int port=local+(six?20:4);
                string key=Address(buffer,local,len)+":"+Port(buffer,port);
                if(tcp && BitConverter.ToInt32(buffer,row+(six?48:0))!=2)
                {
                    key+="/"+Address(buffer,port+4,len)+":"+Port(buffer,port+(six?24:8));
                }
                Add(key,BitConverter.ToInt32(buffer,row+stride-4));
            }
            updated=now;
            return;
        }
        throw new Exception("端口表变化过快，请重新开始。");
    }
    static readonly string Any4=Address(new byte[4],0,4), Any6=Address(new byte[16],0,16);
    internal int Resolve(string local,string wildcard,string peer)
    {
        int id,any;
        if(peer!=null && map.TryGetValue(local+peer,out id)) { return id; }
        map.TryGetValue(local,out id);
        map.TryGetValue(wildcard,out any);
        if(id!=0 && any!=0 && id!=any) { return -1; }
        return id!=0?id:any;
    }
    public int Find(byte[] data,int header,bool outgoing,long now)
    {
        int len=six?16:4;
        int src=six?8:12;
        string port=":"+Port(data,header+(outgoing?0:2));
        string local=Address(data,src+(outgoing?0:len),len)+port;
        string wildcard=(six?Any6:Any4)+port;
        string peer=null;
        if(tcp) { peer="/"+Address(data,src+(outgoing?len:0),len)+":"+Port(data,header+(outgoing?2:0)); }
        if(now-updated>=150) { Refresh(now); }
        int id=Resolve(local,wildcard,peer);
        // 新建连接可能尚未出现在上一份快照中，限制未命中时的刷新频率。
        if(id==0 && now-updated>=5)
        {
            Refresh(now);
            id=Resolve(local,wildcard,peer);
        }
        return id;
    }
}
