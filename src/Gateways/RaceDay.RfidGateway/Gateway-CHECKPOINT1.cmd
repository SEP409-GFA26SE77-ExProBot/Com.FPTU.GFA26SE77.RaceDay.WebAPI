@echo off
setlocal EnableExtensions
rem Duong dan lay tu thu muc chua file .cmd, khong phu thuoc thu muc hien tai.
title RaceDay RFID Gateway CHECKPOINT1
set "ROOT=%~dp0"
set "EXE=%ROOT%RaceDay.RfidGateway.exe"
set "CFG=%ROOT%checkpoint1.json"
if not exist "%EXE%" (
  echo [Gateway-CHECKPOINT1] Khong tim thay EXE: "%EXE%"
  pause
  exit /b 1
)
if not exist "%CFG%" (
  echo [Gateway-CHECKPOINT1] Khong tim thay config: "%CFG%"
  echo Chay setup: "%EXE%" --setup --config "%CFG%"
  echo Mau cau hinh: "%ROOT%checkpoint1.json.example"
  pause
  exit /b 1
)
"%EXE%" --config "%CFG%"
set "CODE=%ERRORLEVEL%"
exit /b %CODE%
