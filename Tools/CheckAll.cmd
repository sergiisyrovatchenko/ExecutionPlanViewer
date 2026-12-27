@echo off
rem All tests (the ones against the real application included), then the report in the browser:
rem TestResults\test-report.html, the failed tests grouped by cause and the time of every test.
rem More switches go through: CheckAll.cmd -NoBuild
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0TestReport.ps1" -Open %*
set RESULT=%ERRORLEVEL%
rem started by a double click: keep the window until a key is pressed
echo %cmdcmdline% | find /i "%~nx0" >nul && pause
exit /b %RESULT%
