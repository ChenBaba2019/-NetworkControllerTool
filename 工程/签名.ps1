# 私钥仅保存在当前用户的本地加密文件中，不放入仓库。
param([switch]$Initialize)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
Add-Type -AssemblyName System.Security
$keyPath=Join-Path (Get-Location) '本地密钥\更新.dpapi'
$rsa=[System.Security.Cryptography.RSACryptoServiceProvider]::new(3072)
$rsa.PersistKeyInCsp=$false
if($Initialize){
    if((Test-Path $keyPath) -or (Test-Path 工程\更新公钥.xml)){ throw '已存在密钥或公钥' }
    New-Item -ItemType Directory -Force 本地密钥 | Out-Null
    $blob=[Security.Cryptography.ProtectedData]::Protect($rsa.ExportCspBlob($true),$null,'CurrentUser')
    [IO.File]::WriteAllBytes($keyPath,$blob)
    Set-Content 工程\更新公钥.xml $rsa.ToXmlString($false) -Encoding ASCII
    return
}
$rsa.ImportCspBlob([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyPath),$null,'CurrentUser'))
if($rsa.ToXmlString($false) -ne (Get-Content 工程\更新公钥.xml -Raw).Trim()){throw '公钥不匹配'}
$exe=Get-Item 出包\网络控制工具\网络控制工具.exe
$v=[Version]::Parse($exe.VersionInfo.FileVersion).ToString(3)
$hash=(Get-FileHash $exe.FullName).Hash
$payload=$v+'|'+$hash
$sig=$rsa.SignData([Text.Encoding]::ASCII.GetBytes($payload),'SHA256')
New-Item -ItemType Directory -Force update | Out-Null
Copy-Item $exe.FullName update\NetworkController.exe
Set-Content update\version.txt ($payload+'|'+[Convert]::ToBase64String($sig)) -Encoding ASCII
$rsa.Dispose()
