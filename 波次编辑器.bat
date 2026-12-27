@echo off
setlocal
set "TOUHOU_PROJECT=%~dp0"
where python >nul 2>&1
if not errorlevel 1 goto python
where py >nul 2>&1
if not errorlevel 1 goto launcher
echo Python 3 was not found.
pause
exit /b 1

:python
python "%TOUHOU_PROJECT%tools\wave_editor\server.py" --open %*
goto result

:launcher
py -3 "%TOUHOU_PROJECT%tools\wave_editor\server.py" --open %*

:result
set "WAVE_EXIT=%ERRORLEVEL%"
if not "%WAVE_EXIT%"=="0" pause
exit /b %WAVE_EXIT%
