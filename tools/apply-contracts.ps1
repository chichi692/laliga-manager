# 把 native/data/contracts.real.json 里的真实合同年份写进 world.json
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File tools\apply-contracts.ps1
# 说明：world.json 是 exe 的资源，保持原格式（不整体重排），只给对应球员插入 "Contract":年份。
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$worldPath = Join-Path $root 'native\data\world.json'
$contractPath = Join-Path $root 'native\data\contracts.real.json'

$text = [IO.File]::ReadAllText($worldPath, [Text.Encoding]::UTF8)
$contracts = [IO.File]::ReadAllText($contractPath, [Text.Encoding]::UTF8) | ConvertFrom-Json

$applied = 0
$skipped = 0
foreach ($prop in $contracts.players.PSObject.Properties) {
  $id = $prop.Name
  $year = [int]$prop.Value
  $already = '"Id":"' + $id + '","Contract":'
  if ($text.Contains($already)) { $skipped++; continue }
  $needle = '"Id":"' + $id + '",'
  if (-not $text.Contains($needle)) { Write-Output ("未找到球员：" + $id); continue }
  $text = $text.Replace($needle, '"Id":"' + $id + '","Contract":' + $year + ',')
  $applied++
}

[IO.File]::WriteAllText($worldPath, $text, (New-Object Text.UTF8Encoding($false)))
Write-Output ("写入 " + $applied + " 条，跳过（已存在） " + $skipped + " 条")
