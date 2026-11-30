@echo off
setlocal EnableExtensions
rem Duong dan lay tu thu muc chua file .cmd, khong phu thuoc thu muc hien tai.
title RaceDay RFID Gateway FINISH
set "ROOT=%~dp0"
set "EXE=%ROOT%RaceDay.RfidGateway.exe"
set "CFG=%ROOT%finish.json"
if not exist "%EXE%" (
  echo [Gateway-FINISH] Khong tim thay EXE: "%EXE%"
  pause
  exit /b 1
)
if not exist "%CFG%" (
  echo [Gateway-FINISH] Khong tim thay config: "%CFG%"
  echo Chay setup: "%EXE%" --setup --config "%CFG%"
  echo Mau cau hinh: "%ROOT%finish.json.example"
  pause
  exit /b 1
)
"%EXE%" --config "%CFG%"
set "CODE=%ERRORLEVEL%"
exit /b %CODE%
