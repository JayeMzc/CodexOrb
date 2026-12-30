# Codex Orb · 额度悬浮球

在 Windows 桌面上查看 Codex 的剩余额度和下次重置时间。鼠标移到双环上就能看详情，移开后自动收起。

**[下载 Windows x64 免安装版](https://github.com/JayeMzc/CodexOrb/releases/latest)** · [使用说明](#使用) · [从源码构建](#从源码构建) · [反馈问题](https://github.com/JayeMzc/CodexOrb/issues)

![浅色和深色模式下的悬浮球与额度面板，采用演示数据](docs/preview.png)

> 预览使用演示数据。Codex Orb 是独立开发的非官方工具，显示最近的本地记录。请在 [OpenAI 用量页](https://chatgpt.com/codex/settings/usage) 核对实时额度。

## 使用

适用于 Windows 10/11 x64，需 .NET Framework 4.8 和本地 Codex 会话记录。界面为简体中文。

1. 在 [Releases](https://github.com/JayeMzc/CodexOrb/releases/latest) 下载 `CodexOrb-v版本号-windows-x64.zip`，解压至个人可写的固定目录。两个 EXE 要放在一起。
2. 想让浮球跟随 Codex 桌面端，双击 **OrbLink.exe**。只想临时查看，双击 **CodexOrb.exe** 即可。
3. 如果暂时没有读数，在 Codex 中完成一次请求，等它写入新的额度快照。

| 操作 | 效果 |
| --- | --- |
| 悬停 | 查看每个周期的剩余百分比、当地重置时间和快照时间 |
| 单击 | 固定或收起面板 |
| 拖动 | 调整位置并自动保存 |
| 右键 | 刷新、切换深浅色、恢复位置或退出本次显示 |

**读懂双环**　蓝色外环和中心数字显示较短周期，绿色内环显示较长周期，通常为 5 小时和每周。只有一个周期时以面板上的实际标签为准。剩余量不超过 10% 时环变红。超过重置时间仍未收到新记录时，显示横线。

### 登录 Windows 后自动跟随

在资源管理器地址栏输入 `shell:startup`，将 **OrbLink.exe 的快捷方式**放入打开的文件夹。保持原有文件位置。启动项只影响当前 Windows 用户。

OrbLink 识别 Microsoft Store 的 `OpenAI.Codex` 包内的 ChatGPT.exe 或 Codex.exe。仅运行命令行工具、使用其他安装布局时，可单独启动浮球。桌面端最小化或留在托盘时，进程可能仍在运行。

完全退出桌面端后，浮球关闭，OrbLink 继续等待。手动退出浮球后，本次桌面会话内不会自动重开。如需再次显示，直接运行 CodexOrb.exe。

## 数据与隐私

- 每 8 秒检查本地 `CODEX_HOME\sessions`，未设置时使用 `%USERPROFILE%\.codex\sessions`。从最近修改的 12 个 `rollout-*.jsonl` 文件中查找额度快照，每个文件最多回读约 8 MiB。
- 从 `token_count` 事件的 `rate_limits` 计算剩余百分比。软件不会联网，不需要 API Key，不读取 `auth.json`，不保存聊天内容。
- 切换账号或在其他设备使用后，本机记录可能滞后。手动刷新只会重读本地文件。日志格式变化、没有额度记录或记录过旧时，可能无法显示读数。
- 程序目录下的 `position.txt` 存储位置与外观。出现异常时可能写入 `orb.log` 或 `link.log`。反馈问题前请隐藏文件路径等个人信息，勿上传会话日志或凭据。

## 从源码构建

在 Windows 的 PowerShell 中进入项目根目录，使用系统自带的 .NET Framework C# 编译器，无需下载 NuGet 包。

```powershell
.\build.ps1 -Test      # 编译并使用模拟记录测试
.\build.ps1 -Package   # 测试通过后生成免安装 ZIP 和 SHA-256 校验文件
```

输出位于 `dist\`。预编译程序没有代码签名。可用 `Get-FileHash -Algorithm SHA256 .\文件名.zip` 对照同一版本随附的 `.sha256` 文件。

## 卸载

从 `shell:startup` 移除 Codex Orb 快捷方式（如有），在任务管理器中结束 OrbLink.exe，右键退出悬浮球，然后删除解压目录。无需修改 Codex 设置。
