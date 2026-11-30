@echo off
setlocal EnableExtensions
rem Duong dan lay tu thu muc chua file .cmd, khong phu thuoc thu muc hien tai.
title RaceDay RFID Gateway START
set "ROOT=%~dp0"
set "EXE=%ROOT%RaceDay.RfidGateway.exe"
set "CFG=%ROOT%start.json"
if not exist "%EXE%" (
  echo [Gateway-START] Khong tim thay EXE: "%EXE%"
  pause
  exit /b 1
)
if not exist "%CFG%" (
  echo [Gateway-START] Khong tim thay config: "%CFG%"
  echo Chay setup: "%EXE%" --setup --config "%CFG%"
  echo Mau cau hinh: "%ROOT%start.json.example"
  pause
  exit /b 1
)
"%EXE%" --config "%CFG%"
set "CODE=%ERRORLEVEL%"
exit /b %CODE%
