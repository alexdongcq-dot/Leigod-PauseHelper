# 参与开发

欢迎反馈识别失败、遗漏的游戏进程和窗口恢复问题。请注明 Windows 与雷神版本、显示缩放比例、游戏版本、窗口状态、操作步骤和两个按钮的文字。反馈前请遮住账号、余额、聊天消息、设备标识和个人目录。请勿提交实际配置、完整运行日志或客户端文件。

## 从哪里开始阅读

| 代码 | 主要职责 |
| --- | --- |
| `src/App.cs`、`Panel.cs`、`LoginLink.cs` | 托盘、界面、监测调度与登录自启动 |
| `src/Catalog.cs`、`GameSettings.cs`、`GameExit.cs` | 安装清单、进程匹配、退出倒计时 |
| `src/StartGame.cs`、`AutoStart.cs`、`StartSurface.cs` | 启动时间窗口、匹配雷神项目、发送请求 |
| `src/Client.cs`、`Background.cs`、`QuietWindow.cs` | 窗口身份检查、后台操作和显示属性恢复 |
| `src/Vision.cs`、`Glyphs.cs`、`GameText.cs`、`State.cs` | 文字和按钮识别、状态变化与操作结果确认 |
| `tools/ControlCheck` | 独立的只读辅助功能探测工具 |

## 验证改动

在仓库根目录执行 `.\src\build.cmd`。修改窗口处理、文字识别或自动操作时，请在未锁定的交互式桌面上额外运行 `.\src\build.cmd --window-tests`。该命令会运行 `DashboardTests.cs` 测试助手主窗口、托盘与管理游戏窗口的恢复，再运行 `WindowTests.cs` 测试模拟雷神窗口。两者都使用 `LOCAL_WINDOW_TEST` 编译分支。请保持测试与真实客户端隔离。

- 新增游戏时，补充安装清单、主程序路径和错误匹配的测试。尤其要排除启动器、反作弊程序和相似游戏版本。
- 修改自动化流程时，覆盖页面改变、游戏重启、窗口遮挡和超时。发出请求后再读取状态，避免连续切换时长按钮。
- Git 提交中请保留源代码、测试和文档。请勿加入本机构建产物或私有数据。
