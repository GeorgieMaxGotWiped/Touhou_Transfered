@echo off
setlocal
chcp 65001 >nul
pushd "%~dp0"
dotnet run -c Release --project "tools\SpellEvaluator" -- --interactive
set "RESULT=%ERRORLEVEL%"
popd
if not "%RESULT%"=="0" pause
exit /b %RESULT%
