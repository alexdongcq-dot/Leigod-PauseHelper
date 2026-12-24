@echo off
setlocal
cd /d "%~dp0"
chcp 65001 >nul
echo 正在检查雷神当前窗口，仅查询控件信息。不会切换窗口、截图或点击。
echo.
ControlCheck.exe
if errorlevel 1 goto incomplete
echo.
echo 检测完成。labelMatches 为已知名称的匹配数，invoke 表示声明支持调用的控件数。
echo 若找不到 start、pauseClock 等对应项，本次无法用控件确认相应按钮。
echo 如需比较不同窗口状态，可在雷神窗口状态改变后再次运行。
goto done
:incomplete
echo.
echo 检测未完成。请确认雷神已经运行且窗口状态稳定。
:done
echo.
pause
