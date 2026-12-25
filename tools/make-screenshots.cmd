@echo off
rem Makes the two README screenshots from made-up example data (a failing hard disk and a worn-out SSD).
rem It builds tools\DemoShot.cs together with the program's sources and runs it. No disk is read or written.
setlocal enabledelayedexpansion
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set ROOT=%~dp0..
set OUT=%TEMP%\TotalDiskTest-DemoShot.exe
if not exist "%CSC%" (
  echo The csc.exe compiler was not found: %CSC%
  exit /b 1
)
set LANGRES=
for %%F in ("%ROOT%\lang\*.po") do set LANGRES=!LANGRES! /resource:"%%F",TotalDiskTest.lang.%%~nxF
"%CSC%" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /warn:3 /main:TotalDiskTest.DemoShot ^
  /out:"%OUT%" /win32manifest:"%ROOT%\app.manifest" ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll %LANGRES% ^
  "%ROOT%\src\*.cs" "%~dp0DemoShot.cs"
if errorlevel 1 exit /b 1
for %%K in (hdd ssd) do (
  start "" /wait "%OUT%" %%K "%ROOT%\docs\screenshot-failing-%%K.png"
  if errorlevel 1 (
    echo The %%K screenshot failed, see docs\screenshot-failing-%%K.png.error.txt
    del "%OUT%"
    exit /b 1
  )
)
rem The dark look: the SMART tab of the same failing hard disk.
start "" /wait "%OUT%" hdd "%ROOT%\docs\screenshot-dark.png" en 1 dark
if errorlevel 1 (
  echo The dark screenshot failed, see docs\screenshot-dark.png.error.txt
  del "%OUT%"
  exit /b 1
)
del "%OUT%"
echo Done: docs\screenshot-failing-hdd.png, docs\screenshot-failing-ssd.png and docs\screenshot-dark.png
