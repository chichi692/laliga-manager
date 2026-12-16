# 构建真正的窗口应用（WinForms + WebView2）
# 用法：pwsh -File tools/build-app.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$node = 'C:\Users\hjh20\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sdk = 'C:\Program Files\Microsoft OfficePLUS\3.13.0.51771\addin'
$core = Join-Path $sdk 'Microsoft.Web.WebView2.Core.dll'
$winforms = Join-Path $sdk 'Microsoft.Web.WebView2.WinForms.dll'
$loader = Join-Path $sdk 'runtimes\win-x64\native\WebView2Loader.dll'
$tmp = Join-Path $root '.tmp-exe'
$release = Join-Path $root 'release\FootballManager'
$exe = Join-Path $root 'release\FootballManagerApp.exe'

foreach ($path in @($csc, $core, $winforms, $loader)) {
  if (-not (Test-Path $path)) { throw "缺少构建依赖：$path" }
}

Push-Location $root
try {
  & $node tools/build-release.ts
  if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
  New-Item -ItemType Directory -Path $tmp | Out-Null
  Compress-Archive -Path "$release\*" -DestinationPath "$tmp\payload.zip" -CompressionLevel Fastest -Force
  Copy-Item $core (Join-Path $tmp 'Microsoft.Web.WebView2.Core.dll')
  Copy-Item $winforms (Join-Path $tmp 'Microsoft.Web.WebView2.WinForms.dll')
  Copy-Item $loader (Join-Path $tmp 'WebView2Loader.dll')

  & $csc /nologo /target:winexe /out:$exe /win32icon:"$root\web\icon.ico" `
    /r:"$core" /r:"$winforms" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    /r:System.IO.Compression.FileSystem.dll `
    /resource:"$tmp\payload.zip",payload.zip `
    /resource:"$tmp\Microsoft.Web.WebView2.Core.dll",Microsoft.Web.WebView2.Core.dll `
    /resource:"$tmp\Microsoft.Web.WebView2.WinForms.dll",Microsoft.Web.WebView2.WinForms.dll `
    /resource:"$tmp\WebView2Loader.dll",WebView2Loader.dll `
    "tools\launcher\AppHost.cs"
  if ($LASTEXITCODE -ne 0) { throw "csc 编译失败：$LASTEXITCODE" }

  $size = [math]::Round((Get-Item $exe).Length / 1MB, 1)
  Write-Output "窗口应用构建完成：$exe（$size MB）"

  # 同目录生成快捷方式安装器
  $shortcut = @"
@echo off
cd /d "%~dp0"
powershell -NoProfile -Command "`$ws = New-Object -ComObject WScript.Shell; `$desktop = [Environment]::GetFolderPath('Desktop'); `$lnk = Join-Path `$desktop 'Football Manager 2026-27.lnk'; `$s = `$ws.CreateShortcut(`$lnk); `$s.TargetPath = Join-Path (Get-Location) 'FootballManagerApp.exe'; `$s.WorkingDirectory = (Get-Location).Path; `$s.IconLocation = (Join-Path (Get-Location) 'web\icon.ico'); `$s.Description = 'Football Manager 2026-27'; `$s.Save(); Write-Host ('Shortcut created: ' + `$lnk)"
pause
"@
  Set-Content -Path (Join-Path $root 'release\创建桌面快捷方式.cmd') -Value $shortcut -Encoding ASCII
}
finally {
  Pop-Location
}
