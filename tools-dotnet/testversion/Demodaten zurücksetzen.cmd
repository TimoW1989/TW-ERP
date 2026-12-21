@echo off
rem TW-ERP Testversion
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0skripte\zuruecksetzen.ps1" %*
if errorlevel 1 pause
