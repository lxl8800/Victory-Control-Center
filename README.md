# Victory Control Center (VCC)

**Victory 可视化控制中心** · Windows 原生轻量图形界面

VCC 是面向社区 [Darner（原 VIctory-NVIDIA）](https://codefloe.com/TrustNo1/Darner) 兼容层的独立可视化设置与运行管理工具，使用 C# / WPF。

**[视频演示（哔哩哔哩）](https://www.bilibili.com/video/BV1s61XzRENf)** · **[项目主页](https://github.com/lxl8800/Victory-Control-Center)** · **[下载与版本更新](https://github.com/lxl8800/Victory-Control-Center/releases/latest)**

## 核心功能

- 按当前画质判断图形组件需求，未使用的图形组件显示“无需安装”，不作缺失警告。

- 综合显卡型号、专用显存、共享 GPU 内存容量和 DXGI 预算、可用系统内存，提供偏保守的流畅、平衡及画质预设。共享条件充足时可适当升档或手动尝试更高画质；详细对照见《使用说明.txt》。
- 独立更新 VCC 自身程序：从可信项目 GitHub Releases 校验并下载 EXE，保留现有设置和所有运行组件。
- 从 CodeFloe 查询 Darner 正式版、更新说明和 SHA-256。有官方附件的版本可校验安装并保留一份回退；无附件时可打开官方发布页按说明下载。旧版 `victory.exe` 仍可使用。
- 查询当前可信兼容层的帮助信息，检查可用参数和命令；不支持的组合不会直接启动。
- 游戏路径及画质独立保存；配置校验、损坏保护、备份、导入和导出。
- 支持本地 DLSS / FidelityFX 组件检测与上游按需下载。
- 着色器预编译、缓存统计、更改 Darner 缓存目录、任务管理、环境诊断及历史性能报告。
- 游戏内置任务控制台；启动器任务日志和 GPU 采样各保留最新 10 份。
- 关闭窗口隐藏到系统托盘；双击托盘恢复，右键退出时确认结束正在运行的相关游戏及兼容层任务。
- 超分及插帧运行证据、驱动报告呈现速率、DXGI 显存采样与 NVIDIA 全卡 GPU 使用率（可用时）。
- 全部启动器源码随项目提供，适合使用 AI 编程工具二次开发。

## 使用

1. 从 [Releases](https://github.com/lxl8800/Victory-Control-Center/releases) 下载 `Victory-Control-Center-v版本-win-x64.zip`，解压即可运行，无须编译。仅更新程序时可直接下载 `GTA6Launcher.exe`。
2. 双击 `GTA6Launcher.exe`，点击“更新兼容层”查看 Darner 正式版。如果上游未上传 EXE，点击“打开官方发布页”，按上游说明获取 `darner.exe`，核对 SHA-256 后放在 VCC 同目录。若从 VCC 安装官方附件，旧可执行文件会移入回退目录。查询失败时，可以粘贴新的仓库或发布页地址并重新查询，成功后保存地址。
3. 选择自行合法取得的完整游戏目录，使用本机推荐画质；按需下载图形组件和预编译。
4. 点击启动。详细操作见 [使用说明.txt](使用说明.txt)。

手动替换兼容层时先退出游戏和编译任务。VCC 使用独立配置并在更新后重新检测参数。首次安装 Darner 时会迁移旧设置、存档和着色器缓存，并移除旧默认目录。AMD PC FSR 是实验路径，普通 FSR 3 插帧在当前参考版本依赖 DLSS。

## 源码构建

需要 Windows x64、Windows PowerShell 5.1 和系统 .NET Framework 4.x / WPF。无需额外 NuGet 包或 .NET SDK。根目录打开 PowerShell：

```powershell
powershell.exe -NoProfile -File .\src\Build.ps1
powershell.exe -NoProfile -File .\src\Test.ps1
```

构建默认输出 `GTA6Launcher.exe`，始终使用唯一的 `src/VCC.ico` 图标。本地开发与 GitHub 使用同一个项目目录、同一份源码和图标，不存在公开版与本机版的区别。新克隆仓库无需游戏、兼容层或厂商 DLL 即可编译和执行源码自测。

安装了可信参考版本的兼容层时，可运行 `src/Test.ps1 -WithVictory` 执行七页回归及本地兼容层测试。可用 `-LayerPath` 指定可信参考 EXE，`-Online` 验证实际发布列表与隔离下载，`-ReportDirectory` 保存报告及截图。测试脚本自动构建专用测试版并隔离数据，无需启动游戏。需要 GitHub Releases 附件时，使用同一源码和图标生成可直接运行的 ZIP、独立 EXE 与 SHA-256：

```powershell
powershell.exe -NoProfile -File .\src\Publish.ps1 -OutputDirectory "$env:TEMP\VCC-Releases" -Repository "lxl8800/Victory-Control-Center"
```

发布标签须与程序版本一致，例如 `v4.1.27.0`。上传独立 `GTA6Launcher.exe`、已编译的 Windows x64 ZIP 及各自的 SHA-256 校验文件，发布说明写入脚本输出的 `SHA-256 of GTA6Launcher.exe: ...`。ZIP 包含 EXE、README 和使用说明，不包含游戏、第三方组件或本机设置。源码可从 GitHub 直接获取，无须维护另一份源码包。构建自动读取 GitHub Actions 仓库或本地 GitHub origin，默认预置 `lxl8800/Victory-Control-Center`，也可指定 `-Repository`。顶部「查看项目更新」打开 Releases；「版本与文件」可查看项目主页或检查并更新 VCC。更新仅替换 EXE，保留设置与第三方组件。若仓库为私有，需有访问权限才能通过浏览器下载；匿名 API 更新需公开可访问的 Releases。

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
| src/LauncherPageTests.cs | 专用七页回归测试（仅测试构建编译） |
| src/VCC.ico | 唯一的 VCC 透明玻璃渐变 V 图标（随源码提交） |
| src/MiamiBanner.jpg, LauncherBanner.cs | 2508 × 627 高清夕阳横幅与渐变遮罩（编入 EXE） |
| src/Build.ps1, Test.ps1, Publish.ps1 | 统一构建、测试、可选打包 |

AI 二次开发请先阅读 [AGENTS.md](AGENTS.md)，版本历史见 [CHANGELOG.md](CHANGELOG.md)。

## 发布与许可

源码仓库和自有 EXE 发布包**默认不包含**游戏文件、兼容层 EXE、NVIDIA/AMD DLL、本机路径、配置、缓存或存档。这些组件由用户自行获取，遵守各自授权及许可证。直接使用本地项目根目录作为 Git 工作目录，不另建发布源码目录。运行文件由 `.gitignore` 排除；公开推送前应审查 staged 文件，忽略规则不影响已经被 Git 跟踪的文件。

启动器源码的正式授权许可证尚待维护者选定；源码随附不等于已经授予任意再分发权。第三方名称和商标归各权利人所有。
