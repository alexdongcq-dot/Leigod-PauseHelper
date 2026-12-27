@echo off
setlocal
cd /d "%~dp0"
set "FW=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FW%\csc.exe"
if not exist "%CSC%" exit /b 2
if not exist bin mkdir bin
set "FLAGS=/nologo /platform:x64 /optimize+ /codepage:65001 /r:System.Web.Extensions.dll"
set "CORE=State.cs Glyphs.cs Vision.cs GameExit.cs Catalog.cs StartGame.cs"
set "MD=%SystemRoot%\System32\WinMetadata"
set "UI=/lib:%FW%\WPF /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll /r:System.Runtime.dll /r:System.Runtime.InteropServices.WindowsRuntime.dll /r:System.Runtime.WindowsRuntime.dll /r:%MD%\Windows.Foundation.winmd /r:%MD%\Windows.Globalization.winmd /r:%MD%\Windows.Graphics.winmd /r:%MD%\Windows.Media.winmd /r:%MD%\Windows.Storage.winmd"
set "APP=Client.cs QuietWindow.cs Background.cs GameSettings.cs GameText.cs StartSurface.cs AutoStart.cs"
"%CSC%" %FLAGS% /target:exe /out:bin\Tests.exe %CORE% Tests.cs DiscoveryTests.cs LaunchTests.cs
if errorlevel 1 exit /b 1
bin\Tests.exe
if errorlevel 1 exit /b 1
"%CSC%" %FLAGS% %UI% /target:winexe /win32manifest:app.manifest /out:bin\PauseHelper-v3.9.exe %CORE% %APP% Panel.cs LoginLink.cs App.cs
if errorlevel 1 exit /b 1
echo Built bin\PauseHelper-v3.9.exe
if /i not "%~1"=="--window-tests" exit /b 0
"%CSC%" %FLAGS% %UI% /define:LOCAL_WINDOW_TEST /target:exe /main:PauseHelper.DashboardTests /win32manifest:app.manifest /out:bin\DashboardTests.exe %CORE% %APP% Panel.cs LoginLink.cs App.cs WindowTests.cs DashboardTests.cs
if errorlevel 1 exit /b 1
bin\DashboardTests.exe
if errorlevel 1 exit /b 1
"%CSC%" /nologo /platform:x64 /target:exe /out:bin\GameExitTrial.exe GameExitTrial.cs
if errorlevel 1 exit /b 1
"%CSC%" %FLAGS% %UI% /define:LOCAL_WINDOW_TEST /target:exe /win32manifest:app.manifest /out:bin\WindowTests.exe %CORE% %APP% WindowTests.cs
if errorlevel 1 exit /b 1
bin\WindowTests.exe
if errorlevel 1 exit /b 1
