# 停表助手 · AI 部署指南

适用于在 Windows 10 / 11 x64 电脑上安装 [Leigod-PauseHelper](https://github.com/alexdongcq-dot/Leigod-PauseHelper)。本文以正式版 **v3.9.1** 为例。新用户直接用便携包，无需编译、安装 Git 或登录 GitHub。

## 将这段话发给 AI

把下面的文字发给 Codex 或接入本机工具的 DeepSeek Flash 等助手。网页聊天也可以用这段话获取分步指导。

```text
请按以下指南在我正在使用的 Windows 电脑上部署停表助手。
https://github.com/alexdongcq-dot/Leigod-PauseHelper/blob/main/AI-DEPLOY.md

请从项目的 GitHub Releases 下载最新正式版，校验文件并保留已有设置。
首次安装时启用登录自启动、智能识别、启动游戏后自动加速、退出游戏
10 秒后自动暂停时长，以及手动停止加速后自动暂停时长。
核对本机游戏名单。不要替我选区服，也不要启动游戏或进行付费测试。
如果雷神已登录、空闲并最小化，可以运行不点击按钮的后台自检。
请报告实际完成的操作、验证结果，以及仍需我操作的项目。
如果你只能聊天或只能访问云端，请给我本机操作步骤，不要在云端安装。
```

**只想自动暂停？** 在提示词末尾加一句「关闭启动游戏后自动加速，保留两种自动暂停」。若 AI 无法打开 GitHub，可复制这份指南的正文给它。

> [!IMPORTANT]
> 首次运行默认开启自动加速。启动受监测游戏可能改变网络连接并消耗会员时长。请在游戏和加速都已结束时配置，先核对雷神右上角是否显示「开启时长」。

## 1. 确认部署环境

以下步骤供执行部署的 AI 使用。按用户明确选择的功能操作，升级时保留已有偏好。

- **有本机终端和桌面权限**时，在当前用户的 Windows 会话中完成下载、配置和核对。
- **只有本机终端**时，可以下载安装、检查进程和启动项。需要在窗口里选择游戏或区服时，给出具体操作路径，把看不到的状态标为「待确认」。
- **只有聊天或远程沙箱**时，请用户按第 2 至 5 节的手动步骤操作。不要要求提供 GitHub 令牌、雷神密码或短信验证码。

检查 Windows 架构、.NET Framework 4.8 或以上版本、雷神客户端和已有停表助手。建议安装简体中文 OCR 组件。无法判断时标为「未确认」。缺少雷神时让用户从[雷神官网](https://www.leigod.com/)安装并自行登录。

<details>
<summary>PowerShell 环境检查（只读）</summary>

```powershell
$os = Get-CimInstance -ClassName Win32_OperatingSystem
$netKey = 'HKLM:\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full'
$net = Get-ItemPropertyValue -LiteralPath $netKey -Name Release -ErrorAction SilentlyContinue
$os | Format-List Caption, Version, OSArchitecture
Get-CimInstance -ClassName Win32_Processor | Format-List Name, Architecture
"Framework 4.8+ = $($net -ge 528040)"
Get-Process -Name 'leigod','PauseHelper*' -ErrorAction SilentlyContinue |
    Format-List ProcessName, Id, Path
Get-ChildItem -LiteralPath (Join-Path $env:LOCALAPPDATA 'PauseHelper') -ErrorAction SilentlyContinue |
    Select-Object -ExpandProperty Name
try {
    $engine = [Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType=WindowsRuntime]
    $engine::AvailableRecognizerLanguages | Select-Object -ExpandProperty LanguageTag
} catch { 'OCR languages not confirmed' }
```

`Architecture` 为 9 表示 x64。参阅微软的 [处理器架构说明](https://learn.microsoft.com/windows/win32/cimwin32prov/win32-processor)和 [.NET Framework 检测说明](https://learn.microsoft.com/dotnet/framework/migration-guide/how-to-determine-which-versions-are-installed)。进程列表为空只说明未查到运行实例，可再检查开始菜单。OCR 列表出现 `zh-Hans-CN` 表示已有简体中文识别语言。若 PowerShell 7 无法读取该列表，可在 Windows PowerShell 5.1 重试。

</details>

## 2. 下载并核对文件

打开[最新正式版](https://github.com/alexdongcq-dot/Leigod-PauseHelper/releases/latest)，在 Assets 中下载 **Windows x64 便携包**和 **SHA256SUMS.txt**。GitHub 自动生成的 Source code 压缩包供开发使用。

校验 ZIP 后再解压，随后校验 EXE。两个结果都应与同一次发布的同名文件记录一致。文件缺失、校验不一致或系统拦截时，停止运行该文件并说明原因。保留 Windows 安全设置。

<details>
<summary>PowerShell 下载与双重校验（只写临时目录，不执行下载的程序）</summary>

以下示例适用于 v3.9.1。在同一个 PowerShell 窗口依次运行示例。任一步出错都要先解决问题，再继续。若最新版本变化，先查看新版的发布说明和附件名称，再调整命令。第 2 节只下载和校验，第 3 节只复制文件。按第 4 节启动程序后，自动监测才会生效。

```powershell
$ErrorActionPreference = 'Stop'
$repo = 'alexdongcq-dot/Leigod-PauseHelper'
$headers = @{ 'User-Agent' = 'PauseHelper-Setup' }
$release = Invoke-RestMethod -UseBasicParsing -Headers $headers -TimeoutSec 30 -Uri "https://api.github.com/repos/$repo/releases/latest"
if ($release.draft -or $release.prerelease -or $release.tag_name -ne 'v3.9.1') {
    throw "Review release $($release.tag_name) before using the v3.9.1 example."
}
$zipName = 'PauseHelper-v3.9-Windows-x64.zip'
$exeName = 'PauseHelper-v3.9.exe'
$stage = Join-Path $env:TEMP ('PauseHelper-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $stage | Out-Null
foreach ($name in @('SHA256SUMS.txt', $zipName)) {
    $uri = "https://github.com/$repo/releases/download/$($release.tag_name)/$name"
    $asset = @($release.assets | Where-Object { $_.browser_download_url -ceq $uri })
    if ($asset.Count -ne 1) { throw "Missing or ambiguous asset ($name)" }
    Invoke-WebRequest -UseBasicParsing -Headers $headers -Uri $uri -TimeoutSec 90 -OutFile (Join-Path $stage $name)
}
$sums = Get-Content -LiteralPath (Join-Path $stage 'SHA256SUMS.txt')
function Confirm-PauseHelperHash([string]$Path) {
    $name = Split-Path -Leaf $Path
    $pattern = '^[0-9a-fA-F]{64}\s+\*?' + [regex]::Escape($name) + '$'
    $rows = @($sums | Where-Object { $_ -cmatch $pattern })
    if ($rows.Count -ne 1) { throw "Missing or ambiguous checksum ($name)" }
    $actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash
    if ($actual -ne $rows[0].Substring(0,64)) { throw "Hash mismatch ($name)" }
    "SHA-256 OK  $name"
}
$archive = Join-Path $stage $zipName
Confirm-PauseHelperHash $archive
$unpacked = Join-Path $stage 'unpacked'
Expand-Archive -LiteralPath $archive -DestinationPath $unpacked
$sourceExe = Join-Path $unpacked $exeName
Confirm-PauseHelperHash $sourceExe
$unpacked
```

若网络或 [GitHub API](https://docs.github.com/rest/releases/releases#get-the-latest-release) 暂不可用，可从发布页手动下载，在文件所在目录用 `Get-FileHash -Algorithm SHA256 -LiteralPath .\文件名` 分别核对两个文件。校验值用于检查下载内容，v3.9.1 的 EXE 没有代码签名。

</details>

## 3. 放到固定目录，保留原设置

**首次安装**时，在文件资源管理器地址栏输入 `%LOCALAPPDATA%`，新建 `PauseHelper` 文件夹。将已校验的 EXE、使用说明和许可证放入该文件夹。不要从压缩包内或临时目录运行助手。

<details>
<summary>PowerShell 首次安装（接上一步，只复制文件）</summary>

```powershell
$installDir = Join-Path $env:LOCALAPPDATA 'PauseHelper'
$installedExe = Join-Path $installDir $exeName
if (Test-Path -LiteralPath $installDir) {
    throw 'Existing folder detected. Follow the upgrade instructions.'
}
$files = @($exeName, '使用说明.txt', 'LICENSE.txt')
foreach ($name in $files) {
    if (!(Test-Path -LiteralPath (Join-Path $unpacked $name) -PathType Leaf)) {
        throw "Missing file ($name)"
    }
}
Confirm-PauseHelperHash $sourceExe
New-Item -ItemType Directory -Path $installDir | Out-Null
foreach ($name in $files) {
    [IO.File]::Copy((Join-Path $unpacked $name), (Join-Path $installDir $name), $false)
}
Confirm-PauseHelperHash $installedExe
$installedExe
```

</details>

**已有安装或目录**时，先确认当前运行路径和托盘图标，检查当前用户启动文件夹中的 `停表助手.lnk`。

- 同一版本且 EXE 校验一致时复用现有文件，继续核对设置。若发现较新版本，不要降级。
- 需要升级时，先确认没有待处理的暂停操作。记录原启动项与设置，在本机备份旧程序及已有的 `games.conf`、`launcher.conf`。通过托盘菜单退出旧版，再放入校验后的新版。v3.9.1 沿用原 EXE 文件名，同路径升级时保留现有启动快捷方式。若要移动程序，在退出旧版前先取消原登录自启动。保留游戏名单、匹配名、排除项和等待时间。
- 找到不明文件、校验异常或其他程序的同名快捷方式时，先说明冲突。不要清空目录或覆盖未知文件。升级失败时退出新版，从备份恢复原程序、配置和自启动状态。

## 4. 启动和适配本机游戏

1. 请用户自行登录雷神，选好区服，将常玩的游戏放在左侧「我的加速」可见位置。保持默认窗口大小。便携包没有本机启动器配置，建议先开雷神。不要复制别人电脑上的 `launcher.conf`。
2. 确认游戏未运行，双击已安装的 `PauseHelper-v3.9.exe`。若已有实例，单击系统托盘图标或再次运行同一个 EXE。确认标题栏版本为 3.9.1。按部署要求设置下列选项。
3. 点「管理游戏」，勾选「智能识别已安装的游戏」，再点「重新扫描」。核对 Steam、Epic 和常见游戏目录中实际安装的游戏。预设名单可能包含尚未安装的游戏。
4. 漏识别时使用「添加游戏 EXE」选择游戏主程序，避开启动器、更新器和反作弊程序。名称不符时填写雷神显示的完整「雷神游戏名」。遇到多个版本或区服时请用户选择。
5. 点击「保存」并关闭管理窗口，监测才会继续。点助手的「－」最小化到任务栏。若只想保留托盘图标，右键助手托盘图标选「隐藏到托盘」。雷神用「－」最小化到任务栏。

| 所在位置 | 选项 | 按上方提示词首次部署 |
| --- | --- | --- |
| 主窗口 | 启动游戏后自动加速 | 勾选。只想自动暂停时取消 |
| 主窗口 | 退出游戏后自动暂停时长 | 勾选 |
| 管理游戏 | 退出后等待 | 10 秒 |
| 管理游戏 | 启动时自动加速 | 按游戏核对，可单独取消 |
| 主窗口 | 停止加速后自动点击「暂停时长」 | 勾选。该项每次启动默认开启 |
| 主窗口 | 登录 Windows 后在系统托盘启动 | 用户要求自启动时勾选 |

**核对登录启动**时，可按 Win + R 输入 `shell:startup`。检查「停表助手」快捷方式的目标是否指向本次安装的 EXE，参数应为 `--tray`。无需再创建第二个启动项。仅核对过快捷方式时，报告「已配置，未验证重新登录」。

## 5. 验收，不触发真实加速

- **程序运行**　从系统托盘打开助手，确认进程路径、设置和本机游戏名单。仅有进程时不能推断游戏匹配成功。
- **后台自检**　雷神已登录、无加速任务、右上角显示「开启时长」，且主窗口已最小化到任务栏时，才使用下面的命令。自检会短暂隐藏并刷新窗口，写入本地结果文件，不点击按钮。若用户正在游戏或不便操作窗口，跳过并记录原因。
- **真实启停**　安装和自检都不需要启动游戏。仅在用户明确同意实际加速和消耗会员时长后，才单独安排实测。

<details>
<summary>PowerShell 后台自检（v3.9.1，默认安装目录）</summary>

```powershell
$ErrorActionPreference = 'Stop'
$configDir = Join-Path $env:LOCALAPPDATA 'PauseHelper'
$exe = Join-Path $configDir 'PauseHelper-v3.9.exe'
$started = [DateTime]::UtcNow
$probe = Start-Process -FilePath $exe -ArgumentList '--check-background' -WindowStyle Hidden -PassThru
if (!$probe.WaitForExit(30000)) { throw 'Check timed out. Inspect the client window.' }
$result = Join-Path $configDir ("check-3.9-{0}.txt" -f $probe.Id)
if ($probe.ExitCode -ne 0 -or !(Test-Path -LiteralPath $result -PathType Leaf) -or
    (Get-Item -LiteralPath $result).LastWriteTimeUtc -lt $started) {
    throw 'No fresh check result.'
}
Get-Content -LiteralPath $result -Encoding UTF8
```

程序装在其他目录时，将 `$exe` 指向已校验的实际文件。结果目录仍为 `%LOCALAPPDATA%\PauseHelper`。

| 结果 | 含义与处理 |
| --- | --- |
| `Idle/Idle`、`startRoute=True`、`timeRoute=True` | 读到空闲按钮，并找到两个操作目标。仍未验证真实点击 |
| `finalMinimized=True`、`sameStyle=True`、`sameFocus=True` | 分别核对窗口已最小化、显示属性恢复、采样时前台一致 |
| `Not minimized` | 确认雷神主窗口已打开，点「－」最小化到任务栏 |
| `Quiet window unavailable`、`Unknown`、超时或缺少结果 | 核对登录、弹窗、窗口布局和权限。标记为「未确认」，不要点击状态不明的按钮 |

</details>

如果日后收到「时长暂停未确认」，请展开雷神。只有同时看到「开始加速」和右上角「开启时长」才能确认停表。游戏已退出且仍显示「暂停时长」时，请用户手动点一次，再核对状态。

## 6. 交付结果

复制下面的清单，按实际证据填写。未操作或看不到的项目写「未验证」并说明原因。只在本机保留配置和诊断文件，公开反馈时隐去账号、余额与个人路径。

```text
安装版本及目录　[填写结果]
ZIP / EXE 校验结果　[填写结果]
托盘运行及登录自启动　[填写结果]
自动加速 / 退出暂停 / 等待秒数 / 手动停止后暂停　[填写结果]
识别到的本机游戏及待确认项　[填写结果]
后台自检及窗口恢复　[填写结果]
真实加速与扣时测试　[未执行]
仍需用户操作　[填写结果]
```

如需卸载，先确认时长已暂停，取消登录自启动，再从托盘选择「退出停表助手」。移除助手文件，按用户意愿保留设置。更多操作请看[使用说明](docs/usage.md)，问题可在 [GitHub Issues](https://github.com/alexdongcq-dot/Leigod-PauseHelper/issues) 反馈。
