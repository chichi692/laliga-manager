# 构建单文件 exe（内嵌游戏 + Node 运行时）
# 用法：pwsh -File tools/build-exe.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$node = 'C:\Users\hjh20\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$tmp = Join-Path $root '.tmp-exe'
$release = Join-Path $root 'release\FootballManager'
$exe = Join-Path $root 'release\FootballManager.exe'

if (-not (Test-Path $csc)) {
  throw ".NET Framework 编译器不存在：$csc"
}

Push-Location $root
try {
  & $node tools/build-release.ts
  if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
  New-Item -ItemType Directory -Path $tmp | Out-Null
  Compress-Archive -Path "$release\*" -DestinationPath "$tmp\payload.zip" -CompressionLevel Fastest -Force

  & $csc /nologo /target:winexe /out:$exe /win32icon:"$root\web\icon.ico" `
    /resource:"$tmp\payload.zip",payload.zip `
    /r:System.IO.Compression.FileSystem.dll /r:System.IO.Compression.dll `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "tools\launcher\Launcher.cs"
  if ($LASTEXITCODE -ne 0) { throw "csc 编译失败：$LASTEXITCODE" }

  $size = [math]::Round((Get-Item $exe).Length / 1MB, 1)
  Write-Output "单文件构建完成：$exe（$size MB）"
}
finally {
  Pop-Location
}
