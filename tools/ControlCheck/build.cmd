@echo off
setlocal
cd /d "%~dp0"
set "FW=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" exit /b 2
set "FLAGS=/nologo /target:exe /platform:x64 /codepage:65001 /optimize+ /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll /r:Accessibility.dll"
"%FW%\csc.exe" %FLAGS% "/lib:%FW%\WPF" /out:ControlCheck.exe ControlCheck.cs NativeCheck.cs
if errorlevel 1 exit /b 1
if /i not "%~1"=="--test" exit /b 0
"%FW%\csc.exe" %FLAGS% "/lib:%FW%\WPF" /r:System.Windows.Forms.dll /r:System.Drawing.dll /main:Fixture /out:Fixture.exe ControlCheck.cs NativeCheck.cs Fixture.cs
if errorlevel 1 exit /b 1
Fixture.exe
if errorlevel 1 exit /b 1
Fixture.exe --minimized
if errorlevel 1 exit /b 1
exit /b 0
