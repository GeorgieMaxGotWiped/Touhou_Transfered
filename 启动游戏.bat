@echo off
chcp 936 >nul
setlocal
title 东方天空街 ~ Touhou Sky Street

rem ============================================================
rem  东方天空街 启动器
rem  1. 找到 Godot（.NET/mono 版）
rem  2. 增量编译 C#（改完代码直接双击就行）
rem  3. 启动游戏，控制台日志留在这个窗口
rem
rem  找不到引擎时：把 Godot 的 exe 完整路径写进同目录的
rem  godot_path.txt（第一行，不要引号），或设环境变量 TOUHOU_GODOT。
rem  想跳过编译：启动前执行 set SKIP_BUILD=1
rem ============================================================

set "PROJECT_DIR=%~dp0"
if "%PROJECT_DIR:~-1%"=="\" set "PROJECT_DIR=%PROJECT_DIR:~0,-1%"

rem ---------- 1. 定位 Godot ----------
set "GODOT="
if defined TOUHOU_GODOT set "GODOT=%TOUHOU_GODOT%"

if not defined GODOT if exist "%PROJECT_DIR%\godot_path.txt" set /p GODOT=<"%PROJECT_DIR%\godot_path.txt"

if not defined GODOT set "GODOT=F:/pyz/tools/Godot-4.7.2/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64.exe"

if not exist "%GODOT%" (
    echo.
    echo [错误] 找不到 Godot 引擎：
    echo        %GODOT%
    echo.
    echo   请把 Godot .NET 版 exe 的完整路径写进：
    echo        %PROJECT_DIR%\godot_path.txt
    echo.
    pause
    exit /b 1
)

rem ---------- 2. 素材检查 ----------
if not exist "%PROJECT_DIR%\assets\sprites\bullets\etama.png" (
    echo [警告] 没找到 assets 素材，游戏里会缺图。
    echo.
)

rem ---------- 3. 编译 ----------
if defined SKIP_BUILD goto run

set "DOTNET="
where dotnet >nul 2>nul
if not errorlevel 1 set "DOTNET=dotnet"
if not defined DOTNET if exist "%ProgramFiles%\dotnet\dotnet.exe" set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
if not defined DOTNET (
    echo.
    echo [错误] 找不到 .NET SDK，请先安装 .NET 8 SDK：
    echo        winget install Microsoft.DotNet.SDK.8
    echo.
    pause
    exit /b 1
)

echo [1/2] 编译 C# ...
"%DOTNET%" build "%PROJECT_DIR%\TouhouTransfered.csproj" -v q -nologo > "%TEMP%\touhou_build.log" 2>&1
if errorlevel 1 (
    echo.
    echo [错误] 编译失败：
    type "%TEMP%\touhou_build.log"
    echo.
    pause
    exit /b 1
)
echo       编译完成

:run
echo [2/2] 启动游戏 ...
echo.
"%GODOT%" --path "%PROJECT_DIR%" %*

set "CODE=%ERRORLEVEL%"
if not "%CODE%"=="0" (
    echo.
    echo 游戏退出，代码 %CODE%
    pause
)
endlocal
