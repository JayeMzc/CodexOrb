# Codex Orb · Windows 额度悬浮球

直接在桌面上查看 Codex 的 **5 小时和每周剩余额度**。悬停浮球可看重置时间，打开桌面伙伴后，额度条自动跟到伙伴脚下。数据来自本地会话记录，无需 API Key。

**[下载 v1.2.2 · Windows x64 免安装版](https://github.com/JayeMzc/CodexOrb/releases/download/v1.2.2/CodexOrb-v1.2.2-windows-x64.zip)**　[更新说明与校验文件](https://github.com/JayeMzc/CodexOrb/releases/tag/v1.2.2)　[从源码构建](#从源码构建)　[反馈问题](https://github.com/JayeMzc/CodexOrb/issues)

![浅色浮球向右展开、深色浮球向左展开，球心保持原位](docs/capsule.gif)

[查看静态效果图](docs/preview.png) · 图片由 v1.2.2 使用模拟数据渲染。Codex Orb 是独立开发的非官方工具，实际可用额度请以 [OpenAI 用量页](https://chatgpt.com/codex/settings/usage) 为准。

## 快速开始

适用于 Windows 10/11 x64，需要 .NET Framework 4.8 和本地 Codex 会话记录。界面为简体中文。

1. 下载上方 ZIP，完整解压到个人可写的固定目录，两个 EXE 放在一起。
2. 双击 **OrbLink.exe**，让浮球随 Codex 桌面端启动和退出。只想临时查看时，直接运行 **CodexOrb.exe**。
3. 首次使用若显示横线，请在 Codex 中完成一次请求，等程序读到新的额度记录。

**从旧版升级**　先在任务管理器中结束 OrbLink.exe，再退出悬浮球。伙伴模式下可先关闭伙伴，让浮球重新出现。将新版两个 EXE 复制到原目录，保留 `position.txt`，重新运行 OrbLink.exe。

## v1.2.2 界面与操作

### 独立浮球

| 外观 | 常驻 | 悬停查看重置时间 |
| :--- | :---: | :---: |
| 浅色 | <img src="docs/glass.png" width="86" alt="浅色单环浮球"> | <img src="docs/capsule-right.png" width="210" alt="浅色胶囊向右展开"> |
| 深色 | <img src="docs/glass-dark.png" width="86" alt="深色单环浮球"> | <img src="docs/capsule-left.png" width="210" alt="深色胶囊向左展开"> |

- **一圈看两个周期**　上方 1/3 蓝色弧线和上排数字显示 5 小时剩余，下方 2/3 绿色弧线和下排数字显示每周剩余。两段各自按剩余比例填充，剩余不超过 10% 时标红。若账户周期不同，以胶囊标签为准。
- **悬停看时间**　浮球和侧边胶囊共用一条连续轮廓。靠近屏幕右侧时，胶囊改向左展开。移开鼠标后自动收起，途中移回会从当前位置反向展开。关闭 Windows 动画效果后，胶囊直接显示或隐藏。
- **磨砂外观**　默认开启环境模式。半透明渐变、细颗粒和系统强调色共同模拟磨砂质感，无需读取桌面像素。右键取消勾选“环境模式 · 磨砂玻璃”即可切回不透明外观。

| 操作 | 效果 |
| --- | --- |
| 单击浮球 | 固定或收起胶囊 |
| 悬停胶囊 | 查看最近一次额度记录的时间 |
| 单击胶囊 | 立即重读本地额度记录 |
| 拖动浮球 | 调整位置并自动保存 |
| 右键浮球 | 切换深浅色、环境模式和伙伴跟随，或恢复位置、刷新、本次退出 |

### 桌面伙伴

<img src="docs/meter.png" width="165" alt="伙伴脚下的常驻额度条，蓝色 76%，绿色 65%">

打开伙伴后，常驻额度条只显示两个周期的剩余百分比。鼠标靠近时露出原生按钮，输入或任务运行时也会让位。**伙伴下方不再弹出第二层详情框**。

关闭伙伴后，浮球回到上次的位置。想始终使用浮球，可在此时右键浮球，取消勾选“跟随桌面伙伴”。若桌面端更新或语言变化导致无法定位伙伴，程序会回到独立浮球模式。

### 如何理解 ≈100%

<img src="docs/estimated-ball.png" width="86" alt="独立浮球用虚线表示预估">　<img src="docs/estimated-meter.png" width="140" alt="伙伴额度条用约等号表示预估">

两个周期按各自的重置时间独立判断。到点后如果没有新记录，下一次本地检查会显示 **≈100%**，浮球相应的弧线变为虚线。新记录到达后自动校正。预估不会发起请求或改变账户额度。缺少记录的周期显示横线。


## 登录 Windows 后自动跟随

在资源管理器地址栏输入 `shell:startup`，将 **OrbLink.exe 的快捷方式**放入打开的文件夹。保持原有文件位置。启动项只影响当前 Windows 用户。

OrbLink 识别 Microsoft Store 的 `OpenAI.Codex` 包内的 ChatGPT.exe 或 Codex.exe。仅运行命令行工具、使用其他安装布局时，可单独启动浮球。桌面端最小化或留在托盘时，进程可能仍在运行。

完全退出桌面端后，浮球关闭，OrbLink 继续等待。手动退出浮球后，本次桌面会话内不会自动重开。如需再次显示，直接运行 CodexOrb.exe。

## 数据与隐私

- 每 8 秒检查本地 `CODEX_HOME\sessions`，未设置时使用 `%USERPROFILE%\.codex\sessions`。从最近修改的 12 个 `rollout-*.jsonl` 文件中查找额度快照，每个文件最多回读约 8 MiB。
- 从 `token_count` 事件的 `rate_limits` 计算剩余百分比。软件不会联网，不需要 API Key，不读取 `auth.json`，不保存聊天内容。
- 切换账号或在其他设备使用后，本机记录可能滞后。手动刷新只会重读本地文件。日志格式变化、没有额度记录或记录过旧时，可能无法显示读数。
- 伙伴模式通过 Windows UI Automation 只读识别伙伴控件的位置、焦点和运行状态，用独立窗口显示额度。不会修改客户端或转发鼠标操作。
- 程序目录下的 `position.txt` 存储位置、外观和跟随偏好。出现异常时可能写入 `orb.log` 或 `link.log`。反馈问题前请隐藏文件路径等个人信息，勿上传会话日志或凭据。

## 从源码构建

在 Windows 的 PowerShell 中进入项目根目录，使用系统自带的 .NET Framework C# 编译器，无需下载 NuGet 包。

```powershell
.\build.ps1 -Test      # 编译并使用模拟记录测试
.\build.ps1 -Package   # 测试通过后生成免安装 ZIP 和 SHA-256 校验文件
```

输出位于 `dist\`。预编译程序没有代码签名。可用 `Get-FileHash -Algorithm SHA256 .\文件名.zip` 对照同一版本随附的 `.sha256` 文件。

## 卸载

从 `shell:startup` 移除 Codex Orb 快捷方式（如有），在任务管理器中结束 OrbLink.exe，关闭桌面伙伴后右键退出悬浮球，然后删除解压目录。无需修改 Codex 设置。
