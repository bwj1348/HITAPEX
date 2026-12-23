# HITAPEX 自定义安装界面技术方案

> 本文档即为《自定义安装界面技术方案》评审稿（交付物）。批准后将实现落地，并同步归档为 `docs\自定义安装界面技术方案.md`。

---

## 1. 背景与目标

### 1.1 现状
- 主程序为 WPF（net9.0-windows，FluentWPF 0.10.2），发布采用 `dotnet publish -c Release -r win-x64 --self-contained true`，产物位于 `bin\Release\net9.0-windows\publish\win-x64`。
- 安装/卸载由 Inno Setup（`installer\setup.iss`）承担：admin 权限、默认安装到 `{autopf}\HITAPEX`（Program Files）、中英双语、桌面图标、完成页自绘"运行 HITAPEX"勾选框并经 `ShellExec('runas')` 提权启动（规避 CreateProcess 错误 740）。

### 1.2 替代动机
- Inno 的 UI 定制受限于 Pascal 脚本（`[Code]`），无法与主程序保持一致的视觉体系与交互体验（深色主题、红黑主色、同套字体/控件样式）。
- 采用与主程序同栈的 WPF 自定义安装向导：UI 能力与主程序完全对齐、本地化基础设施（lex:Loc）复用、高 DPI/多分辨率自适应模式复用、单文件分发形态等价。

### 1.3 目标范围
- **功能**：全新安装流程（欢迎/许可协议/安装路径/组件选择/安装进度/完成提示）+ 基础卸载（注册 Windows 卸载入口 + `/uninstall` 卸载模式）。
- **非目标（本阶段）**：内置自动更新/在线下载（由主程序 `SettingsUserControl` 下载安装包并启动安装器完成）、复杂自选组件树。

---

## 2. 需求分析

### 2.1 功能需求
| # | 页面 | 说明 |
|---|---|---|
| F1 | 欢迎 | 产品名/版本/图标，语言选择（zh-CN / en-US） |
| F2 | 许可协议 | 滚动展示许可文本，勾选"已阅读并同意"后方可继续 |
| F3 | 安装路径 | 默认 `Program Files\HITAPEX`，支持浏览/手动输入，实时校验 |
| F4 | 组件选择 | 桌面快捷方式、开始菜单快捷方式、开机自启动（HKCU Run），默认全勾选 |
| F5 | 安装进度 | 总进度条/百分比/当前文件/已用与可用空间；可取消 |
| F6 | 完成 | 成功提示，勾选"运行 HITAPEX"（默认选中）并提权启动 |
| F7 | 卸载 | Windows 设置页"应用"列表可见卸载入口，执行后清理快捷方式/自启动/注册表/文件 |

### 2.2 非功能需求
- **可用性**：左侧步骤导航 + 底部"上一步/下一步/取消"；页面切换淡入动效（0.3s、CubicEase EaseOut，与项目全局约定一致）。
- **反馈**：进度实时、当前文件名、错误行内红字提示、弹窗确认。
- **错误处理**：路径非法/磁盘空间不足/载荷损坏/安装失败的检测与提示；升级失败自动还原备份；取消安装清理已建文件。
- **响应式**：适配 1024×768 ~ 4K 且 100%~200% DPI，窗口等比缩放不溢出、保持居中。
- **本地化**：中英双语即时切换（复用主程序 Locale JSON，新增 `Setup.*` 键段）。
- **安全**：安装器以管理员权限运行（UAC）；完成页启动主程序用 runas 提权（对齐 Inno 行为）；不触碰远程/非授权路径。

---

## 3. 技术选型

### 3.1 开发工具
| 工具 | 用途 | 理由 |
|---|---|---|
| .NET SDK 9.0（net9.0-windows） | 编译运行 | 与主程序同版本，无多运行时负担 |
| Visual Studio 2022（17.14+） / `dotnet build`/`publish` | 开发/构建 | 现有环境；CLI 保证脚本化 CI 可复现 |
| PowerShell 5.1+（`installer\build-setup.ps1`） | 发布管线编排 | Windows 内置，流程化"发布→压缩→打包" |
| git | 版本管理 | 现有仓库 |

### 3.2 编程语言
**C#（.NET 9）**。理由：与主程序同语言同运行时；安装逻辑（文件复制/流式解压/注册表/快捷方式）全部可由托管代码完成；可共享代码与构建产物。

