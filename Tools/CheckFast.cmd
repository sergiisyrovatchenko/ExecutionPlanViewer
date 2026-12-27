@echo off
rem The tests of Core, Render and SSMS, without the ones of the application itself, then the report in the browser
rem More switches go through: CheckFast.cmd -NoBuild
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0TestReport.ps1" -Fast -Open %*
set RESULT=%ERRORLEVEL%
rem started by a double click: keep the window until a key is pressed
echo %cmdcmdline% | find /i "%~nx0" >nul && pause
exit /b %RESULT%
