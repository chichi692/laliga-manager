# 构建原生 Windows 应用（WinForms 自绘界面，不依赖浏览器）
# 用法：pwsh -File native/build.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$outDir = Join-Path $root 'release'
$buildDir = Join-Path $PSScriptRoot 'build'
$stamp = Get-Date -Format 'HHmmss'
$exe = Join-Path $buildDir ("FiveLeaguesManager-" + $stamp + ".exe")
$finalExe = Join-Path $outDir 'FiveLeaguesManager.exe'
$icon = Join-Path $root 'web\icon.ico'
$data = Join-Path $root 'native\data\world.json'
$newsCorpus = Join-Path $root 'native\data\news_corpus.json'

foreach ($path in @($csc, (Join-Path $framework 'System.Web.Extensions.dll'), $icon, $data, $newsCorpus)) {
  if (-not (Test-Path $path)) { throw "缺少构建依赖：$path" }
}

New-Item -ItemType Directory -Force $outDir, $buildDir | Out-Null
$sources = @(
  (Join-Path $PSScriptRoot 'Models.cs'),
  (Join-Path $PSScriptRoot 'Newsroom.cs'),
  (Join-Path $PSScriptRoot 'Engine.cs'),
  (Join-Path $PSScriptRoot 'SeasonCalendar.cs'),
  (Join-Path $PSScriptRoot 'InternationalEngine.cs'),
  (Join-Path $PSScriptRoot 'Relations.cs'),
  (Join-Path $PSScriptRoot 'LeagueLife.cs'),
  (Join-Path $PSScriptRoot 'DailyEvents.cs'),
  (Join-Path $PSScriptRoot 'ClubEngine.cs'),
  (Join-Path $PSScriptRoot 'EuropeEngine.cs'),
  (Join-Path $PSScriptRoot 'CupEngine.cs'),
  (Join-Path $PSScriptRoot 'SecondDivisions.cs'),
  (Join-Path $PSScriptRoot 'Names.cs'),
  (Join-Path $PSScriptRoot 'Accounts.cs'),
  (Join-Path $PSScriptRoot 'AppInfo.cs'),
  (Join-Path $PSScriptRoot 'AppSettings.cs'),
  (Join-Path $PSScriptRoot 'DataLocation.cs'),
  (Join-Path $PSScriptRoot 'Data.cs'),
  (Join-Path $PSScriptRoot 'Program.cs'),
  (Join-Path $PSScriptRoot 'SelfTest.cs'),
  (Join-Path $PSScriptRoot 'AssemblyInfo.cs')
) + (Get-ChildItem (Join-Path $PSScriptRoot 'ui') -Filter '*.cs' | ForEach-Object { $_.FullName })

& $csc /nologo /target:winexe /out:$exe /win32icon:$icon `
  /r:System.dll /r:System.Core.dll /r:System.Security.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
  /r:"$framework\System.Web.Extensions.dll" `
  /resource:"$data",world.json `
  /resource:"$newsCorpus",news_corpus.json `
  $sources
if ($LASTEXITCODE -ne 0) { throw "编译失败：$LASTEXITCODE" }

try { Copy-Item $exe $finalExe -Force } catch { Write-Warning ("无法写入 release，产物保留在 " + $exe) }
$size = [math]::Round((Get-Item $exe).Length / 1MB, 1)
Write-Output "原生应用构建完成：$exe（$size MB）"

$shots = Join-Path $buildDir 'shots'
if (Test-Path $shots) { Remove-Item $shots -Recurse -Force }
New-Item -ItemType Directory -Force $shots | Out-Null
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $exe
$psi.Arguments = '--selftest "' + $shots + '"'
$psi.UseShellExecute = $false
$psi.CreateNoWindow = $true
$proc = [System.Diagnostics.Process]::Start($psi)
$proc.WaitForExit()
$LASTEXITCODE = $proc.ExitCode
if ($LASTEXITCODE -ne 0) { throw "自测失败：$LASTEXITCODE，查看 $shots\selftest.log" }
Write-Output "自测通过：$shots\selftest.log"