### 3.3 界面库（核心选型）
| 候选 | 评估 | 结论 |
|---|---|---|
| **WPF 原生 + FluentWPF 0.10.2（推荐）** | 与主程序视觉 100% 一致（深色 `#0B0B0B`、主色 `#C60E0E`、Orbitron/Microsoft YaHei）；FluentWPF 已锁定同版本包；无新增渲染栈 | **采用** |
| SharpVectors.Wpf | 主程序已用，SVG 图标（含 ModalDialog 所需 `Group126548508.svg`/`Group4.svg`）直接复用 | 采用（跟随） |
| WPF-UI（ModernWpf 系） | 现代 Mica 效果、API 友好，但与主程序风格不统一，需重做主题映射 | 备选 |
| HandyControl | 控件丰富但主题体系独立，与现有 FluentWPF 混用成本高 | 备选 |
| 自定义浅色/全新主题 | 工作量大且割裂主程序品牌 | 不采用 |

选用结论：**WPF + FluentWPF 0.10.2 + SharpVectors.Wpf**，窗口自绘边框（WindowStyle=None + 透明圆角），控件模板在向导主题（`Styles\WizardTheme.xaml`）内落的行使，与主程序仅共享配色/字体/切图，不引用主程序程序集。

### 3.4 打包方案（核心选型）
| 候选 | 评估 | 结论 |
|---|---|---|
| **单文件 EXE 内嵌 payload.zip（推荐）** | `PublishSingleFile` + `<EmbeddedResource Payload\payload.zip>`；`GetManifestResourceStream` 流式解压入库，峰值内存≈单文件；分发仅 1 个文件，等价 Inno 体验 | **采用** |
| Inno Setup 保留 | 正是本次替换对象 | 不采用 |
| WiX Burn 引导器 | 依赖 WiX 工具链与 .wixproj，学习/维护成本高，UI 仍受 WiX 模板限制 | 备选 |
| 安装器 + 旁路 payload.zip | 构建快、payload 变更免重编安装器，但分发 2 个文件 | 仅调试模式支持（exe 同级 payload.zip 覆盖） |

### 3.5 其他关键组件
| 能力 | 选型 | 说明 |
|---|---|---|
| 目录选择 | `Microsoft.Win32.OpenFolderDialog`（.NET 8+） | 现代原生对话框，替代过时的 FolderBrowserDialog |
| 快捷方式 | WScript.Shell COM（`CreateShortcut`） | 免第三方依赖创建 .lnk（桌面/开始菜单） |
| Zip 解压 | `System.IO.Compression`（ZipArchive） | 流式逐条解压，避免整包读入内存 |
| 卸载入口 | 注册表 `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\HITAPEX` | UninstallString=`"{安装器exe路径}" /uninstall` |

---

## 4. 总体架构

### 4.1 项目结构（新增 2 工程并入 HITAPEX.sln）
```
installer/
  Installer.Core/               # 共享核心库（安装/卸载通用文件操作逻辑）
    PayloadReader.cs            # 内嵌资源"Payload.payload.zip"优先；调试构建支持 exe 同级 payload.zip；OpenPackage():Stream
    FileInstaller.cs            # InstallAsync(Stream, destDir, IProgress<InstallProgress>, CancellationToken)：预扫总字节→流式解压→逐文件进度
    BackupManager.cs            # 升级：备份 %LocalAppData%\HITAPEX\backup\{timestamp}；失败 Restore(destDir, backupDir)
    ShortcutHelper.cs           # 桌面/开始菜单 .lnk（WScript.Shell COM）
    RegistryHelper.cs           # WriteUninstallEntry/RemoveUninstallEntry（HKLM）；ClearAutoStart（兼容清理旧版 HKCU Run 残留）
    ScheduledTaskHelper.cs      # 登录计划任务 HITAPEX_Autostart（ONLOGON, /RL HIGHEST）：开机自启动唯一机制，免UAC提权代启
    PathValidator.cs            # Validate(path)：空/非法字符(\ * : ? " < > |)/非根/盘符根/系统目录/剩余空间
    UninstallerCore.cs          # RunUninstall(appDir)：删快捷方式→清自启动→清卸载键→删目录（重试+\\?\ 兜底）
    Models/InstallOptions.cs    # TargetDir; DesktopShortcut; StartMenuShortcut; AutoStart
    Models/InstallProgress.cs   # Pct; BytesDone; TotalBytes; CurrentFile
  HITAPEX.Setup/                # WPF 向导（app.manifest=requireAdministrator；App 解析 --uninstall）
    Services/LocalizationService.cs, Helpers/LocExtension.cs   # Setup 版（去掉 Settings 持久化）
    Models/InstallContext.cs    # 唯一数据源；SetLanguage → LocalizationService.SetLanguage → 全页即时刷新
    MainWindow.xaml(.cs)        # 宿主：左步骤导航 + 中央内容区 + 底部 上一步/下一步/取消；页面淡入 0.3s CubicEase EaseOut；AutoScale
    Views/{WelcomePage,LicensePage,PathPage,FeaturesPage,ProgressPage,CompletePage,ErrorPage}.xaml(.cs)
    Controls/ModalDialog.*      # 复制主程序并携同 2 个 SVG；Setup 引用 SharpVectors.Wpf
    Styles/WizardTheme.xaml     # 深色/主色/圆角 ProgressBar 模板
  build-setup.ps1               # 发布管线
  output/                       # 产物（gitignore）
```

