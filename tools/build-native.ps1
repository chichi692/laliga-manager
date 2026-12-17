# 构建 Windows 原生版（转发到 native/build.ps1）
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File tools\build-native.ps1
$ErrorActionPreference = 'Stop'
$script = Join-Path (Split-Path -Parent $PSScriptRoot) 'native\build.ps1'
if (-not (Test-Path $script)) { throw "缺少构建脚本：$script" }
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $script
if ($LASTEXITCODE -ne 0) { throw "原生版构建失败：$LASTEXITCODE" }
