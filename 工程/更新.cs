using System;
using System.IO;
using System.Net;
using System.Text;
using System.Security.Cryptography;
using System.Reflection;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;

[assembly: AssemblyVersion("1.2.1.0")]
[assembly: AssemblyFileVersion("1.2.1.0")]

static class Updates
{
    const string Root="https://api.github.com/repos/ChenBaba2019/-NetworkControllerTool/contents/update/";
    internal static readonly Version Current=Version.Parse(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));

    static byte[] Fetch(string name,int limit)
    {
        var request=(HttpWebRequest)WebRequest.Create(Root+name+"?ref=main");
        request.UserAgent="NetworkController/"+Current;
        request.Accept="application/vnd.github.raw+json";
        request.Timeout=15000;
        request.ReadWriteTimeout=15000;
        request.AllowAutoRedirect=false;
        request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        using(var response=(HttpWebResponse)request.GetResponse())
        using(var stream=response.GetResponseStream())
        using(var result=new MemoryStream())
        {
            if(response.StatusCode!=HttpStatusCode.OK) { throw new InvalidDataException(); }
            byte[] buffer=new byte[8192];
            for(;;)
            {
                int n=stream.Read(buffer,0,buffer.Length);
                if(n==0) { return result.ToArray(); }
                if(result.Length+n>limit) { throw new InvalidDataException(); }
                result.Write(buffer,0,n);
            }
        }
    }

    // 先验证内置公钥签名，再判断版本。仓库写权限本身不能授权管理员程序安装新代码。
    internal static Version Verify(string manifest,out string hash)
    {
        string[] fields=manifest.Trim().Split('|');
        if(fields.Length!=3) { throw new InvalidDataException(); }
        hash=fields[1];
        using(var key=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("UpdateKey")))
        using(var rsa=new RSACryptoServiceProvider())
        {
            rsa.PersistKeyInCsp=false;
            rsa.FromXmlString(key.ReadToEnd());
            byte[] message=Encoding.ASCII.GetBytes(fields[0]+"|"+hash);
            bool valid=rsa.VerifyData(message,"SHA256",Convert.FromBase64String(fields[2]));
            if(!valid) { throw new InvalidDataException(); }
        }
        return Version.Parse(fields[0]);
    }
    internal static string Digest(byte[] data)
    {
        using(var sha=SHA256.Create()) { return BitConverter.ToString(sha.ComputeHash(data)).Replace("-",""); }
    }
    internal static byte[] CheckOnline()
    {
        string hash;
        Version latest=Verify(Encoding.ASCII.GetString(Fetch("version.txt",4096)),out hash);
        if(latest<=Current) { return null; }
        byte[] file=Fetch("NetworkController.exe",8*1024*1024);
        if(Digest(file)!=hash) { throw new InvalidDataException(); }
        return file;
    }
    internal static string Install(string path,byte[] file)
    {
        string stage=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        string backup=path+"."+Guid.NewGuid().ToString("N")+".bak";
        using(var stream=new FileStream(stage,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            stream.Write(file,0,file.Length);
            stream.Flush(true);
        }
        // 同卷改名使旧进程可以继续退出，保留之前的程序供手动回退。
        File.Move(path,backup);
        try { File.Move(stage,path); }
        catch { File.Move(backup,path); throw; }
        return backup;
    }
}

partial class PanelApp
{
    bool exiting,restart;
    async void CheckUpdate(object sender,RoutedEventArgs args)
    {
        var button=Get<Button>("Update");
        if(!button.IsEnabled || exiting) { return; }
        button.IsEnabled=false;
        Get<TextBlock>("UpdateLabel").Text="检查中…";
        try
        {
            byte[] file=await Task.Run(()=>Updates.CheckOnline());
            if(exiting) { return; }
            if(file==null)
            {
                MessageBox.Show(window,"已是最新版本。","检查更新");
                return;
            }
            string path=Assembly.GetExecutingAssembly().Location;
            Updates.Install(path,file);
            restart=true;
            window.Close();
        }
        catch(Exception e)
        {
            if(exiting) { return; }
            string reason=e is WebException?"无法访问更新服务，请检查网络、代理或稍后重试。":
                e is InvalidDataException || e is CryptographicException || e is FormatException?
                "更新文件校验失败，已取消安装。":"无法安装更新，请检查目录写入权限和磁盘空间。";
            MessageBox.Show(window,reason,"更新失败");
        }
        finally
        {
            Get<TextBlock>("UpdateLabel").Text="检查更新";
            button.IsEnabled=true;
        }
    }
}