### 4.2 数据流与状态机
- 唯一数据源 `InstallContext`（DataContext 注入各页）：`TargetDir`、`DesktopShortcut`、`StartMenuShortcut`、`AutoStart`、`Language`、`Result`。
- 页面流转：`Welcome → License → Path → Features → Progress → Complete`。
  - **Next 可用性**：License 需勾选同意；Path 需校验通过（实时红字提示）；Progress 页禁用。
  - **Back**：Welcome 隐藏；License/Path/Features 可返回（Path 修改后重新校验）；Progress 开始后隐藏。
  - **取消**：Progress 页 → `CancellationToken.Cancel()` → FileInstaller finally 删除已建文件 → 有备份则 Restore → 回 Path 页。
  - **异常**：安装任一步异常 → ErrorPage（页内错误 + ModalDialog 确认），明示原因与是否已还原；`DispatcherUnhandledException` 兜底不崩溃。
- 语言切换：`InstallContext.SetLanguage` → `LocalizationService.SetLanguage` → `OnPropertyChanged(null)` → 所有 `{lex:Loc}` 绑定（已 Binding 到索引器）自动刷新；许可文本按新语言重载。

### 4.3 关键实现要点
1. **流式解压**：预扫 entry 求总字节 → 逐条 `ZipArchive` 解压写盘（`FileOptions.SequentialScan`）→ `IProgress<InstallProgress>` 节流上报；**禁止整包 ToArray 读入**。
2. **升级语义**：目标目录已含 HITAPEX.exe → 旧目录**改名**为备份目录（改名宽容占用）→ 写入全新目标 → 失败 Restore。
3. **占用文件**：改名优先于删除；失败则提示"请关闭正在运行的程序"。
4. **长路径**：常规路径优先；`PathTooLongException` 时 `\\?\` 前缀重试。
5. **完成页启动**：`Process.Start(UseShellExecute=true, Verb="runas")` 启动主程序，规避错误 740。
6. **单文件注意**：正式发布仅内嵌 zip；`Assembly.GetEntryAssembly()?.Location` 同级 payload.zip 仅作非单文件调试兜底（单文件运行期 BaseDirectory 指向解压宿主目录，不作为覆盖源）。

---

## 5. 详细开发步骤（每步可编译/可验证）

| 步骤 | 内容 | 验证判据 |
|---|---|---|
| S1 | 创建 `Installer.Core` + `HITAPEX.Setup` 骨架，并入 sln；定义 app.manifest(requireAdministrator)、csproj（条件 EmbeddedResource、Content 链接 locale/LICENSE） | `dotnet build` 通过 |
| S2 | 核心库：PathValidator / RegistryHelper / ShortcutHelper / UninstallerCore | `--uninstall` 冒烟：装个临时目录验证快捷方式/自启动/卸载键/删除 |
| S3 | PayloadReader + FileInstaller（流式解压 + 进度 + 取消/清理） | 构造 zip 验证进度百分比、取消后目标目录恢复原状 |
| S4 | BackupManager 升级备份/还原 | 目标目录预置旧文件，验证失败/取消后还原 |
| S5 | Setup 本地化与 UI 骨架（LocalizationService/LocExtension/主题/ModalDialog+SVG） | 纯 UI 调试构建可运行、语言切换刷新 |
| S6 | Welcome/License/Path/Features 四页 + 状态机 + 校验 | 页面流转与按钮可用性符合 4.2 |
| S7 | build-setup.ps1 全链路 + Progress/Complete 页 | 真实安装全流程通过（见 §6） |
| S8 | 高 DPI/多分辨率适配 + 全回归 | 见 §6 矩阵 |
| S9 | 归档本文档至 `docs\自定义安装界面技术方案.md` | 文档完整 |

`build-setup.ps1` 管线：`dotnet publish HITAPEX.csproj -c Release -r win-x64 --self-contained true` → 排除 `.pdb` 等 → `Compress-Archive`（Optimal）到 `HITAPEX.Setup\Payload\payload.zip` → `dotnet publish HITAPEX.Setup.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true` 产出单文件安装器至 `installer\output`。`.gitignore` 增补：`installer/**/Payload/payload.zip`、`installer/payload_stage/`、`installer/output/`。

---

## 6. 测试要求

### 6.1 功能矩阵
| 用例 | 预期 |
|---|---|
| 全新安装（默认/自定义路径） | 文件完整、注册表/快捷方式/自启动按选择生成 |
| 组件勾选项 × 3 | 桌面/开始菜单快捷方式与 HKCU Run 分别生成/不生成 |
| 许可协议未勾选 | 下一步禁用 |
| 中英切换 | 所有文案即时切换 |
| 完成页"运行 HITAPEX" | runas 启动成功、无 740 错误 |
| 卸载（设置页 → 卸载） | 快捷方式/自启动/卸载键/目录清理 |

### 6.2 异常与边界
| 用例 | 预期 |
|---|---|
| 路径含非法字符/非根/盘符根 | 行内红字阻止下一步 |
| 磁盘空间不足 | 前置检测拦截并提示 |
| 目标已装旧版（升级） | 备份→安装→成功；失败/取消还原 |
| 安装中途取消 | 已建文件删除、备份还原 |
| 主程序运行中升级 | 提示关闭程序 |
| payload 缺失/损坏 | 明确报错页面，不崩溃 |
| 路径含空格/Unicode/长路径(>240) | 安装成功（`\\?\` 兜底） |

### 6.3 兼容性与显示适配
| 用例 | 预期 |
|---|---|
| Windows 10 / 11（x64） | 正常安装/卸载 |
| DPI 100% / 125% / 150% / 200% | 窗口不溢出、等比缩放、居中 |
| 1024×768 最小分辨率 | 完整可操作 |
| 安装过程中改变分辨率/DPI | WndProc 重缩放生效 |

---

## 7. 复用的现有资产与工程事实

**复用资产**（来源路径）：
- 本地化：`Services\LocalizationService.cs`（复制为 Setup 版）、`Helpers\LocExtension.cs`、`Resources\Locales\{zh-CN,en-US}.json`（Content 链接入库并新增 `Setup.*` 键段）。
- 自适应缩放：`MainWindow.xaml.cs` 的 DesignSize + `LayoutTransform` + WndProc（WM_DPICHANGED/0x02E0、WM_DISPLAYCHANGE/0x007E）模式。
- 弹窗：`Controls\ModalDialog.xaml(.cs)` + `Assets\Group126548508.svg`、`Assets\Group4.svg`。
- 许可文本：`installer\LICENSE_english.txt`、`LICENSE_chinesesimplified.txt`。
- 发布产物：`bin\Release\net9.0-windows\publish\win-x64\*`（payload 源）。
- Inno 脚本 `setup.iss`（行为对齐基准，替换后保留作为历史）。

**需知晓的工程事实**：
- 主程序 `app.manifest` **实际为 asInvoker**（记忆中的 requireAdministrator 是安装器侧要求，与本方案一致）。
- 记忆中"Install.Core 共享类库/更新备份还原"**尚未在代码库落地**，本方案即首次落地。

---

## 8. 发布流程（后续）
`build-setup.ps1` 产出 `installer\output\HITAPEX_Setup_v{version}.exe`（单文件）→ 上传到 `ClientInstallerApiService` 所指向的服务器 → 主程序"检查更新"下载新版安装包并启动（沿用现有流程，无需改动主程序）。