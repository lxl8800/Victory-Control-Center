# Victory Control Center (VCC)

**Victory 可视化控制中心** · Windows 原生轻量图形界面

VCC 是面向社区 [Darner（原 VIctory-NVIDIA）](https://git.gtahub.st/TrustNo1/Darner/releases) 和 [Larp](https://github.com/gamingwithhomie/larp) 的独立可视化设置与运行管理工具，使用 C# / WPF。

**[视频演示（哔哩哔哩）](https://www.bilibili.com/video/BV1s61XzRENf)** · **[项目主页](https://github.com/lxl8800/Victory-Control-Center)** · **[下载与版本更新](https://github.com/lxl8800/Victory-Control-Center/releases/latest)**

## 核心功能

- 按当前画质判断图形组件需求，未使用的图形组件显示“无需安装”，不作缺失警告。

- 打开 VCC 时用 Windows 数据检测显卡、DXGI 显存预算、物理内存、主屏和 GPU 硬件调度，按 [Darner F1 推荐规则](https://git.gtahub.st/TrustNo1/Darner/releases/tag/v2026.12.03.01) 生成画质建议。推荐无需安装兼容层或联网，手动设置会保留。
- 支持配置新版 Darner 的简体中文（默认）、Series S 1440P / 4K、HDR10、NIS / AMD CAS 锐化、AMD FSR 自动回退、PlayStation 按键提示和 DualSense 自适应扳机。
- 独立更新 VCC 自身程序：从可信项目 GitHub Releases 校验并下载 EXE，保留现有设置和所有运行组件。
- 从 GTA HUB 查询 Darner 正式版、更新说明和 SHA-256。有官方附件的版本可校验安装并保留一份回退；无附件时可打开官方发布页按说明下载。旧版 `victory.exe` 仍可使用。
- 画质选项不可用时，在参数下方说明原因和解锁方法。
- 查询当前可信兼容层的帮助信息，检查可用参数和命令；不支持的组合不会直接启动。
- 游戏路径及画质独立保存；配置校验、损坏保护、备份、导入和导出。
- 支持本地 DLSS / FidelityFX 组件检测与上游按需下载。
- 「模组」可安装 GHST Trainer 简体中文版，或一键替换已校验的英文版。使用网盘时，将解压后的 `ghst-trainer-zh.dll` 放入启动器同目录的 `mode\GHST-ZH`，刷新状态后即可校验并离线安装。VCC 支持新发布版后，可直接在卡片上更新，保留一份回退 DLL。
- 着色器预编译、缓存统计、更改 Darner 缓存目录、任务管理、环境诊断及历史性能报告。
- 游戏内置任务控制台；启动器任务日志和 GPU 采样各保留最新 10 份。
- 关闭窗口隐藏到系统托盘；双击托盘恢复，右键退出时确认结束正在运行的相关游戏及兼容层任务。
- 超分及插帧运行证据、驱动报告呈现速率、DXGI 显存采样与 NVIDIA 全卡 GPU 使用率（可用时）。
- 全部启动器源码随项目提供，适合使用 AI 编程工具二次开发。

## 使用

1. 从 [GitHub Releases](https://github.com/lxl8800/Victory-Control-Center/releases) 下载 `GTA6Launcher.exe`；想同时取得使用说明可下载 Windows x64 ZIP。两个附件里的启动器相同。
2. 双击 `GTA6Launcher.exe`，点击“更新兼容层”查看 Darner 正式版。如果上游未上传 EXE，点击“打开官方发布页”，按上游说明获取 `darner.exe`，核对 SHA-256 后放在 VCC 同目录。若从 VCC 安装官方附件，旧可执行文件会移入回退目录。查询失败时，可以粘贴新的仓库或发布页地址并重新查询，成功后保存地址。
3. 选择自行合法取得的完整游戏目录，使用本机推荐画质；按需下载图形组件和预编译。
4. 点击「启动游戏」。条件不满足时会说明原因，例如目录错误、缺少兼容层或已有任务在运行。详细操作见 [使用说明.txt](使用说明.txt)。

**更新 VCC**只需从 GitHub Releases 取得新版本的 `GTA6Launcher.exe`。退出游戏、预编译和托盘里的 VCC 后，在原目录替换同名 EXE。现有兼容层、配置、缓存和存档继续沿用，存档共享功能也随新版 EXE 生效。GitHub 源码更新后，需要构建并发布新的 EXE 才能通过 Releases 下载。

在首页「兼容层」选择 Larp。首次安装请将 Windows NVIDIA 的 FULL 包解压到 VCC 同目录，确认 `GTA6Launcher.exe` 旁边有 `Larp\bin\larp.exe`。VCC 可校验并启动 Windows NVIDIA 的 v1.1.6 和 v1.1.8。已有完整安装时，可在退出游戏后将 UPDATE 解压覆盖到原目录，保留 `cache`、`data` 和原配置。从 v1.1.6 升级时，Windows 首次启动会重编管线，已翻译的着色器可以复用。 [v1.1.8 下载](https://github.com/gamingwithhomie/larp/releases/tag/v1.1.8) · [管线缓存变更](https://github.com/gamingwithhomie/larp/releases/tag/v1.1.7)

「画质设置」可配置主机模式、分辨率、超分、插帧、纹理和帧率上限。「高级画质」可调超分锐化、曝光补偿及 NVIDIA Reflex。选项会显示 F10 配置中的实际值或默认值，手动选中的档位在下次启动生效。已通过校验的 v1.1.8 可选 5120 × 1440（32:9），原生超宽适用于游戏 1.0.2.1。

手动放入的 Windows x64 Larp 如果哈希与内置发布记录不同，VCC 会显示当前文件哈希，确认来源后可离线继续启动。确认在本次打开 VCC 期间有效，换成不同哈希的文件时需重新确认。

Larp 使用 VCC 首页的游戏路径。在 `Larp\cache` 和 `Larp\data` 保存缓存和数据，「运行任务」显示启动日志。切换或启动 Larp 时，VCC 会尝试与可信 Darner 共用同一游戏的 saves 和 storage，遇到独立存档会保留数据并提示。Larp 启动会预热已知管线，进入新区域时按需补编。

- **Darner** 适合想通过 VCC 按硬件推荐画质、切换光追和单独预编译着色器的玩家。
- **Larp** 将部分编译好的管线缓存到磁盘，并可释放对应的内存对象。系统内存只有 16 GB 时可以优先尝试 Series S，实际表现随显存、场景和画质变化。对比时请用相同输出分辨率和超分档位，并记录光追和插帧状态。[Larp 内存优化说明](https://github.com/gamingwithhomie/larp/blob/v1.1.6/docs/faq.md)

VCC 启动 Larp 时优先读取同目录 `nvidia-sdk\Streamline\bin\x64` 中的 `nvngx_dlss.dll` 和 `nvngx_dlssg.dll`。两个模型都在时可共用该目录，缺少任意一个则读取 `Larp\bin\dlss`。在「环境诊断」可查看所选路径。

手动替换兼容层时先退出游戏和编译任务。VCC 使用独立配置并在更新后重新检测参数。Darner 自身处理着色器缓存迁移、存档保护和渲染修复。VCC 的手动缓存迁移保留原文件。支持的 AMD 显卡可在「图形 / 插帧技术」选择「自动」尝试 FSR 4，运行时由 Darner 回退到 FSR 3.1。

## 源码构建

需要 Windows x64、Windows PowerShell 5.1 和系统 .NET Framework 4.x / WPF。无需额外 NuGet 包或 .NET SDK。根目录打开 PowerShell：

```powershell
powershell.exe -NoProfile -File .\src\Build.ps1
powershell.exe -NoProfile -File .\src\Test.ps1
```

构建默认输出 `GTA6Launcher.exe`，始终使用唯一的 `src/VCC.ico` 图标。本地开发与 GitHub 使用同一个项目目录、同一份源码和图标，不存在公开版与本机版的区别。新克隆仓库无需游戏、兼容层或厂商 DLL 即可编译和执行源码自测。

安装了可信参考版本的兼容层时，可运行 `src/Test.ps1 -WithVictory` 执行页面回归及本地兼容层测试。可用 `-LayerPath` 指定可信参考 EXE，`-Online` 验证实际发布列表与隔离下载，`-ReportDirectory` 保存报告及截图。测试脚本自动构建专用测试版并隔离数据，无需启动游戏。需要 GitHub Releases 附件时，使用同一源码和图标生成可直接运行的 ZIP、独立 EXE 与 SHA-256：

```powershell
powershell.exe -NoProfile -File .\src\Publish.ps1 -OutputDirectory "$env:TEMP\VCC-Releases" -Repository "lxl8800/Victory-Control-Center"
```

发布标签须与程序版本一致，例如 `v4.1.32.0`。上传独立 `GTA6Launcher.exe`、已编译的 Windows x64 ZIP 及各自的 SHA-256 校验文件，发布说明写入脚本输出的 `SHA-256 of GTA6Launcher.exe: ...`。ZIP 包含 EXE、README 和使用说明，不包含游戏、第三方组件或本机设置。源码可从 GitHub 直接获取，无须维护另一份源码包。构建自动读取 GitHub Actions 仓库或本地 GitHub origin，默认预置 `lxl8800/Victory-Control-Center`，也可指定 `-Repository`。顶部「查看项目更新」打开 Releases；「版本与文件」可查看项目主页或检查并更新 VCC。更新仅替换 EXE，保留设置与第三方组件。若仓库为私有，需有访问权限才能通过浏览器下载；匿名 API 更新需公开可访问的 Releases。

## 项目结构

| 文件 / 模块 | 职责 |
| --- | --- |
| src/Launcher.cs | 入口、单实例、基础设置、自检 |
| src/LauncherWindow.cs, Launcher.xaml | 主界面与画质交互 |
| src/LauncherTray.cs | 系统托盘、关闭与安全退出 |
| src/VccUpdater.cs, LauncherSelfUpdate.cs | VCC 自身程序更新与自动重启 |
| src/LauncherMaintenance.cs, ReleasePicker.cs | 版本管理、更新进度、配置导入导出 |
| src/VictoryCapabilities.cs | 可信 EXE 帮助解析与命令检查 |
| src/VictoryUpdater.cs | 下载、校验、版本回退 |
| src/LauncherPreferences.cs | 配置验证、持久化与恢复 |
| src/HardwareProfile.cs, Diagnostics.cs | 硬件推荐、环境及日志诊断 |
| src/CacheManager.cs, RuntimeManager.cs | 缓存、进程、任务及日志 |
| src/PerformanceReport.cs | 日志性能统计 |
| src/ModernDialog.cs, LauncherResources.cs, UiStyle.cs | UI 资源、共享窗口样式与统一弹窗 |
| src/LauncherPageTests.cs | 页面回归测试（仅测试构建编译） |
| src/VCC.ico | 唯一的 VCC 透明玻璃渐变 V 图标（随源码提交） |
| src/MiamiBanner.jpg, LauncherBanner.cs | 2508 × 627 高清夕阳横幅与渐变遮罩（编入 EXE） |
| src/Build.ps1, Test.ps1, Publish.ps1 | 统一构建、测试、可选打包 |

AI 二次开发请先阅读 [AGENTS.md](AGENTS.md)，版本历史见 [CHANGELOG.md](CHANGELOG.md)。

## 发布与许可

源码仓库和自有 EXE 发布包**默认不包含**游戏文件、兼容层 EXE、NVIDIA/AMD DLL、本机路径、配置、缓存或存档。这些组件由用户自行获取，遵守各自授权及许可证。直接使用本地项目根目录作为 Git 工作目录，不另建发布源码目录。运行文件由 `.gitignore` 排除；公开推送前应审查 staged 文件，忽略规则不影响已经被 Git 跟踪的文件。

启动器源码的正式授权许可证尚待维护者选定；源码随附不等于已经授予任意再分发权。第三方名称和商标归各权利人所有。
