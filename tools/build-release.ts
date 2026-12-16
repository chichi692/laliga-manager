import fs from 'node:fs';
import path from 'node:path';

/**
 * 打包便携版：
 *   node tools/build-release.ts
 *
 * 产物：release/FootballManager/
 *   - 游戏源码（server.ts / web / src）
 *   - runtime/node.exe（内置运行时，目标机器无需安装 Node）
 *   - 启动游戏.cmd（双击启动，自动开浏览器）
 *   - 说明.txt
 */
const root = process.cwd();
const out = path.join(root, 'release', 'FootballManager');

fs.rmSync(out, { recursive: true, force: true });
fs.mkdirSync(out, { recursive: true });

function copy(target: string): void {
  fs.cpSync(path.join(root, target), path.join(out, target), { recursive: true });
}

for (const target of ['server.ts', 'package.json', 'README.md', 'ROADMAP.md', 'web', 'src']) {
  if (fs.existsSync(path.join(root, target))) copy(target);
}

// 内置 Node 运行时
fs.mkdirSync(path.join(out, 'runtime'), { recursive: true });
fs.copyFileSync(process.execPath, path.join(out, 'runtime', 'node.exe'));

// 启动器：纯 ASCII，APP=1 让服务器用 Edge/Chrome 应用窗口打开
const launcher = `@echo off
cd /d "%~dp0"
if not exist "runtime\\node.exe" (
  echo Missing runtime\\node.exe
  pause
  exit /b 1
)
title Football Manager 2026-27
set APP=1
"runtime\\node.exe" server.ts
pause
`;
fs.writeFileSync(path.join(out, '启动游戏.cmd'), launcher, 'latin1');

// 桌面快捷方式安装器
const shortcut = `@echo off
cd /d "%~dp0"
powershell -NoProfile -Command "$ws = New-Object -ComObject WScript.Shell; $desktop = [Environment]::GetFolderPath('Desktop'); $lnk = Join-Path $desktop 'Football Manager 2026-27.lnk'; $s = $ws.CreateShortcut($lnk); $s.TargetPath = Join-Path (Get-Location) '启动游戏.cmd'; $s.WorkingDirectory = (Get-Location).Path; $s.IconLocation = Join-Path (Get-Location) 'web\\icon.ico'; $s.Description = 'Football Manager 2026-27'; $s.Save(); Write-Host ('Shortcut created: ' + $lnk)"
pause
`;
fs.writeFileSync(path.join(out, '创建桌面快捷方式.cmd'), shortcut, 'latin1');

const guide = `五大联赛经理 2026-27 · 便携版

【怎么玩】
双击「启动游戏.cmd」或桌面快捷方式，会自动打开无地址栏的应用窗口。
关闭黑色命令行窗口即停止游戏。

【安装到桌面】
双击「创建桌面快捷方式.cmd」，会在桌面生成 Football Manager 2026-27 快捷方式，
带游戏图标，之后从桌面双击即可。

【需要什么】
不需要安装 Node 或任何环境，运行时已经打在 runtime\\node.exe 里。
系统要求：Windows 10/11，浏览器（Edge 或 Chrome，用于应用窗口）。

【存档在哪】
存档保存在浏览器 localStorage（键名 laliga-manager-v1），
换浏览器或清理浏览器数据会丢档。
游戏内「菜单 → 导出存档」可以把存档下载成 JSON 文件，
换电脑后用「菜单 → 导入存档」恢复。

【常见问题】
1. 双击后没有反应：确认 runtime\\node.exe 存在，杀毒软件是否拦截。
2. 端口被占用：服务器会自动换到 5174、5175，看黑窗口打印的地址。
3. 页面白屏：刷新一次；仍不行则关闭窗口重新启动。

【内容】
- 五大联赛 96 队、2026-27 真实升降级
- 比赛引擎：临场指挥、换人、半场训话、赛后评分
- 转会：对话框砍价、AI 互转、合同、自由球员、青训营
- 欧战：32 队淘汰赛 + 五大联赛模拟 + 下赛季资格
- 两个额外模式：Roguelike、情景挑战
`;
fs.writeFileSync(path.join(out, '说明.txt'), `\ufeff${guide}`, 'utf8');

function sizeOf(dir: string): number {
  let total = 0;
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    total += entry.isDirectory() ? sizeOf(full) : fs.statSync(full).size;
  }
  return total;
}

console.log(`打包完成：${out}`);
console.log(`大小：${(sizeOf(out) / 1024 / 1024).toFixed(0)} MB（含 Node 运行时）`);
