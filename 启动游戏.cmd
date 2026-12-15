@echo off
chcp 936 >nul
cd /d "%~dp0"

rem 优先用随 DSH 附带的 Node，其次用系统 PATH 里的 node
set "NODE=C:\Users\hjh20\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe"
if exist "%NODE%" goto run

where node >nul 2>nul
if errorlevel 1 (
  echo.
  echo 没有找到 Node.js，无法启动游戏。
  echo 需要 Node 24 或更高版本。
  echo.
  pause
  exit /b 1
)
set "NODE=node"

:run
echo.
echo 正在启动五大联赛经理...
echo 浏览器会自动打开；如果没有，请手动访问 http://localhost:5173
echo.
echo 关闭这个窗口即停止游戏（存档在浏览器里）。
echo.

"%NODE%" server.ts

echo.
echo 服务器已停止，按任意键关闭窗口。
pause >nul
