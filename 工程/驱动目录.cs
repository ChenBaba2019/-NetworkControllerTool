using System;
using System.IO;
using System.Runtime.InteropServices;

static class DriverFiles
{
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryEx(string file,IntPtr reserved,uint flags);
    static IntPtr module;
    static void CopyVerified(string root,string cache,string name,string hash)
    {
        string dest=Path.Combine(cache,name=="WinDivert.dll"?Driver.Lib:name);
        if(!File.Exists(dest))
        {
            byte[] bytes=File.ReadAllBytes(Path.Combine(root,name));
            if(Updates.Digest(bytes)!=hash) { throw new InvalidDataException("驱动文件校验失败。"); }
            using(var stream=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            { stream.Write(bytes,0,bytes.Length); }
        }
        if(Updates.Digest(File.ReadAllBytes(dest))!=hash) { throw new InvalidDataException("运行目录中的驱动校验失败。"); }
    }
    public static void Prepare()
    {
        if(module!=IntPtr.Zero) { return; }
        // WinDivert 依据 DLL 所在位置加载驱动。系统保留驱动映射时，程序目录仍可移动。
        var root=new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
        string cache=Path.Combine((root.Parent??root).FullName,"网络控制工具运行依赖","2.2.2-A");
        Directory.CreateDirectory(cache);
        CopyVerified(root.FullName,cache,"WinDivert64.sys","8DA085332782708D8767BCACE5327A6EC7283C17CFB85E40B03CD2323A90DDC2");
        CopyVerified(root.FullName,cache,"WinDivert.dll","C1E060EE19444A259B2162F8AF0F3FE8C4428A1C6F694DCE20DE194AC8D7D9A2");
        module=LoadLibraryEx(Path.Combine(cache,Driver.Lib),IntPtr.Zero,0x800);
        if(module==IntPtr.Zero) { throw new InvalidOperationException("无法加载运行目录中的驱动库。"); }
    }
}
