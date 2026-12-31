$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
Set-Location $root
$env:TMP = $env:TEMP = Join-Path $root '临时'
$fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$lib = '依赖\WinDivert-2.2.2-A'
$out = '出包\网络控制工具'
New-Item -ItemType Directory -Force -Path $out,临时,验证 | Out-Null
if ((Get-FileHash "$lib\x64\WinDivert.dll").Hash -ne 'C1E060EE19444A259B2162F8AF0F3FE8C4428A1C6F694DCE20DE194AC8D7D9A2' -or
    (Get-FileHash "$lib\x64\WinDivert64.sys").Hash -ne '8DA085332782708D8767BCACE5327A6EC7283C17CFB85E40B03CD2323A90DDC2') {throw '依赖文件校验失败'}
# 驱动加载时可能被系统锁定，内容一致时保留现有文件。
foreach($source in @("$lib\x64\WinDivert.dll","$lib\x64\WinDivert64.sys","$lib\LICENSE","工程\使用说明.txt")){
    $dest=Join-Path $out (Split-Path $source -Leaf)
    if((Test-Path $dest) -and (Get-FileHash $dest).Hash -eq (Get-FileHash $source).Hash){ continue }
    Copy-Item $source $out
}
& "$fx\csc.exe" /nologo /define:TEST /platform:x64 /target:winexe /optimize+ /codepage:65001 /resource:工程\界面.xaml,UI /resource:工程\更新公告.txt,ReleaseNotes /win32icon:工程\网络.ico /resource:工程\网络.ico,AppIcon /resource:工程\更新公钥.xml,UpdateKey "/out:验证\离线测试.exe" "/lib:$fx\WPF" /r:WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,System.Xaml.dll 工程\*.cs
if ($LASTEXITCODE) {throw '编译失败'}
Copy-Item "$lib\x64\WinDivert.dll","$lib\x64\WinDivert64.sys" 验证
$test = Start-Process "验证\离线测试.exe" -ArgumentList '--test' -PassThru -Wait -WindowStyle Hidden
Get-Content 验证\结果.txt -Encoding UTF8
if ($test.ExitCode) {throw '验证失败'}
& "$fx\csc.exe" /nologo /win32manifest:工程\管理员.manifest /platform:x64 /target:winexe /optimize+ /codepage:65001 /resource:工程\界面.xaml,UI /resource:工程\更新公告.txt,ReleaseNotes /win32icon:工程\网络.ico /resource:工程\网络.ico,AppIcon /resource:工程\更新公钥.xml,UpdateKey "/out:$out\网络控制工具.exe" "/lib:$fx\WPF" /r:WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,System.Xaml.dll 工程\*.cs
if ($LASTEXITCODE) {throw "发布编译失败"}
# 运行目录可能有旧版备份，压缩包仅收录当前发布文件。
$bundle='临时\打包\网络控制工具'
New-Item -ItemType Directory -Force -Path $bundle | Out-Null
foreach($name in @('网络控制工具.exe','使用说明.txt','WinDivert.dll','WinDivert64.sys','LICENSE')) {
    Copy-Item -LiteralPath (Join-Path $out $name) -Destination $bundle
}
Compress-Archive -Path $bundle -DestinationPath 出包\网络控制工具-x64.zip -Force



