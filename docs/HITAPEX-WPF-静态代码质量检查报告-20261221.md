# HITAPEX WPF 静态代码质量检查报告

2026-12-21  ·  Windows x64  ·  SDK 9.0.318  ·  Git 基点 c5fcf30（含未提交修改与未跟踪源文件）

> **发布建议**　本轮处理 3 项致命问题，Q01、Q03、Q05 均已完成代码修复并通过自动化回归。Q02、Q04 按要求暂缓，仍有 2 项致命问题未处理，建议继续暂缓发布。

## 修复复核 · 2026-12-21

在隔离副本使用 .NET SDK 9.0.318，四个生产工程均完成 Debug 和 Release 非增量编译。每种配置 0 错误，36 条原始警告，按 WPF 重复项去重后 18 处，较原 19 处减少 1 处。每种配置均通过 28 项测试，无失败、无跳过。另完成 win-x64 主程序、自包含单文件 Setup 与 NativeAOT 卸载器发布验证。PowerShell 脚本通过语法解析，两种语言资源均可解析，各 720 个键。

只有已登记的旧安装才能进入升级路径。若原来没有文件清单，只迁移与新包同名的文件并保留同级 .legacy- 唯一备份，其他文件留在原处。新卸载逻辑在缺少可信清单时停止并保留文件，应先通过新版安装器完成迁移。新逻辑不会改变已安装旧版卸载器的行为。

构建时请使用 installer/build-setup.ps1 完整生成新的压缩包和摘要。原工作区旧压缩包未替换，不能直接沿用它发布新版。单纯 build 允许无载荷调试 UI，正式 publish 要求完整载荷。内嵌摘要验证内容一致性，客户端更新通道和发布者认证仍属于 Q04。

验证只使用隔离文件夹、模拟时钟和受控输入。未刷写设备、未运行游戏或管理员安装界面，也未更改实际安装目录、启动项或系统卸载登记。应在设备台架和可还原 Windows 测试机复核断流、安装、升级、卸载与重启。

下方 86 项、335 条诊断、源码清单、依赖结果和其他条目的行号保留首次审查快照。首轮 5 项致命发现中，本轮已修复 3 项，暂缓 2 项。Q01、Q03 和 Q05 的定位已换成修复后的代码位置。其他问题未逐项复审，原始统计不代表当前未解决总数。

### 复核命令

```powershell
dotnet build HITAPEX.sln -c Debug --no-incremental -m:1
dotnet build HITAPEX.sln -c Release --no-incremental -m:1
dotnet test installer/RegressionTests/RegressionTests.csproj -c Debug -m:1
dotnet test installer/RegressionTests/RegressionTests.csproj -c Release -m:1
```

## 初查基线

**86 项主表问题**　致命 5 ｜ 严重 29 ｜ 警告 43 ｜ 提示 9　　**335 条工具诊断单列**

[离线筛选版](./HITAPEX-WPF-静态代码质量检查报告-20261221.html)　[致命问题](#致命问题)　[严重问题](#严重问题)　[警告问题](#警告问题)　[提示问题](#提示问题)　[构建警告](#构建警告)　[未使用代码](#未使用代码)　[文档注释](#文档注释)　[推荐规则](#推荐规则)

## 初查范围与口径

按当前工作区快照检查主程序、HITAPEX.Setup、HITAPEX.Uninstaller 和 Installer.Core。覆盖 136 个 C# 文件（46,863 行）和 31 个 XAML 文件（18,894 行），包含基座参数页、力反馈曲线、设置生成文件及所有安装子工程。另查 40 个工程、发布、资源与脚本文件，合计 207 个文本文件、71,707 行。文件清单见末尾。

主表 Q 按可独立安排修复的问题归组，5 项致命、29 项严重、43 项警告、9 项提示。附录 B、U、X、A 保存工具诊断，可能与主表或彼此指向同一原因，不相加作为缺陷总数。行号从 1 开始，工具项额外标出列号。链接指向当前仓库相对路径。

致命表示若满足触发条件，可能导致设备输出失控、不可逆误删或高权限执行不可信程序，建议阻断发布。严重涉及安全边界、关键功能失败或数据损失。警告代表局部故障、边界缺失或需测量的性能风险。提示为维护与规范建议。该分级是本次工程判断，漏洞库等级单列。

全量执行文件清点、编译、语义分析、模式扫描与配置解析，人工复核关键数据流和跨文件调用链。未发现仓库级 .editorconfig 或集中式分析规则。命名和风格使用项目现有写法及 SDK 推荐规则，未把全部分析器建议视作违反强制规范。

## 依赖公告与版本依据

[A · Microsoft 安全公告 CVE-2026-111497](https://github.com/advisories/GHSA-p3jp-9v83-76w9)　NuGet 评级 High。9.0 分支从 9.0.22 起修复该项，10.0 分支从 10.0.14 起修复。公告版本范围同时涵盖 ILCompiler 与 Windows x64 运行时。

[B · Microsoft .NET 支持周期](https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core)　截至本次检查，.NET 9 和 .NET 8 均已结束支持，.NET 10 LTS 的支持期至 2028-11-14。迁移时应使用目标分支仍受支持的最新维护补丁。

## 致命问题

**修复状态**　Q01、Q03、Q05 已修复。Q02、Q04 暂缓。最后一列包含本轮实际修改、验证结果及原建议。

| 编号 | 严重程度 | 问题类型 | 所在文件路径及行号 | 问题描述 | 修复建议 |
|---|---|---|---|---|---|
| Q01 | 致命 | 设备安全<br>**已修复 · 待硬件验收** | [Services/TorqueSnapshot.cs L4-45](../Services/TorqueSnapshot.cs#L4)<br>[Services/TelemetryService.cs L239-269,546-605,639-679,861-878](../Services/TelemetryService.cs#L239)<br>[installer/RegressionTests/TorqueTests.cs L22-87](../installer/RegressionTests/TorqueTests.cs#L22) | **初查**　iRacing 一旦有过扭矩快照，即使后续状态过期、取数失败，独立线程仍循环发送旧的六个样本，并写入新的时间戳。上位机没有失效期限。设备是否另有保护尚未验证。 | **修改内容**　每个 iRacing 会话单独保存六个有限且在协议范围内的扭矩样本，读取和写入均加锁。失联、取数失败、状态未知、快照过期或停止时停止下发旧值。发送锁内逐台复核，旧会话请求不能停止新会话。状态 API 不可用时保留普通三包遥测的兼容路径。<br><br>**验证结果**　两种配置各 6/6 通过。验证了 0x6104 包格式、样本复制、超时边界、断连、无效值、恢复及会话隔离。100 ms 为本次选择的扭矩年龄上限，约 6 个 60 Hz 采集周期，按 SDK 阈值取更短者，扣除来源年龄和本地耗时。待台架确认实际停发时序、设备失联保护及高负载表现。<br><br>**初查建议**　记录最后有效帧的单调时间和会话号。过期、断连或停止时立即停止使用旧值，按设备协议进入安全态。用模拟时钟验证过期后不再发送旧扭矩。 |
| Q02 | 致命 | 设备安全<br>**暂缓处理** | [Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 393,633-649,1991-1997,2595-2603,2676-2687](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L393)<br>[Services/PresetApplyService.cs 丨 283-298](../Services/PresetApplyService.cs#L283)<br>[Services/GameProcessMonitor.cs 丨 359-372](../Services/GameProcessMonitor.cs#L359) | 手动开启高扭矩有确认窗，应用预设时却抑制该弹窗。游戏自动应用直接下发模式和扭矩，找不到主窗口时确认方法也直接放行。用户未选免提示时仍可能无确认切换。 | **修改内容**　按本轮要求保持原有高扭矩模式确认逻辑。<br><br>**验证结果**　未做专项修复及验收，原风险仍存在。<br><br>**初查建议**　在最终下发前统一核验设备、模式变化和授权，不能确认就保持安全模式。验证按钮、导入、自动应用、重连四条路径。 |
| Q03 | 致命 | 数据丢失<br>**已修复 · 待整机验收** | [installer/Installer.Core/PathValidator.cs L12-77,196-205](../installer/Installer.Core/PathValidator.cs#L12)<br>[installer/Installer.Core/InstallManifest.cs L9-40,56-103,109-135](../installer/Installer.Core/InstallManifest.cs#L9)<br>[installer/Installer.Core/RegistryHelper.cs L18-58](../installer/Installer.Core/RegistryHelper.cs#L18)<br>[installer/Installer.Core/BackupManager.cs L18-85](../installer/Installer.Core/BackupManager.cs#L18)<br>[installer/Installer.Core/FileInstaller.cs L42-60,87-103](../installer/Installer.Core/FileInstaller.cs#L42)<br>[installer/Installer.Core/UninstallerCore.cs L28-63](../installer/Installer.Core/UninstallerCore.cs#L28)<br>[installer/Installer.Core/SelfRemoval.cs L79-121,163-180](../installer/Installer.Core/SelfRemoval.cs#L79)<br>[installer/HITAPEX.Setup/MainWindow.xaml.cs L721-753,795-811,841-862](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L721)<br>[installer/setup.iss L65-68](../installer/setup.iss#L65)<br>[installer/RegressionTests/InstallationTests.cs L39-180](../installer/RegressionTests/InstallationTests.cs#L39) | **初查**　自定义路径允许已有非空普通目录。即使其中有其他文件，也可登记为安装目录。卸载通过登记校验后逐项递归删除，旧版 Inno 脚本也整目录清理。普通文件夹的非空校验已复测，未执行删除。 | **修改内容**　新安装只允许空目录或新目录，已有非空目录须符合已登记安装条件。预检相对路径、重复项和重解析点。HKLM 中保存绑定目录的产品文件清单。升级按清单备份，解压独占新建；卸载只删除登记文件及空目录，自删除及重启兜底只处理 uninstall.exe。旧 Inno 脚本取消整目录清理。<br><br>**验证结果**　两种配置各 16/16 通过。涵盖非空及临时变化目录、无效清单、路径边界、升级、取消、冲突回滚、缺文件重试和延迟清理路径。真实载荷解压 437 个文件并逐一比对，通过清单清理后根目录及子目录的两份用户文件均原样保留。未执行真实注册表写入、自删除、重启或 Inno 编译。<br><br>**初查建议**　仅接受空目录或有可信产品清单的旧安装，必要时自动建专属子目录。卸载按清单移除，保留未知文件。在临时目录中放置哨兵文件验证其保留。 |
| Q04 | 致命 | 更新安全<br>**暂缓处理** | [Services/Data/Api/ApiEnvironment.cs 丨 17,35-45](../Services/Data/Api/ApiEnvironment.cs#L17)<br>[Properties/Settings.settings 丨 29-30](../Properties/Settings.settings#L29)<br>[Services/Data/Api/ClientInstallerApiService.cs 丨 161,204-213,253-266](../Services/Data/Api/ClientInstallerApiService.cs#L161)<br>[Views/SettingsUserControl.xaml.cs 丨 1627-1630,1654,1775-1783](../Views/SettingsUserControl.xaml.cs#L1627)<br>[app.manifest 丨 21](../app.manifest#L21) | 默认更新元数据走 HTTP，预期摘要与下载地址来自同一响应。下载后虽校验 SHA-256，仍缺少独立可信的发布者验证。主程序以管理员身份启动下载文件。 | **修改内容**　按本轮要求保持客户端下载地址、验证策略及启动逻辑。<br><br>**验证结果**　未做专项修复及验收。Q05 的内嵌摘要不能证明更新程序的发布者身份。<br><br>**初查建议**　生产端只接受受信 HTTPS 源并检查跳转。以固定发布者或独立签名清单核验版本、文件与签名，启动前再验证，校验失败禁止运行。 |
| Q05 | 致命 | 安装包来源<br>**已修复 · 发布验证通过** | [installer/Installer.Core/PayloadReader.cs L11-43](../installer/Installer.Core/PayloadReader.cs#L11)<br>[installer/HITAPEX.Setup/HITAPEX.Setup.csproj L30-46](../installer/HITAPEX.Setup/HITAPEX.Setup.csproj#L30)<br>[installer/build-setup.ps1 L24,50-62](../installer/build-setup.ps1#L24)<br>[installer/Installer.Core/InstallManifest.cs L13-41](../installer/Installer.Core/InstallManifest.cs#L13)<br>[installer/HITAPEX.Setup/MainWindow.xaml.cs L726-753](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L726)<br>[installer/RegressionTests/PayloadTests.cs L10-59](../installer/RegressionTests/PayloadTests.cs#L10) | **初查**　安装器在 Release 中也优先读取同目录外置 payload.zip。该文件存在时内嵌包被忽略，管理员安装流程未经来源验证即写入软件文件。 | **修改内容**　正式构建只取内嵌载荷。打包脚本在加入卸载器后生成 SHA-256 摘要，发布前及运行时分别核对。解压前验证路径、重复项及非空的 HITAPEX.exe 和 uninstall.exe。外置 payload.zip 仅在 Debug 构建且显式设置 HITAPEX_DEBUG_PAYLOAD=1 时启用。<br><br>**验证结果**　两种配置各 6/6 通过。验证外置包开关、摘要不符、缺失或空入口。实测缺摘要、摘要不匹配均被 Release 发布校验拒绝。完整的新载荷通过单文件发布，读取发布阶段的安装器程序集内嵌资源并复核摘要成功。未对安装器做发布者验签。<br><br>**初查建议**　把外置包限制在显式调试模式。正式安装只读签名覆盖的内嵌资源，写入前校验清单与必需文件，缺失时中止。 |

## 严重问题

| 编号 | 严重程度 | 问题类型 | 所在文件路径及行号 | 问题描述 | 修复建议 |
|---|---|---|---|---|---|
| Q06 | 严重 | 依赖漏洞 | [installer/HITAPEX.Uninstaller/HITAPEX.Uninstaller.csproj 丨 17](../installer/HITAPEX.Uninstaller/HITAPEX.Uninstaller.csproj#L17)<br>[installer/build-setup.ps1 丨 28-30,52,72](../installer/build-setup.ps1#L28)<br>[installer/payload_stage/HITAPEX.deps.json 丨 17-18](../installer/payload_stage/HITAPEX.deps.json#L17) | 在线 NuGet 审计命中自动引用的 Microsoft.DotNet.ILCompiler 9.0.20。另在现有 payload.zip 的 HITAPEX.deps.json 确认 win-x64 运行时 9.0.20。均落入 CVE-2026-111497 的 Brotli 解码受影响范围。未确认本应用会处理不可信 Brotli 流。 | 升级 SDK、NativeAOT 工具和自包含运行时，优先迁往受支持的 .NET 10 最新维护版。重新发布三种程序并复查包内清单与公告 A。 |
| Q07 | 严重 | 依赖支持期 | [HITAPEX.csproj 丨 5](../HITAPEX.csproj#L5)<br>[installer/HITAPEX.Setup/HITAPEX.Setup.csproj 丨 5](../installer/HITAPEX.Setup/HITAPEX.Setup.csproj#L5)<br>[installer/HITAPEX.Uninstaller/HITAPEX.Uninstaller.csproj 丨 5](../installer/HITAPEX.Uninstaller/HITAPEX.Uninstaller.csproj#L5)<br>[installer/Installer.Core/Installer.Core.csproj 丨 4](../installer/Installer.Core/Installer.Core.csproj#L4)<br>[installer/build-setup.ps1 丨 28,52,72](../installer/build-setup.ps1#L28) | 四个工程均面向 net9.0-windows，.NET 9 已于 2026-11-10 结束支持。自包含分发会保留构建时的运行时。 | 统一迁移至受支持的 LTS，锁定 SDK 并按补丁周期重打包。验证 WPF、串口、NativeAOT 和单文件启动，见依据 B。 |
| Q08 | 严重 | 凭据管理 | [Services/Data/Api/ApiEnvironment.cs 丨 20,47-53](../Services/Data/Api/ApiEnvironment.cs#L20)<br>[Services/Data/Api/ApiClient.cs 丨 64-66](../Services/Data/Api/ApiClient.cs#L64) | 内置共享 API 令牌在环境变量缺失时直接使用，随客户端分发。集中到一个常量仍会把凭据交给每个安装实例，权限与有效性未在线尝试。 | 撤销并轮换现有凭据，服务端保管长期密钥，桌面端改用短期最小权限凭证。检查历史发布物和仓库历史。 |
| Q09 | 严重 | 传输与认证 | [Services/Data/Api/ApiEnvironment.cs 丨 17,35-45](../Services/Data/Api/ApiEnvironment.cs#L17)<br>[Services/Data/Api/ApiClient.cs 丨 74-78](../Services/Data/Api/ApiClient.cs#L74)<br>[Services/Data/Api/UserApiService.cs 丨 145-150,191-196](../Services/Data/Api/UserApiService.cs#L145)<br>[Services/PasswordHasher.cs 丨 13-19](../Services/PasswordHasher.cs#L13) | 默认地址是明文 HTTP，账号请求包含固定的密码摘要、验证码或 Bearer 凭据。客户端摘要也属于登录凭据，地址覆盖值缺少协议与主机校验。 | 生产配置强制 HTTPS、限定主机并对不合法配置显式报错。服务端负责安全口令存储，避免把可复用摘要当作传输保护。 |
| Q10 | 严重 | 固件真实性 | [Services/Data/Api/FirmwareApiService.cs 丨 170-174,191-209,242-255](../Services/Data/Api/FirmwareApiService.cs#L170)<br>[Views/SettingsUserControl.xaml.cs 丨 596-605,662-680](../Views/SettingsUserControl.xaml.cs#L596)<br>[Services/Data/Api/ApiEnvironment.cs 丨 17](../Services/Data/Api/ApiEnvironment.cs#L17) | 固件下载检查长度和摘要，但摘要来自相同的默认 HTTP 元数据通道，未见客户端验证独立固件签名。设备端签名机制未知。 | 对型号、硬件版本、组件和内容做签名绑定。刷写前验证整组清单，验证失败不得进入升级模式，并核对下位机校验能力。 |
| Q11 | 严重 | 更新文件生命周期 | [Services/Data/Api/ClientInstallerApiService.cs 丨 222-226](../Services/Data/Api/ClientInstallerApiService.cs#L222)<br>[Views/SettingsUserControl.xaml.cs 丨 1590-1593,1650-1660,1699-1724,1775-1783](../Views/SettingsUserControl.xaml.cs#L1590) | 以 URL 文件名在共享临时目录直接覆盖写入。取消启动后仅保留路径，重试时没有重新核实文件与原下载一致。 | 为每次下载创建受限的唯一目录，独占创建文件，保留已签名的预期身份，首次及重试启动均做一致性与发布者核验。 |
| Q12 | 严重 | 权限边界 | [app.manifest 丨 21](../app.manifest#L21)<br>[Services/Data/GameDataService.cs 丨 84-92](../Services/Data/GameDataService.cs#L84)<br>[Services/GameLauncher.cs 丨 34-55](../Services/GameLauncher.cs#L34) | 日常界面全程请求管理员权限，游戏路径可来自用户缓存。自定义启动仅检查文件存在后交给 Shell，启动对象有继承提升权限的风险。 | 主界面以普通用户运行，把确需提升的操作拆到受限辅助进程。启动游戏时校验目标类型并使用普通用户上下文。 |
| Q13 | 严重 | 隐私日志 | [Services/Data/Api/ApiClient.cs 丨 106-107,202-203,287,304-305,411-412](../Services/Data/Api/ApiClient.cs#L106)<br>[Views/LoginPopup.xaml.cs 丨 689](../Views/LoginPopup.xaml.cs#L689)<br>[Views/SettingsUserControl.xaml.cs 丨 1379](../Views/SettingsUserControl.xaml.cs#L1379) | 调试输出包含完整请求和响应正文，以及邮箱、密码长度等数据。登录及重置流程可包含认证材料。仅确认 Debug 输出路径。 | 改用字段白名单，只保留方法、状态、耗时和关联号。以虚拟账号检查调试输出、诊断包与崩溃日志。 |
| Q14 | 严重 | 回滚数据丢失 | [installer/HITAPEX.Setup/MainWindow.xaml.cs 丨 818-842,854](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L818)<br>[installer/Installer.Core/BackupManager.cs 丨 72-92](../installer/Installer.Core/BackupManager.cs#L72) | 删除旧版备份后仍执行可能抛错的进度等待和页面切换。异常处理继续调用 Restore，后者先删除当前目录再尝试移动已删除的备份，且提示按备份字符串判断恢复成功。 | 明确提交点，提交后 UI 失败不得回滚。恢复前验证备份完整，先安全置换再清理。按 Restore 实际返回值展示结果。 |
| Q15 | 严重 | 备份清理 | [installer/Installer.Core/BackupManager.cs 丨 19-31,50-58,160-168](../installer/Installer.Core/BackupManager.cs#L19) | 不同卷时共用盘根下 HITAPEXBackup。每次备份前删除该根下全部子目录，未检查归属、时间或正在进行的恢复，可能丢失其他内容或唯一可用备份。 | 隔离产品与安装实例，按带所有权标识的清单清理已提交且过期的备份。失败回滚和并行安装期间禁止回收。 |
| Q16 | 严重 | 安装事务 | [installer/Installer.Core/FileInstaller.cs 丨 81-114,163-176,201-225](../installer/Installer.Core/FileInstaller.cs#L81) | 解压逐条检查并以 Create 写最终路径，成功后才记入清理列表。中途写失败会遗留半文件，发现非法条目直接返回，已覆盖文件也无法按原内容恢复。 | 先完整校验清单，在独立暂存目录解压和检查，再切换目录。所有失败出口共用回滚逻辑，验证中断第二个文件时原目录不变。 |
| Q17 | 严重 | 进程控制 | [installer/HITAPEX.Setup/MainWindow.xaml.cs 丨 140-159,210-222,630-646](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L140) | 安装器按进程名枚举，排除少数 PID 后直接结束整个进程树。未核对登记的程序路径，可能关闭另一安装副本或连带关闭子进程。 | 按路径与进程身份定位本实例，先请求正常退出。超时明确提示受影响目标，避免默认终止整棵进程树。 |
| Q18 | 严重 | 固件结果误报 | [Views/SettingsUserControl.xaml.cs 丨 521-526,599-619,731-748,2409-2418,2435-2455](../Views/SettingsUserControl.xaml.cs#L521) | 单台更新在下载、刷写失败或取消后可正常返回，批处理据此记作成功。部分设备缺少固件时也可能未进入失败汇总。 | 让单台操作返回成功、失败、取消、跳过及原因。按返回值汇总，用一台成功、一台校验失败和一台无包验收。 |
| Q19 | 严重 | 升级目标识别 | [Services/Usb/FirmwareUpdateService.cs 丨 177-191,349-357,536-544](../Services/Usb/FirmwareUpdateService.cs#L177) | 等待升级模式重连只比较 VID/PID。多台同型号设备同时连接时，首个匹配者可能与原升级对象不同。 | 关联稳定序列号或 USB 拓扑，身份无法唯一确认时停止刷写并提示只连接目标设备。用模拟重连乱序测试。 |
| Q20 | 严重 | 串口重连 | [Services/Usb/UsbSerialManager.cs 丨 328-349](../Services/Usb/UsbSerialManager.cs#L328)<br>[Services/Usb/DeviceSerialChannel.cs 丨 246-258,293-308,326-354](../Services/Usb/DeviceSerialChannel.cs#L246) | 通道报错后从字典移除并解绑，未关闭旧串口就创建新通道。部分串口错误发生时旧句柄仍持有端口，导致后续重连失败或读循环残留。 | 按设备串行关闭故障通道并等待读循环退出，再开启新通道。模拟仍占用端口的错误，验证只保留一个句柄。 |
| Q21 | 严重 | 热拔插逻辑 | [Services/Usb/UsbDeviceDiscovery.cs 丨 159-185](../Services/Usb/UsbDeviceDiscovery.cs#L159)<br>[Models/Usb/UsbDeviceInfo.cs 丨 56](../Models/Usb/UsbDeviceInfo.cs#L56)<br>[Services/Usb/UsbSerialManager.cs 丨 180-195](../Services/Usb/UsbSerialManager.cs#L180) | 轮询降级仅保留端口名，移除事件重建的对象没有 VID/PID。管理器使用含 VID/PID 的 DeviceKey 删除，因此拔出设备后旧通道和列表项可能保留。 | 保存端口到完整设备快照的映射，比较完整身份并用原对象上报移除。覆盖 WMI 不可用和端口复用。 |
| Q22 | 严重 | HID 阻塞 | [Services/Usb/HidService.cs 丨 182-213,267-287,482-504](../Services/Usb/HidService.cs#L182) | 发现循环直接调用异步 ReadLoop。第一次 await 前会同步执行 ReadFile，设备迟迟无首帧时会阻塞后续设备发现。原生读取返回 false 也未将通道置错。 | 把可取消读取与发现循环隔离，区分超时、移除及失败并释放句柄。验证无首帧时第二台设备仍能被发现。 |
| Q23 | 严重 | 预设写入结果 | [Services/PresetApplyService.cs 丨 118-126,197,216-229,263,298-309](../Services/PresetApplyService.cs#L118)<br>[Services/Usb/DeviceProtocolService.cs 丨 1296-1322](../Services/Usb/DeviceProtocolService.cs#L1296)<br>[Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 555,581,1993-2005](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L555) | 参数发送和名称写入都返回布尔值，但调用方未判断。中间帧失败后仍可写名称、重置修改状态并记录已应用，界面与硬件不一致。 | 集中封装每步写入和确认，失败时中止后续步骤并标记部分应用。回读确认后更新名称和 UI。 |
| Q24 | 严重 | 预设持久化 | [Services/PresetService.cs 丨 307-344](../Services/PresetService.cs#L307)<br>[Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 1263-1274](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L1263)<br>[Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 732](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L732)<br>[Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 636](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L636) | 保存捕获异常后只记调试信息，调用者继续清除未保存标志或显示成功，重试对话框无法获知写盘失败。 | 保存返回明确结果或传播异常，写入成功后再更新快照和修改标志。模拟磁盘满与拒绝访问。 |
| Q25 | 严重 | 预设数据丢失 | [Services/PresetService.cs 丨 312-316,346-366](../Services/PresetService.cs#L312) | 加载失败与文件不存在都返回空列表。按设备保存时会用某一类型的新数据覆盖整个 personal.json，其他设备的预设可能丢失。 | 区分文件缺失和损坏，读取失败禁止覆盖。用同目录临时文件、校验、原子替换和上次成功备份。 |
| Q26 | 严重 | 参数验证 | [Services/Data/Api/DevicePresetApiService.cs 丨 273-279](../Services/Data/Api/DevicePresetApiService.cs#L273)<br>[Services/PresetService.cs 丨 205-213,289-300,462-475](../Services/PresetService.cs#L205)<br>[Services/PresetApplyService.cs 丨 208-229,249-263,298-309](../Services/PresetApplyService.cs#L208) | 导入入口调用 Validate，但云端和缓存反序列化后可直接下发。数组长度不符时固定索引会抛错，基座可能已经下发首条命令。 | 所有来源通过同一模型校验，先验证并构造完整指令组，再发送第一条命令。测试空数组、短数组和不兼容型号。 |
| Q27 | 严重 | 安全模式一致性 | [Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 431-432,2577-2580,2641-2650](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L431)<br>[Models/Usb/BasePresetSnapshot.cs 丨 195-212](../Models/Usb/BasePresetSnapshot.cs#L195)<br>[Services/PresetApplyService.cs 丨 287-298](../Services/PresetApplyService.cs#L287) | 安全模式 UI 将力矩固定为 2 Nm、回盘速度固定为 20，自动应用却原样使用预设百分比。模型允许安全模式与 100% 同时出现。固件是否再次限制待核实。 | 在统一下发服务中按实际型号换算、限制安全模式参数。型号或量程未知时不发送超出已知范围的值，对比手动和自动帧。 |
| Q28 | 严重 | 遥测时序 | [Services/TelemetryService.cs 丨 484-532,617-623,650-654](../Services/TelemetryService.cs#L484) | 后台循环异步排队执行无会话标识的 Stop。若旧任务晚于新会话启动才执行，可能停止新会话。线程 Join 超时后仍释放资源和停止 SDK。 | 以会话代次隔离停止请求，等待旧线程确认退出或进入明确故障态。快速切换游戏并模拟 SDK 超时，核对新会话存活。 |
| Q29 | 严重 | 导航状态 | [MainWindow.xaml.cs 丨 813-874](../MainWindow.xaml.cs#L813)<br>[Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 1230-1243,1309-1325](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L1230)<br>[Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 773-776,826-834](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L773)<br>[Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 677-693](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L677) | 导航保护标志只在两个外层回调中复位。保存目标找不到等情况进入重试弹窗，在该弹窗取消只隐藏窗口，不回调外层，后续导航直接返回。 | 用可等待的保存、放弃、取消枚举串联弹窗，在导航入口 finally 复位。验证重试后取消仍可再次导航。 |
| Q30 | 严重 | 认证状态 | [Services/Data/Api/ApiClient.cs 丨 110-113,246-250,307-310,414-416](../Services/Data/Api/ApiClient.cs#L110)<br>[Views/LoginPopup.xaml.cs 丨 717,798](../Views/LoginPopup.xaml.cs#L717) | 成功响应直接反序列化并以非空断言包装。空正文或非法 JSON 可能抛 JsonException，正文为 JSON null 时包装器读取 Data 可能空引用。 | 在请求层显式处理 204、空体、null 和架构不符，返回结构化协议错误。用模拟 HTTP 响应覆盖这些情况。 |
| Q31 | 严重 | 会话恢复 | [Services/Data/Api/UserApiService.cs 丨 53-81,99-125](../Services/Data/Api/UserApiService.cs#L53)<br>[Services/Data/Api/ApiClient.cs 丨 318-319](../Services/Data/Api/ApiClient.cs#L318) | 刷新返回网络错误或服务端失败时也清除本地登录。解密失败时却可能残留非空设置，被 IsLoggedIn 判断为已登录。全局 401 回调还会清除不相关会话。 | 按会话代次绑定请求，只在确认当前凭据失效时清除。区分离线、待恢复和已认证，用过期响应、断网恢复与损坏设置验证。 |
| Q32 | 严重 | 非幂等重试 | [Services/Data/Api/ApiClient.cs 丨 48-56,244-246,289-338](../Services/Data/Api/ApiClient.cs#L48)<br>[Services/Data/Api/UserApiService.cs 丨 145-150,289-293](../Services/Data/Api/UserApiService.cs#L145) | 所有 JSON 写请求沿用统一重试，包括验证码和修改密码。遇到 5xx 或网络异常可能最多发送四次，无法区分服务端已完成但响应丢失。 | 默认只自动重试幂等操作。确需重试的写操作配合服务端幂等键、去重和限流，验证响应丢失时只产生一次业务变更。 |
| Q33 | 严重 | 外部文件安全 | [Services/TelemetryConfigService.cs 丨 45-60,114,170-184,249,346,408,449-463,694-706](../Services/TelemetryConfigService.cs#L45) | 多处直接覆盖游戏配置或插件。WRC 再次部署还会先用历史备份覆盖当前 DLL，游戏升级后可能恢复到不兼容的旧版本。多文件操作中断会留下混合版本。 | 先确认目标与游戏版本，仅修改必要配置项。为原件留版本化备份，记录每步结果并能回滚。无法确认原件版本时停止替换。 |
| Q34 | 严重 | 卸载结果 | [installer/Installer.Core/UninstallerCore.cs 丨 50-65,74-95](../installer/Installer.Core/UninstallerCore.cs#L50)<br>[installer/Installer.Core/SelfRemoval.cs 丨 128-137,212-226](../installer/Installer.Core/SelfRemoval.cs#L128)<br>[installer/HITAPEX.Setup/App.xaml.cs 丨 39-44,153-173](../installer/HITAPEX.Setup/App.xaml.cs#L39) | 删除用尽重试后忽略失败，延迟删除返回值未核实，仍可能清除注册表并报告成功。Setup 的卸载入口无论内部结果如何均退出 0。 | 区分已完成、等待重启、部分失败和拒绝执行。核对剩余文件并保留修复入口，将实际结果传递到界面与退出码。 |

## 警告问题

| 编号 | 严重程度 | 问题类型 | 所在文件路径及行号 | 问题描述 | 修复建议 |
|---|---|---|---|---|---|
| Q35 | 警告 | 固件检查 | [Views/SettingsUserControl.xaml.cs 丨 2125-2169,2205-2210,2276-2291](../Views/SettingsUserControl.xaml.cs#L2125)<br>[Services/Usb/FirmwareUpdateService.cs 丨 880-893](../Services/Usb/FirmwareUpdateService.cs#L880) | 固件请求失败、配置无效或版本不可读也可能进入“已是最新”分支。解析失败时按字符串比较版本，不能可靠处理未知值和多位数字。 | 分开请求失败、无推荐、未知版本和确认为最新。只比较有效规范化版本，异常结果允许重试。 |
| Q36 | 警告 | 客户端版本 | [Models/ClientInstallerInfo.cs 丨 51-54](../Models/ClientInstallerInfo.cs#L51)<br>[Views/SettingsUserControl.xaml.cs 丨 1534-1557](../Views/SettingsUserControl.xaml.cs#L1534) | Version.TryParse 失败后返回 0.0.0.0，非空但格式错误的推荐版本会被显示为已是最新。 | 将解析失败作为无效元数据处理，约定前缀和预发布语义，测试空值、v 前缀和非法版本。 |
| Q37 | 警告 | WPF 绑定 | [Views/SettingsUserControl.xaml.cs 丨 36-59,254,693-700,733-747](../Views/SettingsUserControl.xaml.cs#L36)<br>[Views/SettingsUserControl.xaml 丨 1008-1038](../Views/SettingsUserControl.xaml#L1008) | DeviceItem 是普通属性对象，更新进度和失败状态直接写属性。ObservableCollection 仅通知集合变动，已有行的版本、状态和背景可能停留在旧值。 | 实现属性通知或替换集合元素。模拟更新失败，验证无需切页就能看到失败状态。 |
| Q38 | 警告 | 更新生命周期 | [Views/SettingsUserControl.xaml.cs 丨 119-135,1503-1517,1608-1630,1699-1714](../Views/SettingsUserControl.xaml.cs#L119) | 本地化变化会清空更新上下文并重置进行中标志，已有下载任务仍可能回写。多次新建取消源只取消旧对象，没有统一释放。 | 把文案刷新与任务状态分开，每次操作持有独立上下文和代次。完成后释放取消源，只允许当前任务更新界面。 |
| Q39 | 警告 | 异常复位 | [Views/SettingsUserControl.xaml.cs 丨 244-262,504-507,749-756](../Views/SettingsUserControl.xaml.cs#L244) | 单机固件更新先置忙并创建取消源，到动态构造并显示对话框后才进入 try。对话框初始化异常会跳过 finally，后续更新被忙标志拦住。 | 成功取锁后立即进入 try，所有 UI 构建均纳入保护。注入对话框创建失败后确认可重试。 |
| Q40 | 警告 | 取消语义 | [Services/Usb/FirmwareUpdateService.cs 丨 789-805](../Services/Usb/FirmwareUpdateService.cs#L789)<br>[installer/Installer.Core/FileInstaller.cs 丨 119-122,144-159,174-176](../installer/Installer.Core/FileInstaller.cs#L119) | 重连等待将外部取消与超时合并为 null。安装写入把 OperationCanceledException 转成写入失败，外层取消分支无法识别。 | 对调用者取消单独捕获并重新抛出，再映射内部超时。分别验证等重连、复制中和条目间取消。 |
| Q41 | 警告 | 下载清理 | [Services/Data/Api/ClientInstallerApiService.cs 丨 225-226,246-271](../Services/Data/Api/ClientInstallerApiService.cs#L225) | 校验失败时在独占文件流仍打开的作用域中调用删除，Windows 下可能失败。异常或取消路径也没有统一清除半文件。 | 将写入放进更小的 using 作用域，关闭流后在 finally 清除未提交文件，保留清理失败日志。 |
| Q42 | 警告 | 网络资源 | [Services/Data/Api/ClientInstallerApiService.cs 丨 211-226](../Services/Data/Api/ClientInstallerApiService.cs#L211)<br>[Services/Data/Api/FirmwareApiService.cs 丨 207-221](../Services/Data/Api/FirmwareApiService.cs#L207)<br>[Services/Data/Api/ApiClient.cs 丨 301-305,409-412](../Services/Data/Api/ApiClient.cs#L301) | 下载反复构造 HttpClient，部分响应未显式释放。ResponseHeadersRead 遇到错误状态提前返回时没有消费响应体，可能影响连接复用。 | 复用有明确生命周期的客户端，逐次释放请求、响应和流。连续下载失败时检查句柄与连接数。 |
| Q43 | 警告 | 资源上限 | [Services/Data/Api/FirmwareApiService.cs 丨 217-255](../Services/Data/Api/FirmwareApiService.cs#L217)<br>[Services/Data/Api/DevicePresetApiService.cs 丨 126-146](../Services/Data/Api/DevicePresetApiService.cs#L126)<br>[Services/Data/Api/ClientInstallerApiService.cs 丨 221-246](../Services/Data/Api/ClientInstallerApiService.cs#L221)<br>[Services/PresetService.cs 丨 399-400](../Services/PresetService.cs#L399) | 固件和预设整体缓冲到内存，安装包流式写盘也未设置硬上限。内容长度未知或异常偏大时可能占满内存或临时盘。 | 按资源类别限制大小与读取时长，同时检查声明长度和实际累计字节。超限即取消并清理。 |
| Q44 | 警告 | 超时处理 | [Services/Data/Api/ApiClient.cs 丨 61,132-150,224-229,329-338,433-442](../Services/Data/Api/ApiClient.cs#L61) | 请求超时与用户取消都映射为“已取消”。退避等待又在 catch 外，期间取消会直接抛异常，调用方收到两种不同契约。 | 以调用令牌判断主动取消，单独映射超时，保证退避和发送阶段采用相同的错误返回或抛出约定。 |
| Q45 | 警告 | 验证码并发 | [Views/LoginPopup.xaml.cs 丨 904-931,960-965,1078-1083,1530-1534](../Views/LoginPopup.xaml.cs#L904) | 发送验证码后才禁用按钮。慢请求时重复点击可发出并行请求，多个局部计时器可能互相覆盖按钮状态，模板节点缺失还会跳过倒计时。 | 请求前按用途锁定按钮，每种用途保存唯一截止时间和计时器。失败、关闭和模板重建时统一处理。 |
| Q46 | 警告 | 数据持久化 | [Services/Data/Cache/LocalGameCacheService.cs 丨 32-46](../Services/Data/Cache/LocalGameCacheService.cs#L32)<br>[Services/Data/GameDataService.cs 丨 105-119,160-164](../Services/Data/GameDataService.cs#L105)<br>[Services/TelemetryUdpSettingsService.cs 丨 68-96](../Services/TelemetryUdpSettingsService.cs#L68) | 游戏与 UDP 配置读取异常时回退为空集合，后续整文件写入会覆盖已有数据。UDP 的读改写过程没有互斥，两个保存可能互相覆盖。 | 使用串行化存储服务，读取损坏先恢复或隔离，写入使用临时文件与原子替换。并发保存两款游戏后检查均存在。 |
| Q47 | 警告 | 预设刷新 | [Services/PresetService.cs 丨 59-70,133-159,193-219](../Services/PresetService.cs#L59) | 服务端不可用时也设置已检查标志，同一服务实例后续检查直接返回。缓存损坏时只返回空列表，没有再尝试附带的官方预设。 | 只在成功刷新后设置有效期限，失败采用退避重试，缓存无效时回退到打包资源。 |
| Q48 | 警告 | 缓存判等 | [Services/PresetService.cs 丨 76-104,168-184](../Services/PresetService.cs#L76) | 摘要匹配时直接改写原列表中对象的发布时间和设备名，再与共享同一对象的新列表比较。仅元数据变化可能永远不落盘，比较还忽略发布时间。 | 用不可变快照或显式变更标志，覆盖摘要不变而设备名或发布时间变化的测试。 |
| Q49 | 警告 | 数组边界 | [Models/Usb/WheelPresetSnapshot.cs 丨 223-226,238-262](../Models/Usb/WheelPresetSnapshot.cs#L223)<br>[Services/PresetService.cs 丨 466-483](../Services/PresetService.cs#L466) | CheckArrayLen 直接访问 Length，记录长度错误后仍按 14 或 12 个元素遍历。空按钮颜色数组引用和长度为 1 的转速灯数组分别复现空引用与索引异常。导入外层会捕获，但失去具体字段提示。 | 先检查非空和精确长度，结构非法时跳过该组逐项校验。返回字段错误列表，测试 null、0、少一项和多一项。 |
| Q50 | 警告 | 数值边界 | [Models/Usb/WheelPresetSnapshot.cs 丨 261-265,277](../Models/Usb/WheelPresetSnapshot.cs#L261)<br>[Services/PresetApplyService.cs 丨 223,278](../Services/PresetApplyService.cs#L223) | 转速上限、转速值和离合点先转 int 再校验，小数被截断。实测 100.7 与 -0.2 未报错，转换与下发时四舍五入规则也不一致。 | 按原始浮点值校验有限性和闭区间，约定统一取整策略。在 0 与 100 两侧增加小数边界测试。 |
| Q51 | 警告 | 曲线约束 | [Models/Usb/BasePresetSnapshot.cs 丨 214-227](../Models/Usb/BasePresetSnapshot.cs#L214)<br>[Views/DeviceParameters/FfbCurvePopup.xaml.cs 丨 419-426,625-658](../Views/DeviceParameters/FfbCurvePopup.xaml.cs#L419)<br>[Services/PresetApplyService.cs 丨 301-309](../Services/PresetApplyService.cs#L301) | 模型只检查长度及单点范围，未执行编辑器的 X 间距与 Y 单调约束。测试中整组倒序坐标仍通过，自动应用仅按单点截断。 | 将端点、顺序、最小间距和单调性放进公共曲线验证方法。拒绝无序与重合点，保证编辑和下发规则一致。 |
| Q52 | 警告 | 随包数据 | [Assets/Presets/official_presets.json 丨 967-980](../Assets/Presets/official_presets.json#L967)<br>[Models/Usb/WheelPresetSnapshot.cs 丨 233-235](../Models/Usb/WheelPresetSnapshot.cs#L233)<br>[Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 978,2043](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L978) | 官方预设第 17 条 FH5 Street Style 的 standbyLightEffect 为 2，而当前模型只接受 0 或 1。20 条中仅此条未通过模型校验。 | 确认产品预期后迁移到合法枚举，构建时对全部随包记录运行 Validate 并断言零失败。 |
| Q53 | 警告 | 颜色映射 | [Models/Usb/WheelPresetSnapshot.cs 丨 270](../Models/Usb/WheelPresetSnapshot.cs#L270)<br>[Views/DeviceParameters/RpmSettingsPopup.xaml.cs 丨 224-227,685,742](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L224)<br>[Services/Usb/DeviceProtocolService.cs 丨 776-786](../Services/Usb/DeviceProtocolService.cs#L776)<br>[Services/PresetApplyService.cs 丨 232-235](../Services/PresetApplyService.cs#L232) | 模型和协议支持色号 8 表示灭灯，但设置弹窗只保留 0 到 7。打开再保存可能把灭灯变为白色，与自动应用结果不同。 | 根据产品定义统一颜色枚举。若允许灭灯，增加对应选项并测试 0 到 8 的往返一致性。 |
| Q54 | 警告 | 预设分包 | [Services/Usb/DeviceProtocolService.cs 丨 80-108,1190-1210](../Services/Usb/DeviceProtocolService.cs#L80)<br>[Models/Usb/PresetNameResponse.cs 丨 29-43](../Models/Usb/PresetNameResponse.cs#L29) | 按收到包数判断完整，未核对索引集合、总长一致性和请求设备类型。57 字节名称重复收到首包时可提前完成，解码末位实测为 NUL。 | 按包序去重，检查总长、类型、序号和上限，收齐连续索引才解码。验证乱序、重复、缺包与空名。 |
| Q55 | 警告 | 并发收发 | [Services/Usb/DeviceSerialChannel.cs 丨 154-168](../Services/Usb/DeviceSerialChannel.cs#L154)<br>[Services/Usb/DeviceProtocolService.cs 丨 339-367,1310-1317](../Services/Usb/DeviceProtocolService.cs#L339)<br>[Services/TelemetryService.cs 丨 855-866,885-894](../Services/TelemetryService.cs#L855) | 查询有单设备门锁，遥测有另一把锁，预设写直接到串口。多类写入之间无统一顺序保证，断开时也可能同时触发写入。 | 每个通道使用有界单写队列，按协议串行化事务，升级期间暂停普通数据。记录排队延迟与过期丢弃量。 |
| Q56 | 警告 | 取消竞态 | [Services/Usb/DeviceSerialChannel.cs 丨 175-196](../Services/Usb/DeviceSerialChannel.cs#L175)<br>[Services/Usb/UsbDeviceDiscovery.cs 丨 161-188,204-206](../Services/Usb/UsbDeviceDiscovery.cs#L161) | 任务从可变字段读取取消源，而停止逻辑会置空或释放同一字段。快速启停可能出现空引用、已释放异常或旧循环读取新令牌。 | 启动时捕获局部 token，保存循环任务，先取消并等待退出再释放。连续启停后检查循环数量。 |
| Q57 | 警告 | 设备竞争 | [Services/Usb/UsbSerialManager.cs 丨 163-174,180-195,277-307](../Services/Usb/UsbSerialManager.cs#L163) | ContainsKey 后重复索引可能与移除并发。重连等待结束只检查全局状态，已拔出或重新枚举的旧请求还可能替换新通道。 | 改为 TryGetValue 和每台设备的连接代次，拔出时取消旧重连，写回字典前复核身份。 |
| Q58 | 警告 | 设备唯一性 | [Services/Usb/HidService.cs 丨 182-206](../Services/Usb/HidService.cs#L182)<br>[Services/PresetApplyService.cs 丨 149-160](../Services/PresetApplyService.cs#L149) | HID 通道只以 VID/PID 建键，同型号第二台设备会跳过。自动预设又按类型取首台，选择不稳定。 | 使用稳定设备标识，区分同型号设备和同设备多个接口。允许用户指定目标，无法区分时提示选择。 |
| Q59 | 警告 | 遥测一致性 | [Services/TelemetryService.cs 丨 671-682,783-789](../Services/TelemetryService.cs#L671) | 读线程在锁内只取数组引用，在锁外取值，写线程在原数组中覆盖。跨帧可能混用样本，短数组还会沿用上一帧尾部。 | 在同一锁内取当前标量和有效长度，或发布不可变快照。使用不同标记的相邻帧检查一致性。 |
| Q60 | 警告 | 遥测容量 | [Services/Usb/UsbSerialManager.cs 丨 25,213](../Services/Usb/UsbSerialManager.cs#L25)<br>[Services/Usb/DeviceSerialChannel.cs 丨 73-87](../Services/Usb/DeviceSerialChannel.cs#L73)<br>[Services/TelemetryService.cs 丨 52-55,249-252,797-802](../Services/TelemetryService.cs#L52)<br>[Services/TelemetryPacketBuilder.cs 丨 10,314-341](../Services/TelemetryPacketBuilder.cs#L10) | 按设计频率估算，iRacing 每目标每秒约 (60×3+360)×64 = 34,560 字节。若实际按 115200 8N1 限速，理论载荷仅 11,520 字节。USB 虚拟串口可能忽略波特率，尚无实测。 | 在目标设备测有效吞吐、写超时和队列深度。按协商能力调度，优先发送时效敏感数据并丢弃过期帧。 |
| Q61 | 警告 | 高频分配 | [Services/Usb/UsbSerialManager.cs 丨 43-50](../Services/Usb/UsbSerialManager.cs#L43)<br>[Services/TelemetryService.cs 丨 883-894,919-948](../Services/TelemetryService.cs#L883)<br>[Services/TelemetryPacketBuilder.cs 丨 314-322](../Services/TelemetryPacketBuilder.cs#L314) | 每个扭矩样本都新建帧，连接列表和目标筛选又分别物化列表。高频调度下会持续产生短命对象。 | 按热插拔事件缓存只读目标快照，明确缓冲区所有权后复用帧。用分配分析核对每秒字节和暂停时间。 |
| Q62 | 警告 | UI 线程阻塞 | [Services/Data/GameDataService.cs 丨 47-68,209-227](../Services/Data/GameDataService.cs#L47)<br>[Views/HomeUserControl.xaml.cs 丨 988-989](../Views/HomeUserControl.xaml.cs#L988)<br>[Views/GameUserControl.xaml.cs 丨 335-336,708](../Views/GameUserControl.xaml.cs#L335) | GetGamesAsync 实际同步读缓存后返回已完成任务。界面随后直接查 Steam 安装状态，慢磁盘或大库会延长加载与切页时间。 | 后台加载并检测安装状态，返回不可变结果后在 UI 线程批量更新，支持取消与丢弃旧结果。 |
| Q63 | 警告 | 进程等待 | [Views/SettingsUserControl.xaml.cs 丨 870,894-915,929-948,1449-1454](../Views/SettingsUserControl.xaml.cs#L870) | 设置页加载与切换自启动时同步等待 schtasks 最多 8 秒。查询路径未判断等待结果就读取 ExitCode，修改路径忽略退出码并吞掉错误。 | 异步读取输出并带超时等待，超时不读 ExitCode。失败回滚复选框，并展示可定位的状态。 |
| Q64 | 警告 | 界面空转 | [Views/GameUserControl.xaml.cs 丨 68,1489-1506](../Views/GameUserControl.xaml.cs#L68) | 每帧向 Dispatcher 投递仅递增且未读取的计数器，同时启动 500 ms 空 Tick 定时器。即使不显示统计也持续产生工作。 | 删除无消费方的回调和定时器，确需显示时低频采样，页面隐藏时停止并解绑。 |
| Q65 | 警告 | 视图生命周期 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 125-137,2306-2316](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L125)<br>[Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 129-143,2890-2926](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L129)<br>[Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 934-958](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L934) | 面盘和踏板定义了解绑方法却未调用。基座持续订阅 HID，隐藏后仍可能排队渲染。视图若长驻缓存会增加后台工作，重建时还可能被服务保留。 | 将订阅与 Loaded、Unloaded 或明确的激活生命周期配对，尤其注意重新显示时恢复订阅。切页测试事件处理次数。 |
| Q66 | 警告 | 异常策略 | [App.xaml.cs 丨 68-79](../App.xaml.cs#L68)<br>[installer/HITAPEX.Setup/App.xaml.cs 丨 139-144](../installer/HITAPEX.Setup/App.xaml.cs#L139) | 全局 UI 异常处理统一设为已处理，状态异常后仍继续运行。涉及升级或写盘时，界面可能保留半完成状态。 | 局部处理可恢复错误并清理状态。无法恢复时停止危险操作，写入脱敏诊断并安全退出。 |
| Q67 | 警告 | 控件缓存 | [Controls/SkipInkTextBlock.cs 丨 22-24,74-76,197-204,256-272](../Controls/SkipInkTextBlock.cs#L22) | 自定义 FormattedText 缓存只判断宽度，内容、字体、裁剪方式或 DPI 变化不会主动清空。相同宽度重新布局可能沿用旧文字与几何图形。 | 在影响排版的依赖属性和 DPI 变化时清缓存，或采用完整缓存键。固定宽度切换语言、缩放和字体检查显示。 |
| Q68 | 警告 | 外部配置解析 | [Services/TelemetryConfigService.cs 丨 542-589,670](../Services/TelemetryConfigService.cs#L542) | EA WRC 配置按整行精确匹配 packets 和特定空格，并以字符计数识别数组，无法识别等价压缩 JSON，字符串中的括号也可能干扰定位。 | 用 JsonNode 做结构化读改写，按结构字段判断已有项，临时文件再解析通过后替换，测试压缩与不同缩进。 |
| Q69 | 警告 | 本机兼容性 | [HITAPEX.csproj 丨 4-9,54-60](../HITAPEX.csproj#L4)<br>[Services/TelemetryAPI.cs 丨 15-29](../Services/TelemetryAPI.cs#L15)<br>[installer/build-setup.ps1 丨 28](../installer/build-setup.ps1#L28) | 主工程没有显式固定处理器架构，随包四个本机 DLL 的 PE 机器类型均为 AMD64。正式脚本指定 win-x64，但其他宿主架构可能加载失败。 | 明确支持 x64，在启动时校验进程架构和 SDK 版本。需要其他平台时按 RID 分发并增加加载测试。 |
| Q70 | 警告 | 二进制来源 | [HITAPEX.csproj 丨 54-60](../HITAPEX.csproj#L54)<br>[Services/TelemetryAPI.cs 丨 15-29](../Services/TelemetryAPI.cs#L15)<br>[Services/TelemetryConfigService.cs 丨 136-147,280-291,449-463](../Services/TelemetryConfigService.cs#L136) | 四个本机 DLL 的 Authenticode 状态均为 NotSigned，两个插件无文件版本。NuGet 审计不能确认这些随包二进制的来源、漏洞或 ABI。 | 记录供应商、版本、许可证及批准的文件摘要，发布前核对制品清单和签名，单独跟踪供应商安全公告。 |
| Q71 | 警告 | 发布一致性 | [installer/build-setup.ps1 丨 20-30,38-46,67-73](../installer/build-setup.ps1#L20)<br>[installer/HITAPEX.Setup/HITAPEX.Setup.csproj 丨 31-32](../installer/HITAPEX.Setup/HITAPEX.Setup.csproj#L31) | 反复发布共用 payload_stage，打包复制全部内容。跳过构建或压包时没有校验包与当前版本一致，缺包也可成功编译安装器。 | 每次发布使用全新暂存目录，发布目标强制验证包存在、文件版本、必需入口和清单。调试构建可保留无包模式。 |
| Q72 | 警告 | 安装进度 | [installer/HITAPEX.Setup/Services/SilentUpdateProgress.cs 丨 14-26](../installer/HITAPEX.Setup/Services/SilentUpdateProgress.cs#L14)<br>[installer/HITAPEX.Setup/Views/SilentProgressWindow.xaml.cs 丨 24-35](../installer/HITAPEX.Setup/Views/SilentProgressWindow.xaml.cs#L24)<br>[installer/HITAPEX.Setup/MainWindow.xaml.cs 丨 41-46,107-111](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L41) | 进度读写共用固定临时文件，多个实例可能互相重置。覆盖写与轮询读取碰撞时异常被忽略，可能显示旧值。 | 使用每次更新独立标识的 IPC 或原子进度文件，结束后清理，防止同一目标并发更新。 |
| Q73 | 警告 | 响应边界 | [Services/Data/Api/ClientInstallerApiService.cs 丨 129-151](../Services/Data/Api/ClientInstallerApiService.cs#L129) | 推荐总数优先取分页元数据。元数据为 1 但实际列表为空、为 null 或首项为空时，访问第一项或安装包属性可能抛异常。 | 同时校验实际列表数量、首项与元数据一致，矛盾时返回配置异常并阻止更新。 |
| Q74 | 警告 | 分页完整性 | [Services/Data/Api/DevicePresetApiService.cs 丨 23-24,167-192](../Services/Data/Api/DevicePresetApiService.cs#L23)<br>[Services/PresetService.cs 丨 133-144](../Services/PresetService.cs#L133) | 预设查询最多 50 页，超过上限仍正常返回已收集项。调用方可能按全量成功处理，未拉到的缓存记录被清掉。 | 达到上限仍有后续页时返回部分成功并保留旧记录，测试页数 49、50、51 及中途空页。 |
| Q75 | 警告 | 调试异常 | [Views/LoginPopup.xaml.cs 丨 717-723](../Views/LoginPopup.xaml.cs#L717) | 登录调试输出只检查令牌非空就取最后 10 位。响应长度 1 至 9 时 Substring 起点为负，Debug 登录流程可能因日志本身失败。 | 删除令牌片段及用户信息日志，只记录响应状态。用短字符串测试登录结果分支。 |
| Q76 | 警告 | 发布目录 | [Properties/PublishProfiles/FolderProfile.pubxml 丨 6-14](../Properties/PublishProfiles/FolderProfile.pubxml#L6)<br>[Properties/PublishProfiles/FolderProfile1.pubxml 丨 6-14](../Properties/PublishProfiles/FolderProfile1.pubxml#L6)<br>[installer/setup.iss 丨 13,49](../installer/setup.iss#L13) | 两个发布配置共用目录，但单文件、ReadyToRun 设置相反，旧版脚本又递归打包该目录。交替发布可能夹带上一形态的文件。 | 按配置隔离输出目录，构建后核对文件清单。迁移框架时同步更新发布配置和 Inno 输入路径。 |
| Q77 | 警告 | 辅助脚本 | [docs/WRC系列/InstallWrc10.bat 丨 32-35](../docs/WRC%E7%B3%BB%E5%88%97/InstallWrc10.bat#L32)<br>[docs/WRC系列/InstallWrc23.bat 丨 8-9,45-48](../docs/WRC%E7%B3%BB%E5%88%97/InstallWrc23.bat#L8) | 文档附带脚本连续复制后只检查最后一次结果，备份失败仍会继续修改原件。第二份脚本还未检查切换工作目录是否成功。 | 停用未受维护的替换脚本，优先采用供应商支持的配置方案。保留的维护操作应在备份或目录校验失败时立即终止，确保原文件不变。 |

## 提示问题

| 编号 | 严重程度 | 问题类型 | 所在文件路径及行号 | 问题描述 | 修复建议 |
|---|---|---|---|---|---|
| Q78 | 提示 | 国际化 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 2155-2163](../Views/DeviceParameters/PresetListPopup.xaml.cs#L2155)<br>[Services/LocalizationService.cs 丨 69-79](../Services/LocalizationService.cs#L69) | 排挡分支引用 Status.DeviceTypeShifter，两种语言均缺少此键，触发时会显示键名。该分支是否可达取决于排挡支持。 | 在中英文资源中补齐同名键，或复用现有语义相符的键。构建时对字面量引用做差集检查。 |
| Q79 | 提示 | 行为解绑 | [Helpers/MarqueeBehavior.cs 丨 57-70,90-97](../Helpers/MarqueeBehavior.cs#L57) | 禁用附加属性直接返回，宿主上的匿名鼠标事件仍然存在，标记还会阻止控件换父级后重新挂接。 | 保存宿主和处理器，在禁用或卸载时停止动画、解绑并清标记。重新启用后验证仅触发一次。 |
| Q80 | 提示 | 配置约定 | [Services/PresetEncryptor.cs 丨 17-22,35](../Services/PresetEncryptor.cs#L17)<br>[installer/build-setup.ps1 丨 29](../installer/build-setup.ps1#L29)<br>[HITAPEX.csproj 丨 66-68](../HITAPEX.csproj#L66) | 两个编译分支均关闭预设保护，发布脚本仍传入 NoPresetEncrypt，容易使维护人员误判发布行为。 | 明确预设是否要求保密。明文设计应删除无效开关并更新说明，若需保护应使用受支持的系统存储并验证发布产物。 |
| Q81 | 提示 | 发布冗余 | [HITAPEX.csproj 丨 66-68](../HITAPEX.csproj#L66)<br>[Services/PresetService.cs 丨 44-48](../Services/PresetService.cs#L44) | 通配符将 16 个预设 JSON 全部打包，服务的内置入口仅指向 official_presets.json。现有压缩包内还含 15 个单独文件，多份名称像调试样例，是否对用户提供需确认。 | 建立发布白名单并将测试样例移出生产资源，若为用户提供示例则明确入口与版本规则。 |
| Q82 | 提示 | 版本约定 | [HITAPEX.csproj 丨 11-13](../HITAPEX.csproj#L11)<br>[installer/setup.iss 丨 10-13](../installer/setup.iss#L10)<br>[installer/Installer.Core/RegistryHelper.cs 丨 25-34](../installer/Installer.Core/RegistryHelper.cs#L25) | 主程序声明 0.1.0，旧安装脚本固定 1.0.0，注册信息默认也是 1.0.0，估计大小写死为 128。多打包入口可能给出不一致的产品信息。 | 从统一版本属性和实际文件清单生成安装与卸载信息，若旧脚本已停用则标记或归档。 |
| Q83 | 提示 | 可维护性 | [Views/SettingsUserControl.xaml.cs 丨 235-757](../Views/SettingsUserControl.xaml.cs#L235)<br>[Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 1896-2062](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L1896)<br>[Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 535-591](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L535)<br>[Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 2200-2218](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L2200)<br>[Services/PresetApplyService.cs 丨 165-309](../Services/PresetApplyService.cs#L165) | 设置页一个方法同时构建对话框、下载、刷写并恢复 UI。三类参数页和自动应用各自拼装相同设备命令，安全模式及颜色处理已经出现分歧。 | 将升级编排和文件校验移入服务，提取设备专用的参数验证与帧构造器。以同一快照比对手动、自动路径生成的字节序列。 |
| Q84 | 提示 | 回归测试 | [HITAPEX.sln 丨 6-15](../HITAPEX.sln#L6) | 解决方案仅包含四个生产项目，当前源码范围未发现自动化测试项目。协议、升级和安装回滚主要依靠手动验证。 | 增加独立测试工程，优先覆盖报告中已复现的模型边界、模拟设备时序、路径保护和安装事务。 |
| Q85 | 提示 | 命令定时器 | [Services/Usb/DeviceProtocolService.cs 丨 351-375,382-396](../Services/Usb/DeviceProtocolService.cs#L351) | 每个成功请求都会遗留一个直到超时才结束的 Task.Delay。固件分块连续传输时可能积累大量仍待触发的计时器，串口写入耗时也没有重新扣除。 | 发送后重算剩余时间，采用 WaitAsync 或在完成时取消超时任务。比较升级时挂起计时器数量。 |
| Q86 | 提示 | 日志成本 | [Services/Usb/DeviceLogger.cs 丨 7-24](../Services/Usb/DeviceLogger.cs#L7)<br>[Services/Usb/DeviceSerialChannel.cs 丨 145-167](../Services/Usb/DeviceSerialChannel.cs#L145) | 注释承诺 Release 零开销，但调用方仍构造日志参数，方法也未标记条件编译。Release 中关键故障又缺少持久诊断。 | 将纯调试日志在调用点条件编译，为生产错误保留低频、限量、脱敏的事件记录。 |

## 初查编译与静态分析

隔离副本按工作区内容还原，使用本地 NuGet 缓存。Debug / Release 各 0 错误、38 条原始警告。WPF 临时工程与最终工程重复报告，按路径、行、列、规则和消息去重后各 19 条且集合一致。主程序 18 条、Setup 1 条，其他两项 0 条。包含 CS8618 × 9、CS8602 × 8、CS8625 × 1、CS4014 × 1。

Release 额外启用 latest-recommended 和代码风格，453 条原始警告归并为 19 条基线及 216 条 CA 建议。再在副本中显式启用 5 类 IDE 规则和 XML 文档生成，231 条原始警告归并为 19 条基线、78 条 IDE、22 条文档诊断。同位置不同 XML 解析消息分别保留。

未使用代码包含 56 个冗余导入、7 个未使用私有成员、7 个只写成员、7 个未使用参数和 1 个被覆盖的赋值。34 个 async void 方法、21 个语法上为空的 catch 块用于筛查，事件签名或明确容错的情形不能单凭数量判错。

所有纳入的 XAML、工程、发布配置、清单、设置、XML 和 JSON 通过相应结构解析，PowerShell 脚本通过语法解析。中英文各 718 个本地化键，键集与数字占位符一致，存在一处两端均缺的文字键。未运行 Inno Setup 编译器。

## 依赖与制品

在解决方案执行 NuGet 官方源在线审计，包含直接、传递和自动引用包。四个工程均返回结果。唯一命中为卸载器自动引用 Microsoft.DotNet.ILCompiler 9.0.20，详见 Q06 和公告 A。常规还原关闭审计以隔离编译诊断，随后独立联网核对。

主程序直接包为 FluentWPF 0.10.2、SharpVectors.Wpf 1.8.4.2、System.Drawing.Common 9.0.0、System.IO.Ports 10.0.8 和 System.Management 10.0.8。Setup 复用前两项。已解析传递包包括 Microsoft.Win32.SystemEvents 9.0.0、System.CodeDom 10.0.8 及串口平台包。NativeAOT 还自动引入 Microsoft.NET.ILLink.Tasks 9.0.20。此次没有其他 NuGet 命中。混合主版本未产生还原或编译不兼容报错。

另查现有 installer/HITAPEX.Setup/Payload/payload.zip 的 HITAPEX.deps.json 及 installer/payload_stage/HITAPEX.deps.json，两者的 .NET Core 与 Windows Desktop 运行时均为 9.0.20。此结论针对本地现有制品，未推断已对外发布。版本命中不能证明解码路径可达。

按 PE 头、文件版本与 Authenticode 检查四个产品本机 DLL。TelemetrySDK.dll 为 1.0.0，rFactor2SharedMemoryMapPlugin64.dll 为 3.7.15.1，cwxyAETS2Telemetry.dll 与 WrcInjectionPayload.dll 无文件版本。四者均为 AMD64 且未签名，未反编译或执行。无源码和可靠供应商版本映射的库不能用 NuGet 结果排除风险。

## 隔离验证与限制

测试程序仅引用快照模型、分包解码及路径验证，未启动 WPF 主程序。对 20 条随包记录逐条按设备模型调用 Validate，19 条通过，第 17 条灯效值 2 被拒绝。ButtonColors 为 null 时复现 NullReferenceException，RpmColors 长度为 1 时复现 IndexOutOfRangeException。

RpmCapValue 取 100.7、ClutchPointValue 取 -0.2 时校验未报错。基座采用倒序的五个曲线点，安全模式与 100% 力矩并存时校验也未报错。57 字节名称重复传入首包两次，解码末位为 NUL。对包含其他文件的隔离测试目录调用 Validate 返回有效。

未运行 UI 自动化、真实 USB/HID 插拔、固件刷写、实车或游戏遥测、生产登录、安装卸载和 NativeAOT 发布。吞吐量为 8N1 条件估算，设备侧限幅、命令超时保护、固件验签与多机重连仍需台架验证。未向业务服务发送请求，未核验仓库中令牌的有效性。

排除 bin、obj、IDE 缓存、发布副本、一般文档与非代码设计资产。额外只读核验现有打包清单和 docs 中两份批处理脚本。未把旧报告的结论直接继承。当前代码已见串口 64 字节重组、设备命令门锁、命令响应匹配、启动等待上限和卸载登记校验。主表列出的是当前仍存在的路径。

## 初查建议验收顺序

第一批处理 Q01–Q05 与 Q08–Q12。用模拟设备记录失联后输出，核验所有模式入口，再以隔离目录检查保留用户文件、拒绝未验证安装包和外置载荷。同步轮换凭据并升级构建链。

第二批处理 Q06–Q07、Q13–Q34。重新生成自包含与 NativeAOT 制品并复扫。覆盖混合升级结果、同型号重连、回滚失败、离线恢复和保存失败，确保每个失败都能被用户看见并恢复。

第三批处理其余警告及诊断。为分析规则建立仓库配置，优先解决真实可空风险和无用订阅，再清理格式建议。调优前后比较 UI 响应、每秒分配量与串口延迟。

## 分析命令与配置

在独立副本中使用相同 SDK 和已填充的本地包缓存。在线审计结果可能随时间更新。

```powershell
dotnet restore HITAPEX.sln -m:1 -p:NuGetAudit=false --source "$env:USERPROFILE\.nuget\packages"
dotnet build HITAPEX.sln --no-restore --no-incremental -m:1 -c Debug -p:UseSharedCompilation=false
dotnet build HITAPEX.sln --no-restore --no-incremental -m:1 -c Release -p:UseSharedCompilation=false
dotnet list HITAPEX.sln package --vulnerable --include-transitive --source https://api.nuget.org/v3/index.json --format json
dotnet build HITAPEX.sln --no-restore --no-incremental -m:1 -c Release -p:AnalysisLevel=latest-recommended -p:EnforceCodeStyleInBuild=true -p:UseSharedCompilation=false
# 仅在独立副本加入下方临时 .editorconfig 后执行
dotnet build HITAPEX.sln --no-restore --no-incremental -m:1 -c Release -p:EnforceCodeStyleInBuild=true -p:GenerateDocumentationFile=true -p:NoWarn=1591 -p:UseSharedCompilation=false
```

```ini
root = true
[*.cs]
dotnet_diagnostic.IDE0005.severity = warning
dotnet_diagnostic.IDE0051.severity = warning
dotnet_diagnostic.IDE0052.severity = warning
dotnet_diagnostic.IDE0059.severity = warning
dotnet_diagnostic.IDE0060.severity = warning
```

## 工具诊断附录

以下为可定位的诊断清单。B 为构建原始警告去重，U、X 和 A 为按需启用的附加规则，后者按维护提示列示。行列由编译器提供。

## 构建警告

| 编号 | 严重程度 | 问题类型 | 所在文件路径及行号 | 问题描述 | 修复建议 |
|---|---|---|---|---|---|
| B001 | 警告 | CS8625 · 可空契约 | [Controls/ModalDialog.xaml.cs 丨 303:25](../Controls/ModalDialog.xaml.cs#L303) | Hide 把 null 赋给声明为非空的 DialogContent。 | 让包装属性和依赖属性允许空值，或调用 ClearValue 并核对默认值。 |
| B002 | 警告 | CS8602 · 可空访问 | [Services/TelemetryService.cs 丨 864:26](../Services/TelemetryService.cs#L864) | 先通过 GetTargetDevices 检查，再次读取可空的 App.UsbManager，编译器无法关联两次访问。 | 将已检查的 manager 和设备快照一起返回，使用同一个实例发送。 |
| B003 | 警告 | CS8602 · 可空访问 | [Services/TelemetryService.cs 丨 892:22](../Services/TelemetryService.cs#L892) | 先通过 GetTargetDevices 检查，再次读取可空的 App.UsbManager，编译器无法关联两次访问。 | 将已检查的 manager 和设备快照一起返回，使用同一个实例发送。 |
| B004 | 警告 | CS8602 · 可空访问 | [Services/TelemetryService.cs 丨 910:22](../Services/TelemetryService.cs#L910) | 先通过 GetTargetDevices 检查，再次读取可空的 App.UsbManager，编译器无法关联两次访问。 | 将已检查的 manager 和设备快照一起返回，使用同一个实例发送。 |
| B005 | 警告 | CS8602 · 可空访问 | [Views/DeviceParameters/RpmSettingsPopup.xaml.cs 丨 220:17](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L220) | 数组元素已有判空，但下一次索引仍为可空类型。未证实实际为空。 | 将元素用 is RadioButton radio 模式绑定，随后使用 radio。 |
| B006 | 警告 | CS8602 · 可空访问 | [Views/DeviceParameters/RpmSettingsPopup.xaml.cs 丨 227:13](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L227) | 数组元素已有判空，但下一次索引仍为可空类型。未证实实际为空。 | 将元素用 is RadioButton radio 模式绑定，随后使用 radio。 |
| B007 | 警告 | CS8602 · 可空访问 | [Views/DeviceParameters/RpmSettingsPopup.xaml.cs 丨 544:17](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L544) | 数组元素已有判空，但下一次索引仍为可空类型。未证实实际为空。 | 将元素用 is RadioButton radio 模式绑定，随后使用 radio。 |
| B008 | 警告 | CS8602 · 可空访问 | [Views/DeviceParameters/RpmSettingsPopup.xaml.cs 丨 696:21](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L696) | 数组元素已有判空，但下一次索引仍为可空类型。未证实实际为空。 | 将元素用 is RadioButton radio 模式绑定，随后使用 radio。 |
| B009 | 警告 | CS4014 · 异步观察 | [Views/HomeUserControl.xaml.cs 丨 971:9](../Views/HomeUserControl.xaml.cs#L971) | 初始化方法投递 Dispatcher 操作后不观察完成或异常。 | 有顺序依赖时等待 InvokeAsync，否则显式处理调度异常并注明无需等待。 |
| B010 | 警告 | CS8618 · 可空契约 | [Views/SettingsUserControl.xaml.cs 丨 38:19](../Views/SettingsUserControl.xaml.cs#L38) | 构造完成时编译器不能证明非空属性已被初始化。 DeviceType | 为必填项使用 required 或构造注入，可选项标注可空并在绑定处提供回退。 |
| B011 | 警告 | CS8618 · 可空契约 | [Views/SettingsUserControl.xaml.cs 丨 39:19](../Views/SettingsUserControl.xaml.cs#L39) | 构造完成时编译器不能证明非空属性已被初始化。 Model | 为必填项使用 required 或构造注入，可选项标注可空并在绑定处提供回退。 |
| B012 | 警告 | CS8618 · 可空契约 | [Views/SettingsUserControl.xaml.cs 丨 40:19](../Views/SettingsUserControl.xaml.cs#L40) | 构造完成时编译器不能证明非空属性已被初始化。 SerialNumber | 为必填项使用 required 或构造注入，可选项标注可空并在绑定处提供回退。 |
| B013 | 警告 | CS8618 · 可空契约 | [Views/SettingsUserControl.xaml.cs 丨 41:19](../Views/SettingsUserControl.xaml.cs#L41) | 构造完成时编译器不能证明非空属性已被初始化。 CurrentVersion | 为必填项使用 required 或构造注入，可选项标注可空并在绑定处提供回退。 |
| B014 | 警告 | CS8618 · 可空契约 | [Views/SettingsUserControl.xaml.cs 丨 42:19](../Views/SettingsUserControl.xaml.cs#L42) | 构造完成时编译器不能证明非空属性已被初始化。 Status | 为必填项使用 required 或构造注入，可选项标注可空并在绑定处提供回退。 |
| B015 | 警告 | CS8618 · 可空契约 | [Views/SettingsUserControl.xaml.cs 丨 43:18](../Views/SettingsUserControl.xaml.cs#L43) | 构造完成时编译器不能证明非空属性已被初始化。 ButtonBackground | 为必填项使用 required 或构造注入，可选项标注可空并在绑定处提供回退。 |
| B016 | 警告 | CS8618 · 可空契约 | [Views/SettingsUserControl.xaml.cs 丨 44:21](../Views/SettingsUserControl.xaml.cs#L44) | 构造完成时编译器不能证明非空属性已被初始化。 UpdateCommand | 为必填项使用 required 或构造注入，可选项标注可空并在绑定处提供回退。 |
| B017 | 警告 | CS8618 · 可空契约 | [Views/SettingsUserControl.xaml.cs 丨 45:19](../Views/SettingsUserControl.xaml.cs#L45) | 构造完成时编译器不能证明非空属性已被初始化。 UpdateDescription | 为必填项使用 required 或构造注入，可选项标注可空并在绑定处提供回退。 |
| B018 | 警告 | CS8618 · 可空契约 | [Views/SettingsUserControl.xaml.cs 丨 95:12](../Views/SettingsUserControl.xaml.cs#L95) | DeviceList 由 InitializeDeviceList 间接赋值，构造器分析无法确认。 | 在属性声明处创建集合，初始化方法仅设置 ItemsSource。 |
| B019 | 警告 | CS8602 · 可空访问 | [installer/HITAPEX.Setup/App.xaml.cs 丨 31:33](../installer/HITAPEX.Setup/App.xaml.cs#L31) | 全局异常处理器在安全记录后再次直接调用 ExceptionObject.ToString()。 | 先生成非空的错误说明，日志和弹窗复用该结果。 |

## 未使用代码

| 编号 | 严重程度 | 问题类型 | 所在文件路径及行号 | 问题描述 | 修复建议 |
|---|---|---|---|---|---|
| U001 | 提示 | IDE0005 · 冗余导入 | [App.xaml.cs 丨 1:1](../App.xaml.cs#L1) | 未用导入 using System.Configuration; | 删除该导入并在两种配置下重新编译。 |
| U002 | 提示 | IDE0005 · 冗余导入 | [Controls/SkipInkTextBlock.cs 丨 3:1](../Controls/SkipInkTextBlock.cs#L3) | 未用导入 using System.Windows.Documents; | 删除该导入并在两种配置下重新编译。 |
| U003 | 提示 | IDE0005 · 冗余导入 | [Helpers/FontExtension.cs 丨 1:1](../Helpers/FontExtension.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U004 | 提示 | IDE0005 · 冗余导入 | [Helpers/LocExtension.cs 丨 1:1](../Helpers/LocExtension.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U005 | 提示 | IDE0005 · 冗余导入 | [Helpers/LocFontSizeExtension.cs 丨 1:1](../Helpers/LocFontSizeExtension.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U006 | 提示 | IDE0005 · 冗余导入 | [Helpers/LocThicknessExtension.cs 丨 1:1](../Helpers/LocThicknessExtension.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U007 | 提示 | IDE0005 · 冗余导入 | [Helpers/NavSpacingExtension.cs 丨 1:1](../Helpers/NavSpacingExtension.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U008 | 提示 | IDE0005 · 冗余导入 | [Helpers/TrayIcon.cs 丨 1:1](../Helpers/TrayIcon.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U009 | 提示 | IDE0005 · 冗余导入 | [Helpers/TrayIcon.cs 丨 7:1](../Helpers/TrayIcon.cs#L7) | 未用导入 using SharpVectors.Dom.Css; | 删除该导入并在两种配置下重新编译。 |
| U010 | 提示 | IDE0005 · 冗余导入 | [Helpers/UiPreloader.cs 丨 3:1](../Helpers/UiPreloader.cs#L3) | 未用导入 using System.Windows.Controls; | 删除该导入并在两种配置下重新编译。 |
| U011 | 提示 | IDE0005 · 冗余导入 | [MainWindow.xaml.cs 丨 8:1](../MainWindow.xaml.cs#L8) | 未用导入 using System.Windows.Controls.Primitives; | 删除该导入并在两种配置下重新编译。 |
| U012 | 提示 | IDE0005 · 冗余导入 | [Models/Usb/BasePresetSnapshot.cs 丨 1:1](../Models/Usb/BasePresetSnapshot.cs#L1) | 未用导入 using System.Collections.Generic; | 删除该导入并在两种配置下重新编译。 |
| U013 | 提示 | IDE0005 · 冗余导入 | [Models/Usb/DeviceRegistry.cs 丨 1:1](../Models/Usb/DeviceRegistry.cs#L1) | 未用导入 using System.Collections.Generic; | 删除该导入并在两种配置下重新编译。 |
| U014 | 提示 | IDE0005 · 冗余导入 | [Models/Usb/PedalPresetSnapshot.cs 丨 1:1](../Models/Usb/PedalPresetSnapshot.cs#L1) | 未用导入 using System.Collections.Generic; | 删除该导入并在两种配置下重新编译。 |
| U015 | 提示 | IDE0005 · 冗余导入 | [Models/Usb/WheelPresetSnapshot.cs 丨 1:1](../Models/Usb/WheelPresetSnapshot.cs#L1) | 未用导入 using System.Collections.Generic; | 删除该导入并在两种配置下重新编译。 |
| U016 | 提示 | IDE0005 · 冗余导入 | [Models/Usb/WheelPresetSnapshot.cs 丨 3:1](../Models/Usb/WheelPresetSnapshot.cs#L3) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U017 | 提示 | IDE0005 · 冗余导入 | [Services/Data/Api/ApiClient.cs 丨 3:1](../Services/Data/Api/ApiClient.cs#L3) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U018 | 提示 | IDE0005 · 冗余导入 | [Services/Data/Api/ApiClient.cs 丨 7:1](../Services/Data/Api/ApiClient.cs#L7) | 未用导入 using System.Net.Http.Json; | 删除该导入并在两种配置下重新编译。 |
| U019 | 提示 | IDE0005 · 冗余导入 | [Services/Data/Api/ClientInstallerApiService.cs 丨 7:1](../Services/Data/Api/ClientInstallerApiService.cs#L7) | 未用导入 using HITAPEX.Services; | 删除该导入并在两种配置下重新编译。 |
| U020 | 提示 | IDE0005 · 冗余导入 | [Services/FaqService.cs 丨 1:1](../Services/FaqService.cs#L1) | 未用导入 using System.Collections.Generic; | 删除该导入并在两种配置下重新编译。 |
| U021 | 提示 | IDE0005 · 冗余导入 | [Services/LocalizationService.cs 丨 1:1](../Services/LocalizationService.cs#L1) | 未用导入 using System.Collections.Generic; | 删除该导入并在两种配置下重新编译。 |
| U022 | 提示 | IDE0060 · 未用参数 | [Services/TelemetryConfigService.cs 丨 303:48](../Services/TelemetryConfigService.cs#L303) | 方法内未读取该参数。 game | 无外部签名约束时一并删除形参与实参。事件处理器保留签名并用弃元标识。 |
| U023 | 提示 | IDE0060 · 未用参数 | [Services/TelemetryConfigService.cs 丨 688:51](../Services/TelemetryConfigService.cs#L688) | 方法内未读取该参数。 game | 无外部签名约束时一并删除形参与实参。事件处理器保留签名并用弃元标识。 |
| U024 | 提示 | IDE0060 · 未用参数 | [Services/TelemetryConfigService.cs 丨 700:56](../Services/TelemetryConfigService.cs#L700) | 方法内未读取该参数。 game | 无外部签名约束时一并删除形参与实参。事件处理器保留签名并用弃元标识。 |
| U025 | 提示 | IDE0005 · 冗余导入 | [Services/Usb/DeviceProtocolService.cs 丨 5:1](../Services/Usb/DeviceProtocolService.cs#L5) | 未用导入 using HITAPEX.Services; | 删除该导入并在两种配置下重新编译。 |
| U026 | 提示 | IDE0005 · 冗余导入 | [ViewModels/MainWindowViewModel.cs 丨 1:1](../ViewModels/MainWindowViewModel.cs#L1) | 未用导入 using System.Collections.Generic; | 删除该导入并在两种配置下重新编译。 |
| U027 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 3:1](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L3) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U028 | 提示 | IDE0052 · 只写成员 | [Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 44:21](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L44) | 私有字段被赋值但值没有被读取。 BaseParameterControl._latestApiFirmwareVersion | 删除无效状态和赋值并保留必要副作用，或补齐遗漏的读取逻辑。 |
| U029 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/ButtonSettingsPopup.xaml.cs 丨 1:1](../Views/DeviceParameters/ButtonSettingsPopup.xaml.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U030 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/EditPresetPopup.xaml.cs 丨 1:1](../Views/DeviceParameters/EditPresetPopup.xaml.cs#L1) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U031 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/EditPresetPopup.xaml.cs 丨 9:1](../Views/DeviceParameters/EditPresetPopup.xaml.cs#L9) | 未用导入 using HITAPEX.Models; | 删除该导入并在两种配置下重新编译。 |
| U032 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/FfbCurvePopup.xaml.cs 丨 5:1](../Views/DeviceParameters/FfbCurvePopup.xaml.cs#L5) | 未用导入 using System.Windows.Shapes; | 删除该导入并在两种配置下重新编译。 |
| U033 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 3:1](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L3) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U034 | 提示 | IDE0052 · 只写成员 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 80:21](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L80) | 私有字段被赋值但值没有被读取。 PedalParameterControl._latestApiFirmwareVersion | 删除无效状态和赋值并保留必要副作用，或补齐遗漏的读取逻辑。 |
| U035 | 提示 | IDE0060 · 未用参数 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 570:48](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L570) | 方法内未读取该参数。 sender | 无外部签名约束时一并删除形参与实参。事件处理器保留签名并用弃元标识。 |
| U036 | 提示 | IDE0060 · 未用参数 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 1620:51](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L1620) | 方法内未读取该参数。 sender | 无外部签名约束时一并删除形参与实参。事件处理器保留签名并用弃元标识。 |
| U037 | 提示 | IDE0051 · 未调用成员 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 2313:18](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L2313) | 编译范围内找不到该私有成员的调用。 PedalParameterControl.UnsubscribeHidData | 核查 XAML、反射和生命周期。未使用的解绑方法优先接入卸载流程，其余无引用后删除。 |
| U038 | 提示 | IDE0051 · 未调用成员 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 2401:27](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L2401) | 编译范围内找不到该私有成员的调用。 PedalParameterControl.ApplyCurveTransform | 核查 XAML、反射和生命周期。未使用的解绑方法优先接入卸载流程，其余无引用后删除。 |
| U039 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 2:1](../Views/DeviceParameters/PresetListPopup.xaml.cs#L2) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U040 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 4:1](../Views/DeviceParameters/PresetListPopup.xaml.cs#L4) | 未用导入 using System.Threading.Tasks; | 删除该导入并在两种配置下重新编译。 |
| U041 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 14:1](../Views/DeviceParameters/PresetListPopup.xaml.cs#L14) | 未用导入 using HITAPEX.Models.Usb; | 删除该导入并在两种配置下重新编译。 |
| U042 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/RpmSettingsPopup.xaml.cs 丨 1:1](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U043 | 提示 | IDE0052 · 只写成员 | [Views/DeviceParameters/RpmSettingsPopup.xaml.cs 丨 501:17](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L501) | 私有字段被赋值但值没有被读取。 RpmSettingsPopup._strobeMode | 删除无效状态和赋值并保留必要副作用，或补齐遗漏的读取逻辑。 |
| U044 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 3:1](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L3) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U045 | 提示 | IDE0052 · 只写成员 | [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 39:21](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L39) | 私有字段被赋值但值没有被读取。 SteeringWheelParameterControl._latestApiFirmwareVersion | 删除无效状态和赋值并保留必要副作用，或补齐遗漏的读取逻辑。 |
| U046 | 提示 | IDE0051 · 未调用成员 | [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 2922:18](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L2922) | 编译范围内找不到该私有成员的调用。 SteeringWheelParameterControl.UnsubscribeHidData | 核查 XAML、反射和生命周期。未使用的解绑方法优先接入卸载流程，其余无引用后删除。 |
| U047 | 提示 | IDE0005 · 冗余导入 | [Views/DeviceUserControl.xaml.cs 丨 1:1](../Views/DeviceUserControl.xaml.cs#L1) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U048 | 提示 | IDE0005 · 冗余导入 | [Views/GameUserControl.xaml.cs 丨 3:1](../Views/GameUserControl.xaml.cs#L3) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U049 | 提示 | IDE0005 · 冗余导入 | [Views/GameUserControl.xaml.cs 丨 10:1](../Views/GameUserControl.xaml.cs#L10) | 未用导入 using System.Windows.Media.Effects; | 删除该导入并在两种配置下重新编译。 |
| U050 | 提示 | IDE0005 · 冗余导入 | [Views/GameUserControl.xaml.cs 丨 17:1](../Views/GameUserControl.xaml.cs#L17) | 未用导入 using HITAPEX.Controls; | 删除该导入并在两种配置下重新编译。 |
| U051 | 提示 | IDE0005 · 冗余导入 | [Views/GameUserControl.xaml.cs 丨 22:1](../Views/GameUserControl.xaml.cs#L22) | 未用导入 using HITAPEX.Services.Data.Api; | 删除该导入并在两种配置下重新编译。 |
| U052 | 提示 | IDE0052 · 只写成员 | [Views/GameUserControl.xaml.cs 丨 68:17](../Views/GameUserControl.xaml.cs#L68) | 私有字段被赋值但值没有被读取。 GameUserControl._packetCount | 删除无效状态和赋值并保留必要副作用，或补齐遗漏的读取逻辑。 |
| U053 | 提示 | IDE0005 · 冗余导入 | [Views/HelpUserControl.xaml.cs 丨 1:1](../Views/HelpUserControl.xaml.cs#L1) | 未用导入 using System.Collections.Generic; | 删除该导入并在两种配置下重新编译。 |
| U054 | 提示 | IDE0005 · 冗余导入 | [Views/HomeUserControl.xaml.cs 丨 11:1](../Views/HomeUserControl.xaml.cs#L11) | 未用导入 using System.ComponentModel; | 删除该导入并在两种配置下重新编译。 |
| U055 | 提示 | IDE0005 · 冗余导入 | [Views/HomeUserControl.xaml.cs 丨 14:1](../Views/HomeUserControl.xaml.cs#L14) | 未用导入 using HITAPEX.Controls; | 删除该导入并在两种配置下重新编译。 |
| U056 | 提示 | IDE0005 · 冗余导入 | [Views/HomeUserControl.xaml.cs 丨 19:1](../Views/HomeUserControl.xaml.cs#L19) | 未用导入 using HITAPEX.Services.Data.Api; | 删除该导入并在两种配置下重新编译。 |
| U057 | 提示 | IDE0051 · 未调用成员 | [Views/HomeUserControl.xaml.cs 丨 107:26](../Views/HomeUserControl.xaml.cs#L107) | 编译范围内找不到该私有成员的调用。 HomeUserControl.PedalTopMargin | 核查 XAML、反射和生命周期。未使用的解绑方法优先接入卸载流程，其余无引用后删除。 |
| U058 | 提示 | IDE0005 · 冗余导入 | [Views/LoginPopup.xaml.cs 丨 1:1](../Views/LoginPopup.xaml.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U059 | 提示 | IDE0005 · 冗余导入 | [Views/LoginPopup.xaml.cs 丨 3:1](../Views/LoginPopup.xaml.cs#L3) | 未用导入 using System.Linq; | 删除该导入并在两种配置下重新编译。 |
| U060 | 提示 | IDE0005 · 冗余导入 | [Views/SettingsUserControl.xaml.cs 丨 1:1](../Views/SettingsUserControl.xaml.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U061 | 提示 | IDE0005 · 冗余导入 | [Views/SettingsUserControl.xaml.cs 丨 8:1](../Views/SettingsUserControl.xaml.cs#L8) | 未用导入 using System.Threading; | 删除该导入并在两种配置下重新编译。 |
| U062 | 提示 | IDE0005 · 冗余导入 | [Views/SettingsUserControl.xaml.cs 丨 11:1](../Views/SettingsUserControl.xaml.cs#L11) | 未用导入 using System.Windows.Automation; | 删除该导入并在两种配置下重新编译。 |
| U063 | 提示 | IDE0005 · 冗余导入 | [Views/SettingsUserControl.xaml.cs 丨 16:1](../Views/SettingsUserControl.xaml.cs#L16) | 未用导入 using System.Windows.Media.Effects; | 删除该导入并在两种配置下重新编译。 |
| U064 | 提示 | IDE0005 · 冗余导入 | [Views/SettingsUserControl.xaml.cs 丨 19:1](../Views/SettingsUserControl.xaml.cs#L19) | 未用导入 using System.Windows.Shapes; | 删除该导入并在两种配置下重新编译。 |
| U065 | 提示 | IDE0051 · 未调用成员 | [Views/SettingsUserControl.xaml.cs 丨 958:18](../Views/SettingsUserControl.xaml.cs#L958) | 编译范围内找不到该私有成员的调用。 SettingsUserControl.SetLanguageSetting | 核查 XAML、反射和生命周期。未使用的解绑方法优先接入卸载流程，其余无引用后删除。 |
| U066 | 提示 | IDE0060 · 未用参数 | [Views/SettingsUserControl.xaml.cs 丨 1981:53](../Views/SettingsUserControl.xaml.cs#L1981) | 方法内未读取该参数。 smooth | 无外部签名约束时一并删除形参与实参。事件处理器保留签名并用弃元标识。 |
| U067 | 提示 | IDE0059 · 无效赋值 | [installer/HITAPEX.Setup/App.xaml.cs 丨 92:13](../installer/HITAPEX.Setup/App.xaml.cs#L92) | 赋予的初始值在读取前被覆盖。 code | 保留变量声明，去除被覆盖的初始化并验证异常分支。 |
| U068 | 提示 | IDE0052 · 只写成员 | [installer/HITAPEX.Setup/MainWindow.xaml.cs 丨 31:17](../installer/HITAPEX.Setup/MainWindow.xaml.cs#L31) | 私有字段被赋值但值没有被读取。 MainWindow._index | 删除无效状态和赋值并保留必要副作用，或补齐遗漏的读取逻辑。 |
| U069 | 提示 | IDE0005 · 冗余导入 | [installer/HITAPEX.Setup/Services/SilentUpdateProgress.cs 丨 1:1](../installer/HITAPEX.Setup/Services/SilentUpdateProgress.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U070 | 提示 | IDE0052 · 只写成员 | [installer/HITAPEX.Setup/Views/CompletePage.xaml.cs 丨 9:37](../installer/HITAPEX.Setup/Views/CompletePage.xaml.cs#L9) | 私有字段被赋值但值没有被读取。 CompletePage._ctx | 删除无效状态和赋值并保留必要副作用，或补齐遗漏的读取逻辑。 |
| U071 | 提示 | IDE0005 · 冗余导入 | [installer/HITAPEX.Setup/Views/SilentProgressWindow.xaml.cs 丨 1:1](../installer/HITAPEX.Setup/Views/SilentProgressWindow.xaml.cs#L1) | 未用导入 using System; | 删除该导入并在两种配置下重新编译。 |
| U072 | 提示 | IDE0005 · 冗余导入 | [installer/HITAPEX.Setup/Views/WelcomePage.xaml.cs 丨 1:1](../installer/HITAPEX.Setup/Views/WelcomePage.xaml.cs#L1) | 未用导入 using System.ComponentModel; | 删除该导入并在两种配置下重新编译。 |
| U073 | 提示 | IDE0005 · 冗余导入 | [installer/HITAPEX.Setup/Views/WelcomePage.xaml.cs 丨 7:1](../installer/HITAPEX.Setup/Views/WelcomePage.xaml.cs#L7) | 未用导入 using HITAPEX.Setup.Services; | 删除该导入并在两种配置下重新编译。 |
| U074 | 提示 | IDE0051 · 未调用成员 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 624:25](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L624) | 编译范围内找不到该私有成员的调用。 UninstallDialog.Color | 核查 XAML、反射和生命周期。未使用的解绑方法优先接入卸载流程，其余无引用后删除。 |
| U075 | 提示 | IDE0051 · 未调用成员 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 628:25](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L628) | 编译范围内找不到该私有成员的调用。 UninstallDialog.Color | 核查 XAML、反射和生命周期。未使用的解绑方法优先接入卸载流程，其余无引用后删除。 |
| U076 | 提示 | IDE0060 · 未用参数 | [installer/Installer.Core/FileInstaller.cs 丨 201:86](../installer/Installer.Core/FileInstaller.cs) | 初查第 201 行的 fallbackDeleteRoot 参数未使用。Q03 调整清理逻辑后，该参数已移除。 | 无外部签名约束时一并删除形参与实参。事件处理器保留签名并用弃元标识。 |
| U077 | 提示 | IDE0005 · 冗余导入 | [installer/Installer.Core/PathValidator.cs 丨 1:1](../installer/Installer.Core/PathValidator.cs#L1) | 未用导入 using System.Runtime.InteropServices; | 删除该导入并在两种配置下重新编译。 |
| U078 | 提示 | IDE0005 · 冗余导入 | [installer/Installer.Core/PayloadReader.cs 丨 2:1](../installer/Installer.Core/PayloadReader.cs#L2) | 未用导入 using System.IO; | 删除该导入并在两种配置下重新编译。 |

## 文档注释

| 编号 | 严重程度 | 问题类型 | 所在文件路径及行号 | 问题描述 | 修复建议 |
|---|---|---|---|---|---|
| X001 | 提示 | CS1570 · XML 注释 | [Helpers/UiPreloader.cs 丨 18:7](../Helpers/UiPreloader.cs#L18) | 文档注释无法按 XML 正确解析。 'End tag 'summary' does not match the start tag 'remarks'.' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X002 | 提示 | CS1574 · XML 注释 | [MainWindow.xaml.cs 丨 284:42](../MainWindow.xaml.cs#L284) | 文档中的 cref 无法解析。 ScaleMargin | 将引用改为当前有效符号或移除已失效的链接。 |
| X003 | 提示 | CS1574 · XML 注释 | [Models/GameItem.cs 丨 13:16](../Models/GameItem.cs#L13) | 文档中的 cref 无法解析。 LocalGameCacheService | 将引用改为当前有效符号或移除已失效的链接。 |
| X004 | 提示 | CS1574 · XML 注释 | [Models/GameItem.cs 丨 82:50](../Models/GameItem.cs#L82) | 文档中的 cref 无法解析。 GameLauncher | 将引用改为当前有效符号或移除已失效的链接。 |
| X005 | 提示 | CS1570 · XML 注释 | [Models/Usb/DeviceInfoResponse.cs 丨 15:34](../Models/Usb/DeviceInfoResponse.cs#L15) | 文档注释无法按 XML 正确解析。 'An identifier was expected.' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X006 | 提示 | CS1570 · XML 注释 | [Models/Usb/DeviceInfoResponse.cs 丨 15:35](../Models/Usb/DeviceInfoResponse.cs#L15) | 文档注释无法按 XML 正确解析。 '8' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X007 | 提示 | CS1570 · XML 注释 | [Models/Usb/DeviceInfoResponse.cs 丨 15:35](../Models/Usb/DeviceInfoResponse.cs#L15) | 文档注释无法按 XML 正确解析。 'An identifier was expected.' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X008 | 提示 | CS1570 · XML 注释 | [Models/Usb/DeviceInfoResponse.cs 丨 18:41](../Models/Usb/DeviceInfoResponse.cs#L18) | 文档注释无法按 XML 正确解析。 'An identifier was expected.' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X009 | 提示 | CS1570 · XML 注释 | [Models/Usb/DeviceInfoResponse.cs 丨 18:42](../Models/Usb/DeviceInfoResponse.cs#L18) | 文档注释无法按 XML 正确解析。 '8' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X010 | 提示 | CS1570 · XML 注释 | [Models/Usb/DeviceInfoResponse.cs 丨 18:42](../Models/Usb/DeviceInfoResponse.cs#L18) | 文档注释无法按 XML 正确解析。 'An identifier was expected.' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X011 | 提示 | CS1570 · XML 注释 | [Models/Usb/VidPidPair.cs 丨 8:48](../Models/Usb/VidPidPair.cs#L8) | 文档注释无法按 XML 正确解析。 'Reference to undefined entity 'PID_0002'.' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X012 | 提示 | CS1573 · XML 注释 | [Services/Data/Api/ApiClient.cs 丨 244:140](../Services/Data/Api/ApiClient.cs#L244) | 方法的参数文档不完整。 ct | 为该参数补充 param 说明，注明取消、可空或默认语义。 |
| X013 | 提示 | CS1573 · XML 注释 | [Services/Data/Api/ApiClient.cs 丨 360:27](../Services/Data/Api/ApiClient.cs#L360) | 方法的参数文档不完整。 ct | 为该参数补充 param 说明，注明取消、可空或默认语义。 |
| X014 | 提示 | CS1573 · XML 注释 | [Services/Data/Api/DevicePresetApiService.cs 丨 108:27](../Services/Data/Api/DevicePresetApiService.cs#L108) | 方法的参数文档不完整。 ct | 为该参数补充 param 说明，注明取消、可空或默认语义。 |
| X015 | 提示 | CS1573 · XML 注释 | [Services/Usb/FirmwareUpdateService.cs 丨 633:32](../Services/Usb/FirmwareUpdateService.cs#L633) | 方法的参数文档不完整。 progress | 为该参数补充 param 说明，注明取消、可空或默认语义。 |
| X016 | 提示 | CS1573 · XML 注释 | [Services/Usb/FirmwareUpdateService.cs 丨 634:27](../Services/Usb/FirmwareUpdateService.cs#L634) | 方法的参数文档不完整。 ct | 为该参数补充 param 说明，注明取消、可空或默认语义。 |
| X017 | 提示 | CS1570 · XML 注释 | [Services/Usb/HidService.cs 丨 420:41](../Services/Usb/HidService.cs#L420) | 文档注释无法按 XML 正确解析。 'Reference to undefined entity 'pid_xxxx'.' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X018 | 提示 | CS1587 · XML 注释 | [Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 1615:5](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L1615) | 文档注释没有附着在有效声明上。 | 移至对应声明之前，普通实现说明改为双斜线注释。 |
| X019 | 提示 | CS1587 · XML 注释 | [Views/DeviceParameters/RpmSettingsPopup.xaml.cs 丨 732:5](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs#L732) | 文档注释没有附着在有效声明上。 | 移至对应声明之前，普通实现说明改为双斜线注释。 |
| X020 | 提示 | CS1570 · XML 注释 | [Views/HelpUserControl.xaml.cs 丨 35:20](../Views/HelpUserControl.xaml.cs#L35) | 文档注释无法按 XML 正确解析。 'Reference to undefined entity 'A'.' | 转义小于号与 &，修正不配对标签后重新生成 XML 文档。 |
| X021 | 提示 | CS1573 · XML 注释 | [installer/Installer.Core/PathValidator.cs 丨 98:54](../installer/Installer.Core/PathValidator.cs#L98) | 方法的参数文档不完整。 appDir | 为该参数补充 param 说明，注明取消、可空或默认语义。 |
| X022 | 提示 | CS1573 · XML 注释 | [installer/Installer.Core/PathValidator.cs 丨 98:96](../installer/Installer.Core/PathValidator.cs#L98) | 方法的参数文档不完整。 reason | 为该参数补充 param 说明，注明取消、可空或默认语义。 |

## 推荐规则

| 编号 | 严重程度 | 问题类型 | 所在文件路径及行号 | 问题描述 | 修复建议 |
|---|---|---|---|---|---|
| A001 | 提示 | CA1822 · 成员设计 | [App.xaml.cs 丨 220:18](../App.xaml.cs#L220) | 成员没有访问实例状态。 InitializeUsbManager | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A002 | 提示 | CA1305 · 区域性 | [Controls/PortStepperControl.xaml.cs 丨 41:16](../Controls/PortStepperControl.xaml.cs#L41) | 格式化或转换隐式使用进程区域。 int.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A003 | 提示 | CA1725 · 重写契约 | [Controls/SkipInkTextBlock.cs 丨 171:57](../Controls/SkipInkTextBlock.cs#L171) | 重写参数名与基类不一致。 | 将 dc 调整为 drawingContext 并同时更新方法体。 |
| A004 | 提示 | CA1816 · 释放模式 | [Helpers/TrayIcon.cs 丨 152:17](../Helpers/TrayIcon.cs#L152) | Dispose 缺少对终结过程的规范处理。 | 非密封类型按释放模式调用 GC.SuppressFinalize(this)，或确认无需继承后密封。 |
| A005 | 提示 | CA2263 · 泛型调用 | [Helpers/TrayIcon.cs 丨 207:28](../Helpers/TrayIcon.cs#L207) | 调用传入 typeof 参数的非泛型重载。 | 适用时采用泛型重载，保留结构体大小与布局测试。 |
| A006 | 提示 | CA2263 · 泛型调用 | [Helpers/TrayIcon.cs 丨 303:28](../Helpers/TrayIcon.cs#L303) | 调用传入 typeof 参数的非泛型重载。 | 适用时采用泛型重载，保留结构体大小与布局测试。 |
| A007 | 提示 | CA2263 · 泛型调用 | [Helpers/TrayIcon.cs 丨 325:28](../Helpers/TrayIcon.cs#L325) | 调用传入 typeof 参数的非泛型重载。 | 适用时采用泛型重载，保留结构体大小与布局测试。 |
| A008 | 提示 | CA2101 · 互操作 | [Helpers/TrayIcon.cs 丨 393:6](../Helpers/TrayIcon.cs#L393) | 字符串封送策略未显式确定。 | 与原生函数 A/W 入口核对后显式指定 Unicode 或对应 MarshalAs，并测试非 ASCII 路径。 |
| A009 | 提示 | CA1001 · 资源归属 | [MainWindow.xaml.cs 丨 31:22](../MainWindow.xaml.cs#L31) | 类型持有可释放字段，未实现 IDisposable。 _trayIcon | OnClosed 第 1031 行已释放托盘对象，核对所有退出路径即可，无需机械追加 Dispose。 |
| A010 | 提示 | CA1822 · 成员设计 | [MainWindow.xaml.cs 丨 618:20](../MainWindow.xaml.cs#L618) | 成员没有访问实例状态。 BuildPrimaryButton | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A011 | 提示 | CA1805 · 冗余初始化 | [Models/DeviceParameters.cs 丨 27:44](../Models/DeviceParameters.cs#L27) | 显式初始化为类型默认值。 ResponseCurve | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A012 | 提示 | CA1805 · 冗余初始化 | [Models/DeviceParameters.cs 丨 30:39](../Models/DeviceParameters.cs#L30) | 显式初始化为类型默认值。 WorkMode | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A013 | 提示 | CA1805 · 冗余初始化 | [Models/DeviceParameters.cs 丨 152:44](../Models/DeviceParameters.cs#L152) | 显式初始化为类型默认值。 ThrottleCurve | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A014 | 提示 | CA1805 · 冗余初始化 | [Models/DeviceParameters.cs 丨 168:41](../Models/DeviceParameters.cs#L168) | 显式初始化为类型默认值。 BrakeCurve | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A015 | 提示 | CA1305 · 区域性 | [Models/FirmwareVersionInfo.cs 丨 181:68](../Models/FirmwareVersionInfo.cs#L181) | 格式化或转换隐式使用进程区域。 int.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A016 | 提示 | CA1816 · 释放模式 | [Services/Data/Api/ApiClient.cs 丨 160:17](../Services/Data/Api/ApiClient.cs#L160) | Dispose 缺少对终结过程的规范处理。 | 非密封类型按释放模式调用 GC.SuppressFinalize(this)，或确认无需继承后密封。 |
| A017 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 195:21](../Services/Data/Api/ApiClient.cs#L195) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A018 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 196:21](../Services/Data/Api/ApiClient.cs#L196) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A019 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 196:50](../Services/Data/Api/ApiClient.cs#L196) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A020 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 197:21](../Services/Data/Api/ApiClient.cs#L197) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A021 | 提示 | CA1068 · 参数顺序 | [Services/Data/Api/ApiClient.cs 丨 277:46](../Services/Data/Api/ApiClient.cs#L277) | 取消令牌未置于参数列表末尾。 | 内部接口将 CancellationToken 调至最后，同步检查命名参数调用。 |
| A022 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 450:9](../Services/Data/Api/ApiClient.cs#L450) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A023 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 451:9](../Services/Data/Api/ApiClient.cs#L451) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A024 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 451:38](../Services/Data/Api/ApiClient.cs#L451) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A025 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 452:9](../Services/Data/Api/ApiClient.cs#L452) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A026 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 453:9](../Services/Data/Api/ApiClient.cs#L453) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A027 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/ApiClient.cs 丨 454:9](../Services/Data/Api/ApiClient.cs#L454) | 字符串前后缀比较受当前区域影响。 string.EndsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A028 | 提示 | CA1852 · 类型设计 | [Services/Data/Api/ApiClient.cs 丨 504:16](../Services/Data/Api/ApiClient.cs#L504) | 内部类型没有派生类。 ApiErrorBody | 若无代理与继承需求，可声明为 sealed。 |
| A029 | 提示 | CA1000 · API 设计 | [Services/Data/Api/ApiClient.cs 丨 547:32](../Services/Data/Api/ApiClient.cs#L547) | 在泛型类型上定义静态工厂。 | 若调用者必须重复类型参数，考虑提取非泛型工厂。保留有意设计时记录理由。 |
| A030 | 提示 | CA1000 · API 设计 | [Services/Data/Api/ApiClient.cs 丨 551:32](../Services/Data/Api/ApiClient.cs#L551) | 在泛型类型上定义静态工厂。 | 若调用者必须重复类型参数，考虑提取非泛型工厂。保留有意设计时记录理由。 |
| A031 | 提示 | CA1001 · 资源归属 | [Services/Data/Api/ClientInstallerApiService.cs 丨 77:14](../Services/Data/Api/ClientInstallerApiService.cs#L77) | 类型持有可释放字段，未实现 IDisposable。 _apiClient | 已有 Dispose 方法，补齐 IDisposable 契约，保留 App.OnExit 的释放路径。 |
| A032 | 提示 | CA1822 · 成员设计 | [Services/Data/Api/ClientInstallerApiService.cs 丨 187:48](../Services/Data/Api/ClientInstallerApiService.cs#L187) | 成员没有访问实例状态。 DownloadInstallerAsync | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A033 | 提示 | CA1001 · 资源归属 | [Services/Data/Api/DevicePresetApiService.cs 丨 21:14](../Services/Data/Api/DevicePresetApiService.cs#L21) | 类型持有可释放字段，未实现 IDisposable。 _apiClient | 确认所有权，统一在退出或卸载时释放。已由窗口关闭钩子负责时记录生命周期，避免重复释放。 |
| A034 | 提示 | CA1822 · 成员设计 | [Services/Data/Api/DevicePresetApiService.cs 丨 102:36](../Services/Data/Api/DevicePresetApiService.cs#L102) | 成员没有访问实例状态。 DownloadPresetAsync | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A035 | 提示 | CA1305 · 区域性 | [Services/Data/Api/DevicePresetApiService.cs 丨 163:19](../Services/Data/Api/DevicePresetApiService.cs#L163) | 格式化或转换隐式使用进程区域。 int.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A036 | 提示 | CA1305 · 区域性 | [Services/Data/Api/DevicePresetApiService.cs 丨 164:19](../Services/Data/Api/DevicePresetApiService.cs#L164) | 格式化或转换隐式使用进程区域。 int.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A037 | 提示 | CA1001 · 资源归属 | [Services/Data/Api/FirmwareApiService.cs 丨 74:14](../Services/Data/Api/FirmwareApiService.cs#L74) | 类型持有可释放字段，未实现 IDisposable。 _apiClient | 确认所有权，统一在退出或卸载时释放。已由窗口关闭钩子负责时记录生命周期，避免重复释放。 |
| A038 | 提示 | CA1305 · 区域性 | [Services/Data/Api/FirmwareApiService.cs 丨 92:22](../Services/Data/Api/FirmwareApiService.cs#L92) | 格式化或转换隐式使用进程区域。 int.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A039 | 提示 | CA1305 · 区域性 | [Services/Data/Api/FirmwareApiService.cs 丨 93:22](../Services/Data/Api/FirmwareApiService.cs#L93) | 格式化或转换隐式使用进程区域。 int.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A040 | 提示 | CA1822 · 成员设计 | [Services/Data/Api/FirmwareApiService.cs 丨 185:47](../Services/Data/Api/FirmwareApiService.cs#L185) | 成员没有访问实例状态。 DownloadFirmwareAsync | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A041 | 提示 | CA1001 · 资源归属 | [Services/Data/Api/UserApiService.cs 丨 15:14](../Services/Data/Api/UserApiService.cs#L15) | 类型持有可释放字段，未实现 IDisposable。 _apiClient | 确认所有权，统一在退出或卸载时释放。已由窗口关闭钩子负责时记录生命周期，避免重复释放。 |
| A042 | 提示 | CA1310 · 字符串比较 | [Services/Data/Api/UserApiService.cs 丨 65:17](../Services/Data/Api/UserApiService.cs#L65) | 字符串前后缀比较受当前区域影响。 string.StartsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A043 | 提示 | CA1822 · 成员设计 | [Services/Data/Api/UserApiService.cs 丨 81:17](../Services/Data/Api/UserApiService.cs#L81) | 成员没有访问实例状态。 IsLoggedIn | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A044 | 提示 | CA1822 · 成员设计 | [Services/GameProcessMonitor.cs 丨 206:28](../Services/GameProcessMonitor.cs#L206) | 成员没有访问实例状态。 GetWatchableGames | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A045 | 提示 | CA1859 · 静态类型 | [Services/GameProcessMonitor.cs 丨 267:101](../Services/GameProcessMonitor.cs#L267) | 内部调用可使用更具体的类型。 snapshot → System.Collections.Generic.Dictionary<string, System.DateTime?> | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A046 | 提示 | CA1305 · 区域性 | [Services/LocalizationService.cs 丨 120:45](../Services/LocalizationService.cs#L120) | 格式化或转换隐式使用进程区域。 string.Format(string, params object[]) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A047 | 提示 | CA1805 · 冗余初始化 | [Services/PresetEncryptor.cs 丨 22:43](../Services/PresetEncryptor.cs#L22) | 显式初始化为类型默认值。 Enabled | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A048 | 提示 | CA1001 · 资源归属 | [Services/PresetService.cs 丨 24:14](../Services/PresetService.cs#L24) | 类型持有可释放字段，未实现 IDisposable。 _checkLock, _fileLock | 确认所有权，统一在退出或卸载时释放。已由窗口关闭钩子负责时记录生命周期，避免重复释放。 |
| A049 | 提示 | CA1822 · 成员设计 | [Services/PresetService.cs 丨 369:17](../Services/PresetService.cs#L369) | 成员没有访问实例状态。 ExportPreset | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A050 | 提示 | CA1822 · 成员设计 | [Services/PresetService.cs 丨 395:24](../Services/PresetService.cs#L395) | 成员没有访问实例状态。 ImportPreset | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A051 | 提示 | CA2263 · 泛型调用 | [Services/PresetService.cs 丨 404:18](../Services/PresetService.cs#L404) | 调用传入 typeof 参数的非泛型重载。 | 适用时采用泛型重载，保留结构体大小与布局测试。 |
| A052 | 提示 | CA1822 · 成员设计 | [Services/SteamInstallService.cs 丨 57:30](../Services/SteamInstallService.cs#L57) | 成员没有访问实例状态。 FindGameManifest | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A053 | 提示 | CA1822 · 成员设计 | [Services/SteamInstallService.cs 丨 81:26](../Services/SteamInstallService.cs#L81) | 成员没有访问实例状态。 GetSteamLibraryPaths | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A054 | 提示 | CA1310 · 字符串比较 | [Services/SteamInstallService.cs 丨 132:22](../Services/SteamInstallService.cs#L132) | 字符串前后缀比较受当前区域影响。 string.StartsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A055 | 提示 | CA1310 · 字符串比较 | [Services/SteamInstallService.cs 丨 167:22](../Services/SteamInstallService.cs#L167) | 字符串前后缀比较受当前区域影响。 string.StartsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A056 | 提示 | CA1310 · 字符串比较 | [Services/SteamInstallService.cs 丨 194:22](../Services/SteamInstallService.cs#L194) | 字符串前后缀比较受当前区域影响。 string.StartsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A057 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 17:31](../Services/TelemetryAPI.cs#L17) | 公开暴露了 P/Invoke 原始入口。 StartTelemetry | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A058 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 22:31](../Services/TelemetryAPI.cs#L22) | 公开暴露了 P/Invoke 原始入口。 GetTelemetryData | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A059 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 26:31](../Services/TelemetryAPI.cs#L26) | 公开暴露了 P/Invoke 原始入口。 StopTelemetry | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A060 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 30:30](../Services/TelemetryAPI.cs#L30) | 公开暴露了 P/Invoke 原始入口。 GetSDKVersion | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A061 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 34:32](../Services/TelemetryAPI.cs#L34) | 公开暴露了 P/Invoke 原始入口。 GetSupportedFlags | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A062 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 39:31](../Services/TelemetryAPI.cs#L39) | 公开暴露了 P/Invoke 原始入口。 SetUDPSettings | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A063 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 44:31](../Services/TelemetryAPI.cs#L44) | 公开暴露了 P/Invoke 原始入口。 SetUDPSettings | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A064 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 48:31](../Services/TelemetryAPI.cs#L48) | 公开暴露了 P/Invoke 原始入口。 SetRangeCheckEnabled | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A065 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 52:30](../Services/TelemetryAPI.cs#L52) | 公开暴露了 P/Invoke 原始入口。 GetLastTelemetryError | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A066 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 56:30](../Services/TelemetryAPI.cs#L56) | 公开暴露了 P/Invoke 原始入口。 GetLastTelemetryErrorMessage | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A067 | 提示 | CA1401 · 互操作 | [Services/TelemetryAPI.cs 丨 61:31](../Services/TelemetryAPI.cs#L61) | 公开暴露了 P/Invoke 原始入口。 GetTelemetryStatus | 将原生声明收窄为内部或私有，用托管包装统一校验和处理失败。 |
| A068 | 提示 | CA1707 · 命名约定 | [Services/TelemetryAPI.cs 丨 216:9](../Services/TelemetryAPI.cs#L216) | 公开名称包含下划线。 HITAPEX.Services.TelemetryAPI.GameId.F1_2022 | 按项目命名约定统一。若对应原生枚举或发布文件约定，保留兼容名并注明例外。 |
| A069 | 提示 | CA1707 · 命名约定 | [Services/TelemetryAPI.cs 丨 217:9](../Services/TelemetryAPI.cs#L217) | 公开名称包含下划线。 HITAPEX.Services.TelemetryAPI.GameId.F1_2023 | 按项目命名约定统一。若对应原生枚举或发布文件约定，保留兼容名并注明例外。 |
| A070 | 提示 | CA1707 · 命名约定 | [Services/TelemetryAPI.cs 丨 218:9](../Services/TelemetryAPI.cs#L218) | 公开名称包含下划线。 HITAPEX.Services.TelemetryAPI.GameId.F1_2024 | 按项目命名约定统一。若对应原生枚举或发布文件约定，保留兼容名并注明例外。 |
| A071 | 提示 | CA1707 · 命名约定 | [Services/TelemetryAPI.cs 丨 219:9](../Services/TelemetryAPI.cs#L219) | 公开名称包含下划线。 HITAPEX.Services.TelemetryAPI.GameId.F1_2025 | 按项目命名约定统一。若对应原生枚举或发布文件约定，保留兼容名并注明例外。 |
| A072 | 提示 | CA1305 · 区域性 | [Services/TelemetryAPI.cs 丨 367:21](../Services/TelemetryAPI.cs#L367) | 格式化或转换隐式使用进程区域。 int.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A073 | 提示 | CA1822 · 成员设计 | [Services/TelemetryService.cs 丨 104:16](../Services/TelemetryService.cs#L104) | 成员没有访问实例状态。 SdkVersion | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A074 | 提示 | CA1068 · 参数顺序 | [Services/TelemetryService.cs 丨 432:18](../Services/TelemetryService.cs#L432) | 取消令牌未置于参数列表末尾。 | 内部接口将 CancellationToken 调至最后，同步检查命名参数调用。 |
| A075 | 提示 | CA1822 · 成员设计 | [Services/TelemetryService.cs 丨 748:17](../Services/TelemetryService.cs#L748) | 成员没有访问实例状态。 IsGameProcessRunning | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A076 | 提示 | CA1822 · 成员设计 | [Services/TelemetryService.cs 丨 919:45](../Services/TelemetryService.cs#L919) | 成员没有访问实例状态。 GetTargetDevices | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A077 | 提示 | CA1816 · 释放模式 | [Services/TelemetryService.cs 丨 955:17](../Services/TelemetryService.cs#L955) | Dispose 缺少对终结过程的规范处理。 | 非密封类型按释放模式调用 GC.SuppressFinalize(this)，或确认无需继承后密封。 |
| A078 | 提示 | CA1852 · 类型设计 | [Services/Usb/DeviceProtocolService.cs 丨 37:26](../Services/Usb/DeviceProtocolService.cs#L37) | 内部类型没有派生类。 PresetNameCollectionState | 若无代理与继承需求，可声明为 sealed。 |
| A079 | 提示 | CA1835 · 异步读取 | [Services/Usb/DeviceSerialChannel.cs 丨 222:39](../Services/Usb/DeviceSerialChannel.cs#L222) | 仍调用旧数组重载。 | 用 AsMemory 切出实际范围，调用支持 CancellationToken 的 ReadAsync 并测量分配。 |
| A080 | 提示 | CA1816 · 释放模式 | [Services/Usb/DeviceSerialChannel.cs 丨 350:17](../Services/Usb/DeviceSerialChannel.cs#L350) | Dispose 缺少对终结过程的规范处理。 | 非密封类型按释放模式调用 GC.SuppressFinalize(this)，或确认无需继承后密封。 |
| A081 | 提示 | CA1001 · 资源归属 | [Services/Usb/FirmwareUpdateService.cs 丨 125:14](../Services/Usb/FirmwareUpdateService.cs#L125) | 类型持有可释放字段，未实现 IDisposable。 _updateGate | 确认所有权，统一在退出或卸载时释放。已由窗口关闭钩子负责时记录生命周期，避免重复释放。 |
| A082 | 提示 | CA1822 · 成员设计 | [Services/Usb/FirmwareUpdateService.cs 丨 789:40](../Services/Usb/FirmwareUpdateService.cs#L789) | 成员没有访问实例状态。 WaitForUpdateModeDeviceAsync | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A083 | 提示 | CA2101 · 互操作 | [Services/Usb/HidNative.cs 丨 89:6](../Services/Usb/HidNative.cs#L89) | 字符串封送策略未显式确定。 | 与原生函数 A/W 入口核对后显式指定 Unicode 或对应 MarshalAs，并测试非 ASCII 路径。 |
| A084 | 提示 | CA2101 · 互操作 | [Services/Usb/HidNative.cs 丨 137:6](../Services/Usb/HidNative.cs#L137) | 字符串封送策略未显式确定。 | 与原生函数 A/W 入口核对后显式指定 Unicode 或对应 MarshalAs，并测试非 ASCII 路径。 |
| A085 | 提示 | CA1513 · 异常风格 | [Services/Usb/HidService.cs 丨 50:9](../Services/Usb/HidService.cs#L50) | 显式构造对象已释放异常。 | 适用时改用 ObjectDisposedException.ThrowIf 并保持异常语义。 |
| A086 | 提示 | CA1816 · 释放模式 | [Services/Usb/HidService.cs 丨 88:17](../Services/Usb/HidService.cs#L88) | Dispose 缺少对终结过程的规范处理。 | 非密封类型按释放模式调用 GC.SuppressFinalize(this)，或确认无需继承后密封。 |
| A087 | 提示 | CA1822 · 成员设计 | [Services/Usb/HidService.cs 丨 96:17](../Services/Usb/HidService.cs#L96) | 成员没有访问实例状态。 IsBaseSimulationRunningForTest | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A088 | 提示 | CA1852 · 类型设计 | [Services/Usb/HidService.cs 丨 412:16](../Services/Usb/HidService.cs#L412) | 内部类型没有派生类。 HidChannel | 若无代理与继承需求，可声明为 sealed。 |
| A089 | 提示 | CA1716 · 跨语言命名 | [Services/Usb/IHidService.cs 丨 35:10](../Services/Usb/IHidService.cs#L35) | 接口成员与其他语言关键字重名。 Stop | 有跨语言调用需求时提供明确的别名。仅供 C# 使用时可保留。 |
| A090 | 提示 | CA1716 · 跨语言命名 | [Services/Usb/IUsbSerialManager.cs 丨 49:10](../Services/Usb/IUsbSerialManager.cs#L49) | 接口成员与其他语言关键字重名。 Stop | 有跨语言调用需求时提供明确的别名。仅供 C# 使用时可保留。 |
| A091 | 提示 | CA1816 · 释放模式 | [Services/Usb/UsbDeviceDiscovery.cs 丨 344:17](../Services/Usb/UsbDeviceDiscovery.cs#L344) | Dispose 缺少对终结过程的规范处理。 | 非密封类型按释放模式调用 GC.SuppressFinalize(this)，或确认无需继承后密封。 |
| A092 | 提示 | CA1816 · 释放模式 | [Services/Usb/UsbSerialManager.cs 丨 366:17](../Services/Usb/UsbSerialManager.cs#L366) | Dispose 缺少对终结过程的规范处理。 | 非密封类型按释放模式调用 GC.SuppressFinalize(this)，或确认无需继承后密封。 |
| A093 | 提示 | CA1305 · 区域性 | [Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 1070:59](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L1070) | 格式化或转换隐式使用进程区域。 sbyte.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A094 | 提示 | CA1305 · 区域性 | [Views/DeviceParameters/BaseParameterControl.xaml.cs 丨 2113:20](../Views/DeviceParameters/BaseParameterControl.xaml.cs#L2113) | 格式化或转换隐式使用进程区域。 double.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A095 | 提示 | CA1304 · 区域性 | [Views/DeviceParameters/EditPresetPopup.xaml.cs 丨 145:27](../Views/DeviceParameters/EditPresetPopup.xaml.cs#L145) | 大小写转换依赖当前区域。 char.ToUpper(char) | 用于索引时采用 ToUpperInvariant，语言相关分组显式指定区域。 |
| A096 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/EditPresetPopup.xaml.cs 丨 164:30](../Views/DeviceParameters/EditPresetPopup.xaml.cs#L164) | 内部调用可使用更具体的类型。 CreateGroupHeader → System.Windows.Controls.Border | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A097 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/EditPresetPopup.xaml.cs 丨 186:30](../Views/DeviceParameters/EditPresetPopup.xaml.cs#L186) | 内部调用可使用更具体的类型。 CreateAllGameItem → System.Windows.Controls.CheckBox | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A098 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/EditPresetPopup.xaml.cs 丨 239:30](../Views/DeviceParameters/EditPresetPopup.xaml.cs#L239) | 内部调用可使用更具体的类型。 CreateSelectedGameItem → System.Windows.Controls.Grid | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A099 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/FfbCurvePopup.xaml.cs 丨 484:29](../Views/DeviceParameters/FfbCurvePopup.xaml.cs#L484) | 内部调用可使用更具体的类型。 BuildCurveGeometry → System.Windows.Media.PathGeometry | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A100 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/FfbCurvePopup.xaml.cs 丨 484:69](../Views/DeviceParameters/FfbCurvePopup.xaml.cs#L484) | 内部调用可使用更具体的类型。 points → System.Collections.Generic.List<System.Windows.Point> | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A101 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/FfbCurvePopup.xaml.cs 丨 566:73](../Views/DeviceParameters/FfbCurvePopup.xaml.cs#L566) | 内部调用可使用更具体的类型。 points → System.Collections.Generic.List<System.Windows.Point> | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A102 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 29:40](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L29) | 显式初始化为类型默认值。 _clutchDeadZoneLeft | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A103 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 30:41](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L30) | 显式初始化为类型默认值。 _clutchDeadZoneRight | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A104 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 31:44](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L31) | 显式初始化为类型默认值。 _isClutchDraggingDeadZone | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A105 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 32:50](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L32) | 显式初始化为类型默认值。 _clutchDraggingDeadZoneThumb | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A106 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 38:36](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L38) | 显式初始化为类型默认值。 _isClutchDragging | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A107 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 39:43](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L39) | 显式初始化为类型默认值。 _clutchDraggingPoint | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A108 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 43:39](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L43) | 显式初始化为类型默认值。 _brakeDeadZoneLeft | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A109 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 44:40](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L44) | 显式初始化为类型默认值。 _brakeDeadZoneRight | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A110 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 45:43](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L45) | 显式初始化为类型默认值。 _isBrakeDraggingDeadZone | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A111 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 46:49](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L46) | 显式初始化为类型默认值。 _brakeDraggingDeadZoneThumb | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A112 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 52:35](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L52) | 显式初始化为类型默认值。 _isBrakeDragging | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A113 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 53:42](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L53) | 显式初始化为类型默认值。 _brakeDraggingPoint | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A114 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 57:42](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L57) | 显式初始化为类型默认值。 _throttleDeadZoneLeft | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A115 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 58:43](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L58) | 显式初始化为类型默认值。 _throttleDeadZoneRight | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A116 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 59:46](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L59) | 显式初始化为类型默认值。 _isThrottleDraggingDeadZone | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A117 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 60:52](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L60) | 显式初始化为类型默认值。 _throttleDraggingDeadZoneThumb | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A118 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 66:38](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L66) | 显式初始化为类型默认值。 _isThrottleDragging | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A119 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceParameters/PedalParameterControl.xaml.cs 丨 67:45](../Views/DeviceParameters/PedalParameterControl.xaml.cs#L67) | 显式初始化为类型默认值。 _throttleDraggingPoint | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A120 | 提示 | CA1001 · 资源归属 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 27:22](../Views/DeviceParameters/PresetListPopup.xaml.cs#L27) | 类型持有可释放字段，未实现 IDisposable。 _popupDelayCts | 确认所有权，统一在退出或卸载时释放。已由窗口关闭钩子负责时记录生命周期，避免重复释放。 |
| A121 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 824:30](../Views/DeviceParameters/PresetListPopup.xaml.cs#L824) | 内部调用可使用更具体的类型。 CreatePresetItem → System.Windows.Controls.ContentControl | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A122 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 889:30](../Views/DeviceParameters/PresetListPopup.xaml.cs#L889) | 内部调用可使用更具体的类型。 CreatePersonalPresetItem → System.Windows.Controls.ContentControl | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A123 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 1084:37](../Views/DeviceParameters/PresetListPopup.xaml.cs#L1084) | 内部调用可使用更具体的类型。 CreateIconButton → System.Windows.Controls.Grid | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A124 | 提示 | CA1859 · 静态类型 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 1308:30](../Views/DeviceParameters/PresetListPopup.xaml.cs#L1308) | 内部调用可使用更具体的类型。 CreateGameTag → System.Windows.Controls.Grid | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A125 | 提示 | CA1305 · 区域性 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 1540:17](../Views/DeviceParameters/PresetListPopup.xaml.cs#L1540) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A126 | 提示 | CA1305 · 区域性 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 1585:21](../Views/DeviceParameters/PresetListPopup.xaml.cs#L1585) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A127 | 提示 | CA1822 · 成员设计 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 1905:18](../Views/DeviceParameters/PresetListPopup.xaml.cs#L1905) | 成员没有访问实例状态。 PerformExportPreset | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A128 | 提示 | CA1305 · 区域性 | [Views/DeviceParameters/PresetListPopup.xaml.cs 丨 2057:20](../Views/DeviceParameters/PresetListPopup.xaml.cs#L2057) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A129 | 提示 | CA1822 · 成员设计 | [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 1880:18](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L1880) | 成员没有访问实例状态。 SendWheelRpmBaseMode | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A130 | 提示 | CA1822 · 成员设计 | [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 1905:18](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L1905) | 成员没有访问实例状态。 SendWheelRpmIndicator | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A131 | 提示 | CA1822 · 成员设计 | [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 1932:18](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L1932) | 成员没有访问实例状态。 SendWheelRpmMode | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A132 | 提示 | CA1822 · 成员设计 | [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 1962:18](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L1962) | 成员没有访问实例状态。 SendWheelButtonLightGlobal | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A133 | 提示 | CA1822 · 成员设计 | [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 2022:18](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L2022) | 成员没有访问实例状态。 SendWheelSleepAndPaddle | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A134 | 提示 | CA1310 · 字符串比较 | [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs 丨 2219:13](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs#L2219) | 字符串前后缀比较受当前区域影响。 string.StartsWith(string) | 标识采用 Ordinal。文件后缀和不区分大小写的键采用 OrdinalIgnoreCase。 |
| A135 | 提示 | CA1805 · 冗余初始化 | [Views/DeviceUserControl.xaml.cs 丨 37:31](../Views/DeviceUserControl.xaml.cs#L37) | 显式初始化为类型默认值。 _currentIndex | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A136 | 提示 | CA1001 · 资源归属 | [Views/GameUserControl.xaml.cs 丨 42:22](../Views/GameUserControl.xaml.cs#L42) | 类型持有可释放字段，未实现 IDisposable。 _loadGamesCts | 确认所有权，统一在退出或卸载时释放。已由窗口关闭钩子负责时记录生命周期，避免重复释放。 |
| A137 | 提示 | CA1805 · 冗余初始化 | [Views/GameUserControl.xaml.cs 丨 52:29](../Views/GameUserControl.xaml.cs#L52) | 显式初始化为类型默认值。 _isPinning | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A138 | 提示 | CA1805 · 冗余初始化 | [Views/GameUserControl.xaml.cs 丨 53:29](../Views/GameUserControl.xaml.cs#L53) | 显式初始化为类型默认值。 _isLoading | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A139 | 提示 | CA1805 · 冗余初始化 | [Views/GameUserControl.xaml.cs 丨 68:30](../Views/GameUserControl.xaml.cs#L68) | 显式初始化为类型默认值。 _packetCount | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A140 | 提示 | CA1805 · 冗余初始化 | [Views/GameUserControl.xaml.cs 丨 70:35](../Views/GameUserControl.xaml.cs#L70) | 显式初始化为类型默认值。 _isDraggingThumb | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A141 | 提示 | CA1822 · 成员设计 | [Views/GameUserControl.xaml.cs 丨 211:18](../Views/GameUserControl.xaml.cs#L211) | 成员没有访问实例状态。 SetDeviceCardState | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A142 | 提示 | CA1859 · 静态类型 | [Views/GameUserControl.xaml.cs 丨 266:37](../Views/GameUserControl.xaml.cs#L266) | 内部调用可使用更具体的类型。 BuildNoDeviceIcon → System.Windows.Controls.Viewbox | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A143 | 提示 | CA1305 · 区域性 | [Views/GameUserControl.xaml.cs 丨 556:51](../Views/GameUserControl.xaml.cs#L556) | 格式化或转换隐式使用进程区域。 ushort.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A144 | 提示 | CA1305 · 区域性 | [Views/GameUserControl.xaml.cs 丨 567:41](../Views/GameUserControl.xaml.cs#L567) | 格式化或转换隐式使用进程区域。 ushort.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A145 | 提示 | CA1822 · 成员设计 | [Views/GameUserControl.xaml.cs 丨 602:18](../Views/GameUserControl.xaml.cs#L602) | 成员没有访问实例状态。 ApplyTelemetrySupport | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A146 | 提示 | CA1001 · 资源归属 | [Views/HomeUserControl.xaml.cs 丨 34:22](../Views/HomeUserControl.xaml.cs#L34) | 类型持有可释放字段，未实现 IDisposable。 _loadGamesCts | 确认所有权，统一在退出或卸载时释放。已由窗口关闭钩子负责时记录生命周期，避免重复释放。 |
| A147 | 提示 | CA1805 · 冗余初始化 | [Views/HomeUserControl.xaml.cs 丨 67:31](../Views/HomeUserControl.xaml.cs#L67) | 显式初始化为类型默认值。 _currentSlide | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A148 | 提示 | CA1805 · 冗余初始化 | [Views/HomeUserControl.xaml.cs 丨 72:31](../Views/HomeUserControl.xaml.cs#L72) | 显式初始化为类型默认值。 _isAnimating | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A149 | 提示 | CA1805 · 冗余初始化 | [Views/HomeUserControl.xaml.cs 丨 79:29](../Views/HomeUserControl.xaml.cs#L79) | 显式初始化为类型默认值。 _isPinning | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A150 | 提示 | CA1805 · 冗余初始化 | [Views/HomeUserControl.xaml.cs 丨 93:38](../Views/HomeUserControl.xaml.cs#L93) | 显式初始化为类型默认值。 _temperatureValue | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A151 | 提示 | CA1805 · 冗余初始化 | [Views/HomeUserControl.xaml.cs 丨 114:35](../Views/HomeUserControl.xaml.cs#L114) | 显式初始化为类型默认值。 _steeringAngle | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A152 | 提示 | CA1805 · 冗余初始化 | [Views/HomeUserControl.xaml.cs 丨 119:33](../Views/HomeUserControl.xaml.cs#L119) | 显式初始化为类型默认值。 _clutchValue | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A153 | 提示 | CA1805 · 冗余初始化 | [Views/HomeUserControl.xaml.cs 丨 120:32](../Views/HomeUserControl.xaml.cs#L120) | 显式初始化为类型默认值。 _brakeValue | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A154 | 提示 | CA1805 · 冗余初始化 | [Views/HomeUserControl.xaml.cs 丨 121:35](../Views/HomeUserControl.xaml.cs#L121) | 显式初始化为类型默认值。 _throttleValue | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A155 | 提示 | CA1822 · 成员设计 | [Views/HomeUserControl.xaml.cs 丨 458:18](../Views/HomeUserControl.xaml.cs#L458) | 成员没有访问实例状态。 ApplyDeviceCardState | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A156 | 提示 | CA1305 · 区域性 | [Views/HomeUserControl.xaml.cs 丨 864:38](../Views/HomeUserControl.xaml.cs#L864) | 格式化或转换隐式使用进程区域。 double.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A157 | 提示 | CA1859 · 静态类型 | [Views/HomeUserControl.xaml.cs 丨 868:37](../Views/HomeUserControl.xaml.cs#L868) | 内部调用可使用更具体的类型。 BuildNoDeviceOverlay → System.Windows.Controls.Grid | 仅在不损害抽象且有可测收益时收窄类型，避免破坏接口。 |
| A158 | 提示 | CA1805 · 冗余初始化 | [Views/HomeUserControl.xaml.cs 丨 1308:35](../Views/HomeUserControl.xaml.cs#L1308) | 显式初始化为类型默认值。 _isDraggingThumb | 删除与默认值相同且无副作用的初始化，保留能表达协议含义的显式值。 |
| A159 | 提示 | CA1305 · 区域性 | [Views/HomeUserControl.xaml.cs 丨 1387:32](../Views/HomeUserControl.xaml.cs#L1387) | 格式化或转换隐式使用进程区域。 int.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A160 | 提示 | CA1822 · 成员设计 | [Views/HomeUserControl.xaml.cs 丨 1410:29](../Views/HomeUserControl.xaml.cs#L1410) | 成员没有访问实例状态。 GetTemperatureBlockColor | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A161 | 提示 | CA1305 · 区域性 | [Views/HomeUserControl.xaml.cs 丨 1507:34](../Views/HomeUserControl.xaml.cs#L1507) | 格式化或转换隐式使用进程区域。 double.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A162 | 提示 | CA1822 · 成员设计 | [Views/LoginPopup.xaml.cs 丨 192:18](../Views/LoginPopup.xaml.cs#L192) | 成员没有访问实例状态。 ResetPasswordBoxState | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A163 | 提示 | CA1822 · 成员设计 | [Views/LoginPopup.xaml.cs 丨 283:18](../Views/LoginPopup.xaml.cs#L283) | 成员没有访问实例状态。 ResetRegisterTextBox | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A164 | 提示 | CA1822 · 成员设计 | [Views/LoginPopup.xaml.cs 丨 408:18](../Views/LoginPopup.xaml.cs#L408) | 成员没有访问实例状态。 TogglePasswordVisibilityInner | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A165 | 提示 | CA1822 · 成员设计 | [Views/LoginPopup.xaml.cs 丨 521:18](../Views/LoginPopup.xaml.cs#L521) | 成员没有访问实例状态。 ShowTextError | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A166 | 提示 | CA1822 · 成员设计 | [Views/LoginPopup.xaml.cs 丨 533:18](../Views/LoginPopup.xaml.cs#L533) | 成员没有访问实例状态。 ShowPasswordError | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A167 | 提示 | CA1822 · 成员设计 | [Views/LoginPopup.xaml.cs 丨 646:18](../Views/LoginPopup.xaml.cs#L646) | 成员没有访问实例状态。 ShakeCheckBox | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A168 | 提示 | CA1845 · 字符串分配 | [Views/LoginPopup.xaml.cs 丨 720:117](../Views/LoginPopup.xaml.cs#L720) | 字符串截取后再拼接产生临时对象。 | 此处涉及登录令牌，直接移除敏感输出，不保留片段。 |
| A169 | 提示 | CA1822 · 成员设计 | [Views/LoginPopup.xaml.cs 丨 904:18](../Views/LoginPopup.xaml.cs#L904) | 成员没有访问实例状态。 StartCodeCountdown | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A170 | 提示 | CA1001 · 资源归属 | [Views/SettingsUserControl.xaml.cs 丨 69:22](../Views/SettingsUserControl.xaml.cs#L69) | 类型持有可释放字段，未实现 IDisposable。 _firmwareUpdateCts, _updateCts | 确认所有权，统一在退出或卸载时释放。已由窗口关闭钩子负责时记录生命周期，避免重复释放。 |
| A171 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 175:28](../Views/SettingsUserControl.xaml.cs#L175) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A172 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 281:20](../Views/SettingsUserControl.xaml.cs#L281) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A173 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 295:20](../Views/SettingsUserControl.xaml.cs#L295) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A174 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 645:37](../Views/SettingsUserControl.xaml.cs#L645) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A175 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 733:33](../Views/SettingsUserControl.xaml.cs#L733) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A176 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 746:29](../Views/SettingsUserControl.xaml.cs#L746) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A177 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 832:50](../Views/SettingsUserControl.xaml.cs#L832) | 格式化或转换隐式使用进程区域。 DateTime.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A178 | 提示 | CA1822 · 成员设计 | [Views/SettingsUserControl.xaml.cs 丨 894:18](../Views/SettingsUserControl.xaml.cs#L894) | 成员没有访问实例状态。 GetAutoStartSetting | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A179 | 提示 | CA1822 · 成员设计 | [Views/SettingsUserControl.xaml.cs 丨 917:18](../Views/SettingsUserControl.xaml.cs#L917) | 成员没有访问实例状态。 SetAutoStartSetting | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A180 | 提示 | CA1822 · 成员设计 | [Views/SettingsUserControl.xaml.cs 丨 953:20](../Views/SettingsUserControl.xaml.cs#L953) | 成员没有访问实例状态。 GetLanguageSetting | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A181 | 提示 | CA1822 · 成员设计 | [Views/SettingsUserControl.xaml.cs 丨 958:18](../Views/SettingsUserControl.xaml.cs#L958) | 成员没有访问实例状态。 SetLanguageSetting | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A182 | 提示 | CA1822 · 成员设计 | [Views/SettingsUserControl.xaml.cs 丨 964:20](../Views/SettingsUserControl.xaml.cs#L964) | 成员没有访问实例状态。 GetAssemblyVersion | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A183 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 974:38](../Views/SettingsUserControl.xaml.cs#L974) | 格式化或转换隐式使用进程区域。 DateTime.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A184 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 1391:62](../Views/SettingsUserControl.xaml.cs#L1391) | 格式化或转换隐式使用进程区域。 int.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A185 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 1880:23](../Views/SettingsUserControl.xaml.cs#L1880) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A186 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 2103:23](../Views/SettingsUserControl.xaml.cs#L2103) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A187 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 2180:34](../Views/SettingsUserControl.xaml.cs#L2180) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A188 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 2192:29](../Views/SettingsUserControl.xaml.cs#L2192) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A189 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 2391:34](../Views/SettingsUserControl.xaml.cs#L2391) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A190 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 2417:39](../Views/SettingsUserControl.xaml.cs#L2417) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A191 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 2453:43](../Views/SettingsUserControl.xaml.cs#L2453) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A192 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 2455:43](../Views/SettingsUserControl.xaml.cs#L2455) | 格式化或转换隐式使用进程区域。 string.Format(string, object, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A193 | 提示 | CA1305 · 区域性 | [Views/SettingsUserControl.xaml.cs 丨 2461:35](../Views/SettingsUserControl.xaml.cs#L2461) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A194 | 提示 | CA1707 · 命名约定 | [installer/HITAPEX.Setup/App.xaml.cs 丨 1:1](../installer/HITAPEX.Setup/App.xaml.cs#L1)<br>[installer/HITAPEX.Setup/HITAPEX.Setup.csproj 丨 10](../installer/HITAPEX.Setup/HITAPEX.Setup.csproj#L10) | 公开名称包含下划线。HITAPEX_Setup | 按项目命名约定统一。若对应原生枚举或发布文件约定，保留兼容名并注明例外。 |
| A195 | 提示 | CA1305 · 区域性 | [installer/HITAPEX.Setup/App.xaml.cs 丨 169:17](../installer/HITAPEX.Setup/App.xaml.cs#L169) | 格式化或转换隐式使用进程区域。 string.Format(string, object) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A196 | 提示 | CA1863 · 格式化 | [installer/HITAPEX.Setup/App.xaml.cs 丨 169:31](../installer/HITAPEX.Setup/App.xaml.cs#L169) | 格式字符串可能被反复解析。 | 高频时按语言缓存 CompositeFormat，低频错误路径可保留。 |
| A197 | 提示 | CA1305 · 区域性 | [installer/HITAPEX.Setup/Services/LocalizationService.cs 丨 112:45](../installer/HITAPEX.Setup/Services/LocalizationService.cs#L112) | 格式化或转换隐式使用进程区域。 string.Format(string, params object[]) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A198 | 提示 | CA1305 · 区域性 | [installer/HITAPEX.Setup/Services/SilentUpdateProgress.cs 丨 24:45](../installer/HITAPEX.Setup/Services/SilentUpdateProgress.cs#L24) | 格式化或转换隐式使用进程区域。 int.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A199 | 提示 | CA1822 · 成员设计 | [installer/HITAPEX.Setup/Views/WelcomePage.xaml.cs 丨 84:18](../installer/HITAPEX.Setup/Views/WelcomePage.xaml.cs#L84) | 成员没有访问实例状态。 ShakeCheckBox | 仅对不依赖绑定、反射及实例委托的辅助方法改用 static。 |
| A200 | 提示 | CA1707 · 命名约定 | [installer/HITAPEX.Uninstaller/Program.cs 丨 1:1](../installer/HITAPEX.Uninstaller/Program.cs#L1)<br>[installer/HITAPEX.Uninstaller/HITAPEX.Uninstaller.csproj 丨 9](../installer/HITAPEX.Uninstaller/HITAPEX.Uninstaller.csproj#L9) | 公开名称包含下划线。HITAPEX_Uninstaller | 按项目命名约定统一。若对应原生枚举或发布文件约定，保留兼容名并注明例外。 |
| A201 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/Program.cs 丨 140:13](../installer/HITAPEX.Uninstaller/Program.cs#L140) | 忽略原生函数的返回值。 MessageBoxW | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A202 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 98:9](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L98) | 忽略原生函数的返回值。 ReleaseDC | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A203 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 173:9](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L173) | 忽略原生函数的返回值。 MessageBoxW | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A204 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 443:17](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L443) | 忽略原生函数的返回值。 SetTextColor | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A205 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 444:17](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L444) | 忽略原生函数的返回值。 SetBkMode | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A206 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 446:17](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L446) | 忽略原生函数的返回值。 DrawTextW | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A207 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 551:17](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L551) | 忽略原生函数的返回值。 SetTextColor | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A208 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 552:17](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L552) | 忽略原生函数的返回值。 SetBkMode | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A209 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 554:17](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L554) | 忽略原生函数的返回值。 DrawTextW | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A210 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 581:13](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L581) | 忽略原生函数的返回值。 SetTextColor | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A211 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 582:13](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L582) | 忽略原生函数的返回值。 SetBkMode | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A212 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 587:13](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L587) | 忽略原生函数的返回值。 DrawTextW | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A213 | 提示 | CA1806 · 返回值 | [installer/HITAPEX.Uninstaller/UninstallDialog.cs 丨 602:13](../installer/HITAPEX.Uninstaller/UninstallDialog.cs#L602) | 忽略原生函数的返回值。 FillRect | 核对 Win32 返回约定，失败时记录并恢复资源。仅在确认无需原值后显式丢弃。 |
| A214 | 提示 | CA1305 · 区域性 | [installer/Installer.Core/BackupManager.cs 丨 50:21](../installer/Installer.Core/BackupManager.cs#L50) | 格式化或转换隐式使用进程区域。 DateTime.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A215 | 提示 | CA1305 · 区域性 | [installer/Installer.Core/PathValidator.cs 丨 72:76](../installer/Installer.Core/PathValidator.cs#L72) | 格式化或转换隐式使用进程区域。 long.ToString() | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |
| A216 | 提示 | CA1305 · 区域性 | [installer/Installer.Core/RegistryHelper.cs 丨 31:37](../installer/Installer.Core/RegistryHelper.cs#L31) | 格式化或转换隐式使用进程区域。 DateTime.ToString(string) | 协议、ID 和持久化使用 InvariantCulture，界面显式使用目标语言的 CultureInfo。 |

## 文件覆盖清单

按仓库相对路径排序，列示物理行数和 SHA-256 前 12 位。每个路径和原始文件内容均与检查结束时的工作区逐字节核对。清单摘要为 e0b167f335f4021196bdb9d7bc96f0b162c436b4209473efa70c8eb3df08734c。

| 文件 | 行数 | 内容摘要 |
|---|---:|---|
| [App.xaml](../App.xaml) | 72 | 81a2c41bf3c8 |
| [App.xaml.cs](../App.xaml.cs) | 337 | 2440b4e85ab9 |
| [AssemblyInfo.cs](../AssemblyInfo.cs) | 10 | 3fac2af92385 |
| [Assets/Presets/123.json](../Assets/Presets/123.json) | 49 | efbc27da63bb |
| [Assets/Presets/1234.json](../Assets/Presets/1234.json) | 66 | 12ae8c5851e1 |
| [Assets/Presets/123456.json](../Assets/Presets/123456.json) | 46 | ccd51681f862 |
| [Assets/Presets/21212121212121121.json](../Assets/Presets/21212121212121121.json) | 186 | 72616ffc6ee9 |
| [Assets/Presets/GT3 Sprint V1.2.json](../Assets/Presets/GT3%20Sprint%20V1.2.json) | 46 | 6b74f0912839 |
| [Assets/Presets/ah1212121212121121.json](../Assets/Presets/ah1212121212121121.json) | 186 | 72616ffc6ee9 |
| [Assets/Presets/ah121212121212121.json](../Assets/Presets/ah121212121212121.json) | 186 | 72616ffc6ee9 |
| [Assets/Presets/ah121212121212121121.json](../Assets/Presets/ah121212121212121121.json) | 9 | 32c2b871eace |
| [Assets/Presets/ah121212121221121.json](../Assets/Presets/ah121212121221121.json) | 186 | 72616ffc6ee9 |
| [Assets/Presets/aharnsfntmetmkuasdas.json](../Assets/Presets/aharnsfntmetmkuasdas.json) | 156 | 7e56788afbdb |
| [Assets/Presets/asdaf.json](../Assets/Presets/asdaf.json) | 48 | 857a3f793dd9 |
| [Assets/Presets/asdafafghbf.json](../Assets/Presets/asdafafghbf.json) | 53 | 9675aa1bb6f6 |
| [Assets/Presets/nghng.json](../Assets/Presets/nghng.json) | 59 | 068eb12bbce3 |
| [Assets/Presets/official_presets.json](../Assets/Presets/official_presets.json) | 1584 | bfb7516f72b9 |
| [Assets/Presets/sAf.json](../Assets/Presets/sAf.json) | 186 | 54a6557984d6 |
| [Assets/Presets/sdgfggd.json](../Assets/Presets/sdgfggd.json) | 156 | c62f8907fb7e |
| [Assets/TelemetryConfigs/DiRT4/hardware_settings_config.xml](../Assets/TelemetryConfigs/DiRT4/hardware_settings_config.xml) | 67 | 4da6dd47b9f0 |
| [Assets/TelemetryConfigs/DiRTRally2/hardware_settings_config.xml](../Assets/TelemetryConfigs/DiRTRally2/hardware_settings_config.xml) | 67 | a3e6bbbf5071 |
| [Assets/TelemetryConfigs/eawrc/config.json](../Assets/TelemetryConfigs/eawrc/config.json) | 112 | 5d23bfc1acb1 |
| [Assets/TelemetryConfigs/eawrc/custom1.json](../Assets/TelemetryConfigs/eawrc/custom1.json) | 78 | 7ba9fc4e3ccf |
| [Assets/TelemetryConfigs/eawrc/wrc_cwyx.json](../Assets/TelemetryConfigs/eawrc/wrc_cwyx.json) | 107 | 89512d9f0657 |
| [Controls/ModalDialog.xaml](../Controls/ModalDialog.xaml) | 121 | d89751a3d8b2 |
| [Controls/ModalDialog.xaml.cs](../Controls/ModalDialog.xaml.cs) | 306 | a9e35cbe31a8 |
| [Controls/PortStepperControl.xaml](../Controls/PortStepperControl.xaml) | 73 | 93d60ae6296f |
| [Controls/PortStepperControl.xaml.cs](../Controls/PortStepperControl.xaml.cs) | 43 | 3569fb97c9fe |
| [Controls/SkipInkTextBlock.cs](../Controls/SkipInkTextBlock.cs) | 278 | 8031ad709024 |
| [HITAPEX.csproj](../HITAPEX.csproj) | 100 | 99b6dc4c791b |
| [HITAPEX.sln](../HITAPEX.sln) | 86 | e4a170041f82 |
| [Helpers/FontExtension.cs](../Helpers/FontExtension.cs) | 78 | 52c7f800576b |
| [Helpers/LocExtension.cs](../Helpers/LocExtension.cs) | 102 | 084a8849e72b |
| [Helpers/LocFontSizeExtension.cs](../Helpers/LocFontSizeExtension.cs) | 128 | 3cb9360d5448 |
| [Helpers/LocThicknessExtension.cs](../Helpers/LocThicknessExtension.cs) | 139 | d5a699db222e |
| [Helpers/MarqueeBehavior.cs](../Helpers/MarqueeBehavior.cs) | 185 | 4a8f47c2dd72 |
| [Helpers/NavSpacingExtension.cs](../Helpers/NavSpacingExtension.cs) | 76 | aad53cd2ff99 |
| [Helpers/TrayIcon.cs](../Helpers/TrayIcon.cs) | 473 | dc5a6f542d4b |
| [Helpers/UiPreloader.cs](../Helpers/UiPreloader.cs) | 44 | 93f269dfbe4e |
| [MainWindow.xaml](../MainWindow.xaml) | 488 | 3b68eb947467 |
| [MainWindow.xaml.cs](../MainWindow.xaml.cs) | 1033 | fa5a564bb191 |
| [Models/BannerItem.cs](../Models/BannerItem.cs) | 13 | e175ea6176b9 |
| [Models/ClientInstallerInfo.cs](../Models/ClientInstallerInfo.cs) | 153 | 034110a25f53 |
| [Models/DeviceParameters.cs](../Models/DeviceParameters.cs) | 255 | 95b440c01635 |
| [Models/FirmwareVersionInfo.cs](../Models/FirmwareVersionInfo.cs) | 251 | 8e2bf99776e6 |
| [Models/GameItem.cs](../Models/GameItem.cs) | 116 | f0cde7de582b |
| [Models/GameListConfig.cs](../Models/GameListConfig.cs) | 444 | d5425bfd6696 |
| [Models/RunningGameInfo.cs](../Models/RunningGameInfo.cs) | 9 | f4ca7c8653fb |
| [Models/Usb/BaseFfbCurveResponse.cs](../Models/Usb/BaseFfbCurveResponse.cs) | 14 | 1083df52f60f |
| [Models/Usb/BaseParametersResponse.cs](../Models/Usb/BaseParametersResponse.cs) | 84 | 395312411c98 |
| [Models/Usb/BasePresetSnapshot.cs](../Models/Usb/BasePresetSnapshot.cs) | 231 | 61d1088afa37 |
| [Models/Usb/DeviceConnectionState.cs](../Models/Usb/DeviceConnectionState.cs) | 20 | 728ee441975f |
| [Models/Usb/DeviceDescriptor.cs](../Models/Usb/DeviceDescriptor.cs) | 34 | a07cf91c7c14 |
| [Models/Usb/DeviceEventType.cs](../Models/Usb/DeviceEventType.cs) | 34 | 6070af37283b |
| [Models/Usb/DeviceInfoResponse.cs](../Models/Usb/DeviceInfoResponse.cs) | 80 | c1e0db482499 |
| [Models/Usb/DeviceRegistry.cs](../Models/Usb/DeviceRegistry.cs) | 94 | 8f41cd9d8115 |
| [Models/Usb/DeviceType.cs](../Models/Usb/DeviceType.cs) | 22 | 7319909c2492 |
| [Models/Usb/HidBaseData.cs](../Models/Usb/HidBaseData.cs) | 71 | b7c3489c5c44 |
| [Models/Usb/HidPedalData.cs](../Models/Usb/HidPedalData.cs) | 71 | d664c99e5059 |
| [Models/Usb/HidWheelData.cs](../Models/Usb/HidWheelData.cs) | 70 | 9f03a56e79e8 |
| [Models/Usb/PedalParametersResponse.cs](../Models/Usb/PedalParametersResponse.cs) | 81 | b79f893f05d0 |
| [Models/Usb/PedalPresetSnapshot.cs](../Models/Usb/PedalPresetSnapshot.cs) | 266 | 2bc285b219ae |
| [Models/Usb/PresetNameResponse.cs](../Models/Usb/PresetNameResponse.cs) | 45 | 6a458621782a |
| [Models/Usb/UsbDeviceInfo.cs](../Models/Usb/UsbDeviceInfo.cs) | 61 | 3b97667240fc |
| [Models/Usb/VidPidPair.cs](../Models/Usb/VidPidPair.cs) | 10 | c142fc4c85a5 |
| [Models/Usb/WheelButtonLightGlobalResponse.cs](../Models/Usb/WheelButtonLightGlobalResponse.cs) | 20 | 32b9b2faab25 |
| [Models/Usb/WheelButtonLightResponse.cs](../Models/Usb/WheelButtonLightResponse.cs) | 32 | 8bb0a00b2e69 |
| [Models/Usb/WheelPresetSnapshot.cs](../Models/Usb/WheelPresetSnapshot.cs) | 281 | a51457eb8f8a |
| [Models/Usb/WheelRpmBaseModeResponse.cs](../Models/Usb/WheelRpmBaseModeResponse.cs) | 21 | 698b2d49e1a8 |
| [Models/Usb/WheelRpmIndicatorResponse.cs](../Models/Usb/WheelRpmIndicatorResponse.cs) | 21 | 051193597d06 |
| [Models/Usb/WheelRpmModeResponse.cs](../Models/Usb/WheelRpmModeResponse.cs) | 32 | d9516da32390 |
| [Models/Usb/WheelSleepAndPaddleResponse.cs](../Models/Usb/WheelSleepAndPaddleResponse.cs) | 20 | 2a4ff8937698 |
| [Models/UserGameData.cs](../Models/UserGameData.cs) | 41 | b3224e07f57e |
| [Properties/PublishProfiles/FolderProfile.pubxml](../Properties/PublishProfiles/FolderProfile.pubxml) | 16 | aefb7d4b9bfd |
| [Properties/PublishProfiles/FolderProfile1.pubxml](../Properties/PublishProfiles/FolderProfile1.pubxml) | 16 | 4bf98259c7cf |
| [Properties/Settings.Designer.cs](../Properties/Settings.Designer.cs) | 133 | bf8fc5b932be |
| [Properties/Settings.settings](../Properties/Settings.settings) | 33 | a066137ab63a |
| [Resources/FAQ/faq.en-US.json](../Resources/FAQ/faq.en-US.json) | 26 | bf1dceaa1f03 |
| [Resources/FAQ/faq.zh-CN.json](../Resources/FAQ/faq.zh-CN.json) | 26 | b9e8960fcc46 |
| [Resources/Locales/en-US.json](../Resources/Locales/en-US.json) | 744 | 49ea977b5a09 |
| [Resources/Locales/zh-CN.json](../Resources/Locales/zh-CN.json) | 745 | 2b7a11168f38 |
| [Services/Data/Api/ApiClient.cs](../Services/Data/Api/ApiClient.cs) | 574 | 8cb62861dada |
| [Services/Data/Api/ApiEnvironment.cs](../Services/Data/Api/ApiEnvironment.cs) | 55 | f71c357ffc65 |
| [Services/Data/Api/BannerApiService.cs](../Services/Data/Api/BannerApiService.cs) | 48 | c37fda3d8a07 |
| [Services/Data/Api/ClientInstallerApiService.cs](../Services/Data/Api/ClientInstallerApiService.cs) | 303 | 1db57205f4aa |
| [Services/Data/Api/DevicePresetApiService.cs](../Services/Data/Api/DevicePresetApiService.cs) | 437 | 873b8ea2eb8b |
| [Services/Data/Api/FirmwareApiService.cs](../Services/Data/Api/FirmwareApiService.cs) | 269 | f417a570452c |
| [Services/Data/Api/UserApiService.cs](../Services/Data/Api/UserApiService.cs) | 470 | 32abd29ea7fa |
| [Services/Data/Cache/LocalGameCacheService.cs](../Services/Data/Cache/LocalGameCacheService.cs) | 51 | e141c1c112dd |
| [Services/Data/GameDataService.cs](../Services/Data/GameDataService.cs) | 281 | b1fc4104ddf1 |
| [Services/Data/Models/ApiResponses.cs](../Services/Data/Models/ApiResponses.cs) | 51 | a0eca48d7278 |
| [Services/DevicePresetNameRefreshService.cs](../Services/DevicePresetNameRefreshService.cs) | 41 | 5e44672aa5ef |
| [Services/DevicePresetStateService.cs](../Services/DevicePresetStateService.cs) | 167 | 058748cc8b3a |
| [Services/FaqService.cs](../Services/FaqService.cs) | 51 | c93b0d5bf544 |
| [Services/GameLauncher.cs](../Services/GameLauncher.cs) | 96 | 0db66693ec18 |
| [Services/GameProcessMonitor.cs](../Services/GameProcessMonitor.cs) | 400 | c174d5258eac |
| [Services/GameProcessRegistry.cs](../Services/GameProcessRegistry.cs) | 108 | d8a1a8a95d2f |
| [Services/LocalizationService.cs](../Services/LocalizationService.cs) | 168 | 62da94b13228 |
| [Services/PasswordHasher.cs](../Services/PasswordHasher.cs) | 20 | 9688c7831b6c |
| [Services/PresetApplyService.cs](../Services/PresetApplyService.cs) | 311 | 8477c515d434 |
| [Services/PresetEncryptor.cs](../Services/PresetEncryptor.cs) | 98 | c98bb0cc74db |
| [Services/PresetService.cs](../Services/PresetService.cs) | 530 | 80d2d20e820b |
| [Services/SteamInstallService.cs](../Services/SteamInstallService.cs) | 211 | d62dcae7e017 |
| [Services/TelemetryAPI.cs](../Services/TelemetryAPI.cs) | 422 | a7dea375853d |
| [Services/TelemetryAutoStartService.cs](../Services/TelemetryAutoStartService.cs) | 159 | 73eccb135ed7 |
| [Services/TelemetryConfigService.cs](../Services/TelemetryConfigService.cs) | 708 | 218b75699ce7 |
| [Services/TelemetryPacketBuilder.cs](../Services/TelemetryPacketBuilder.cs) | 396 | 6f20a636e2b0 |
| [Services/TelemetryService.cs](../Services/TelemetryService.cs) | 980 | 71448f59564d |
| [Services/TelemetrySupportService.cs](../Services/TelemetrySupportService.cs) | 131 | ef16dd6d9b38 |
| [Services/TelemetryUdpSettingsService.cs](../Services/TelemetryUdpSettingsService.cs) | 136 | 43be5da55740 |
| [Services/Usb/DeviceLogger.cs](../Services/Usb/DeviceLogger.cs) | 31 | e27b9c88c45d |
| [Services/Usb/DeviceProtocolService.cs](../Services/Usb/DeviceProtocolService.cs) | 1324 | 0eaf73a2afaf |
| [Services/Usb/DeviceSerialChannel.cs](../Services/Usb/DeviceSerialChannel.cs) | 356 | b8a3c8de73af |
| [Services/Usb/FirmwareUpdateService.cs](../Services/Usb/FirmwareUpdateService.cs) | 907 | fa9cd66d1e65 |
| [Services/Usb/HidNative.cs](../Services/Usb/HidNative.cs) | 152 | 6a4d69f859b3 |
| [Services/Usb/HidService.cs](../Services/Usb/HidService.cs) | 521 | ed94d8d68ef2 |
| [Services/Usb/IHidService.cs](../Services/Usb/IHidService.cs) | 36 | 1888f8618da8 |
| [Services/Usb/IUsbSerialManager.cs](../Services/Usb/IUsbSerialManager.cs) | 67 | df1590604555 |
| [Services/Usb/UsbDeviceDiscovery.cs](../Services/Usb/UsbDeviceDiscovery.cs) | 350 | 03ff5006894f |
| [Services/Usb/UsbSerialManager.cs](../Services/Usb/UsbSerialManager.cs) | 374 | 708620d6da01 |
| [SplashWindow.xaml](../SplashWindow.xaml) | 63 | 9733389c105e |
| [SplashWindow.xaml.cs](../SplashWindow.xaml.cs) | 91 | 67555283c382 |
| [ViewModels/MainWindowViewModel.cs](../ViewModels/MainWindowViewModel.cs) | 180 | 482285c0c260 |
| [ViewModels/NavigationItem.cs](../ViewModels/NavigationItem.cs) | 92 | 19a216e47312 |
| [ViewModels/RelayCommand.cs](../ViewModels/RelayCommand.cs) | 77 | 5be377a9120f |
| [ViewModels/ViewModelBase.cs](../ViewModels/ViewModelBase.cs) | 52 | 6abb014f861b |
| [Views/AgreementDialogWindow.xaml](../Views/AgreementDialogWindow.xaml) | 172 | baa8c1e99e1a |
| [Views/AgreementDialogWindow.xaml.cs](../Views/AgreementDialogWindow.xaml.cs) | 132 | bbc4c8f29830 |
| [Views/DeviceParameters/BaseParameterControl.xaml](../Views/DeviceParameters/BaseParameterControl.xaml) | 2301 | acc60df8468a |
| [Views/DeviceParameters/BaseParameterControl.xaml.cs](../Views/DeviceParameters/BaseParameterControl.xaml.cs) | 2776 | bed22f3bf287 |
| [Views/DeviceParameters/ButtonSettingsPopup.xaml](../Views/DeviceParameters/ButtonSettingsPopup.xaml) | 829 | 4d9c5e03dd7a |
| [Views/DeviceParameters/ButtonSettingsPopup.xaml.cs](../Views/DeviceParameters/ButtonSettingsPopup.xaml.cs) | 507 | f3a244b50b43 |
| [Views/DeviceParameters/CalibrationDialog.xaml](../Views/DeviceParameters/CalibrationDialog.xaml) | 409 | 36b0c4dee143 |
| [Views/DeviceParameters/CalibrationDialog.xaml.cs](../Views/DeviceParameters/CalibrationDialog.xaml.cs) | 289 | 68cbc41a32d7 |
| [Views/DeviceParameters/EditPresetPopup.xaml](../Views/DeviceParameters/EditPresetPopup.xaml) | 518 | 000a491fc98c |
| [Views/DeviceParameters/EditPresetPopup.xaml.cs](../Views/DeviceParameters/EditPresetPopup.xaml.cs) | 715 | 04f3b572154f |
| [Views/DeviceParameters/FfbCurvePopup.xaml](../Views/DeviceParameters/FfbCurvePopup.xaml) | 393 | 1bbcfef8c9ed |
| [Views/DeviceParameters/FfbCurvePopup.xaml.cs](../Views/DeviceParameters/FfbCurvePopup.xaml.cs) | 662 | e4d54704af74 |
| [Views/DeviceParameters/PedalParameterControl.xaml](../Views/DeviceParameters/PedalParameterControl.xaml) | 1740 | 4484f5d55b4e |
| [Views/DeviceParameters/PedalParameterControl.xaml.cs](../Views/DeviceParameters/PedalParameterControl.xaml.cs) | 2705 | f5b2f0bab71e |
| [Views/DeviceParameters/PresetListPopup.xaml](../Views/DeviceParameters/PresetListPopup.xaml) | 770 | 39f40e78456e |
| [Views/DeviceParameters/PresetListPopup.xaml.cs](../Views/DeviceParameters/PresetListPopup.xaml.cs) | 2325 | 4254880d0653 |
| [Views/DeviceParameters/RpmSettingsPopup.xaml](../Views/DeviceParameters/RpmSettingsPopup.xaml) | 1667 | f2c3ac87ac4e |
| [Views/DeviceParameters/RpmSettingsPopup.xaml.cs](../Views/DeviceParameters/RpmSettingsPopup.xaml.cs) | 789 | 36e3f77fe760 |
| [Views/DeviceParameters/SteeringWheelParameterControl.xaml](../Views/DeviceParameters/SteeringWheelParameterControl.xaml) | 1902 | d9af5ab4a245 |
| [Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs](../Views/DeviceParameters/SteeringWheelParameterControl.xaml.cs) | 3166 | 98519c93fa92 |
| [Views/DeviceUserControl.xaml](../Views/DeviceUserControl.xaml) | 196 | 2eac69320b16 |
| [Views/DeviceUserControl.xaml.cs](../Views/DeviceUserControl.xaml.cs) | 592 | 74257af9dc55 |
| [Views/GameUserControl.xaml](../Views/GameUserControl.xaml) | 1577 | 02d65cf38c93 |
| [Views/GameUserControl.xaml.cs](../Views/GameUserControl.xaml.cs) | 2030 | b65b3c5027c3 |
| [Views/HelpUserControl.xaml](../Views/HelpUserControl.xaml) | 301 | 52ff55472f47 |
| [Views/HelpUserControl.xaml.cs](../Views/HelpUserControl.xaml.cs) | 120 | 8b7b75c5521a |
| [Views/HomeUserControl.xaml](../Views/HomeUserControl.xaml) | 889 | 2dceb31d340f |
| [Views/HomeUserControl.xaml.cs](../Views/HomeUserControl.xaml.cs) | 2009 | 407d0af54f98 |
| [Views/LoginPopup.xaml](../Views/LoginPopup.xaml) | 1753 | c11739dd5a95 |
| [Views/LoginPopup.xaml.cs](../Views/LoginPopup.xaml.cs) | 1619 | 1a8ac44d8a62 |
| [Views/SettingsUserControl.xaml](../Views/SettingsUserControl.xaml) | 1769 | 46c2fd6d2ed2 |
| [Views/SettingsUserControl.xaml.cs](../Views/SettingsUserControl.xaml.cs) | 2666 | ae3e0390cbe5 |
| [app.manifest](../app.manifest) | 82 | 8fce23e32a05 |
| [docs/WRC系列/InstallWrc10.bat](../docs/WRC%E7%B3%BB%E5%88%97/InstallWrc10.bat) | 42 | efd6cf671c1b |
| [docs/WRC系列/InstallWrc23.bat](../docs/WRC%E7%B3%BB%E5%88%97/InstallWrc23.bat) | 57 | da60d1c5df11 |
| [installer/HITAPEX.Setup/App.xaml](../installer/HITAPEX.Setup/App.xaml) | 12 | 9a8aaea1614c |
| [installer/HITAPEX.Setup/App.xaml.cs](../installer/HITAPEX.Setup/App.xaml.cs) | 177 | 3188de02ddba |
| [installer/HITAPEX.Setup/Controls/ModalDialog.xaml](../installer/HITAPEX.Setup/Controls/ModalDialog.xaml) | 121 | c90111c74421 |
| [installer/HITAPEX.Setup/Controls/ModalDialog.xaml.cs](../installer/HITAPEX.Setup/Controls/ModalDialog.xaml.cs) | 209 | 069b1dd82b5a |
| [installer/HITAPEX.Setup/HITAPEX.Setup.csproj](../installer/HITAPEX.Setup/HITAPEX.Setup.csproj) | 60 | 473c95c6793b |
| [installer/HITAPEX.Setup/Helpers/FontExtension.cs](../installer/HITAPEX.Setup/Helpers/FontExtension.cs) | 44 | c7f6a30f67c3 |
| [installer/HITAPEX.Setup/Helpers/LocExtension.cs](../installer/HITAPEX.Setup/Helpers/LocExtension.cs) | 53 | 523b96599725 |
| [installer/HITAPEX.Setup/MainWindow.xaml](../installer/HITAPEX.Setup/MainWindow.xaml) | 58 | 3cff1220e496 |
| [installer/HITAPEX.Setup/MainWindow.xaml.cs](../installer/HITAPEX.Setup/MainWindow.xaml.cs) | 939 | fbeb8bdb186a |
| [installer/HITAPEX.Setup/Models/InstallContext.cs](../installer/HITAPEX.Setup/Models/InstallContext.cs) | 115 | b229a76d971d |
| [installer/HITAPEX.Setup/Services/LocalizationService.cs](../installer/HITAPEX.Setup/Services/LocalizationService.cs) | 155 | 97176c75dbc2 |
| [installer/HITAPEX.Setup/Services/SilentUpdateProgress.cs](../installer/HITAPEX.Setup/Services/SilentUpdateProgress.cs) | 54 | b08c0c0661ca |
| [installer/HITAPEX.Setup/Styles/WizardTheme.xaml](../installer/HITAPEX.Setup/Styles/WizardTheme.xaml) | 203 | 694479d1ace4 |
| [installer/HITAPEX.Setup/Views/AgreementDialogWindow.xaml](../installer/HITAPEX.Setup/Views/AgreementDialogWindow.xaml) | 166 | 4093c4b6c437 |
| [installer/HITAPEX.Setup/Views/AgreementDialogWindow.xaml.cs](../installer/HITAPEX.Setup/Views/AgreementDialogWindow.xaml.cs) | 132 | 1fc12b29035c |
| [installer/HITAPEX.Setup/Views/CompletePage.xaml](../installer/HITAPEX.Setup/Views/CompletePage.xaml) | 25 | e9aea7d08acf |
| [installer/HITAPEX.Setup/Views/CompletePage.xaml.cs](../installer/HITAPEX.Setup/Views/CompletePage.xaml.cs) | 30 | 56801c893cde |
| [installer/HITAPEX.Setup/Views/CustomizePanelWindow.xaml](../installer/HITAPEX.Setup/Views/CustomizePanelWindow.xaml) | 122 | 9c5d3b362e4e |
| [installer/HITAPEX.Setup/Views/CustomizePanelWindow.xaml.cs](../installer/HITAPEX.Setup/Views/CustomizePanelWindow.xaml.cs) | 157 | bea3004c616f |
| [installer/HITAPEX.Setup/Views/IWizardPage.cs](../installer/HITAPEX.Setup/Views/IWizardPage.cs) | 16 | 7389eaa99a88 |
| [installer/HITAPEX.Setup/Views/ProgressPage.xaml](../installer/HITAPEX.Setup/Views/ProgressPage.xaml) | 64 | 7de0284137dc |
| [installer/HITAPEX.Setup/Views/ProgressPage.xaml.cs](../installer/HITAPEX.Setup/Views/ProgressPage.xaml.cs) | 238 | d72bb8fd0668 |
| [installer/HITAPEX.Setup/Views/SilentProgressWindow.xaml](../installer/HITAPEX.Setup/Views/SilentProgressWindow.xaml) | 24 | c4136dea3759 |
| [installer/HITAPEX.Setup/Views/SilentProgressWindow.xaml.cs](../installer/HITAPEX.Setup/Views/SilentProgressWindow.xaml.cs) | 54 | 66fc3fc4204e |
| [installer/HITAPEX.Setup/Views/WelcomePage.xaml](../installer/HITAPEX.Setup/Views/WelcomePage.xaml) | 96 | 0b3cb50cf3e9 |
| [installer/HITAPEX.Setup/Views/WelcomePage.xaml.cs](../installer/HITAPEX.Setup/Views/WelcomePage.xaml.cs) | 129 | 27434fd6c253 |
| [installer/HITAPEX.Setup/app.manifest](../installer/HITAPEX.Setup/app.manifest) | 28 | dc81d4dc9208 |
| [installer/HITAPEX.Uninstaller/HITAPEX.Uninstaller.csproj](../installer/HITAPEX.Uninstaller/HITAPEX.Uninstaller.csproj) | 29 | c50fec31f6df |
| [installer/HITAPEX.Uninstaller/Program.cs](../installer/HITAPEX.Uninstaller/Program.cs) | 171 | 9ae3c8a6a64f |
| [installer/HITAPEX.Uninstaller/UninstallDialog.cs](../installer/HITAPEX.Uninstaller/UninstallDialog.cs) | 872 | 119db6481c8f |
| [installer/HITAPEX.Uninstaller/app.manifest](../installer/HITAPEX.Uninstaller/app.manifest) | 28 | b160c3a67bfe |
| [installer/Installer.Core/BackupManager.cs](../installer/Installer.Core/BackupManager.cs) | 172 | 182ca5d0926b |
| [installer/Installer.Core/FileInstaller.cs](../installer/Installer.Core/FileInstaller.cs) | 229 | e90c53dde767 |
| [installer/Installer.Core/Installer.Core.csproj](../installer/Installer.Core/Installer.Core.csproj) | 11 | 0ff3b494da1d |
| [installer/Installer.Core/Models/InstallOptions.cs](../installer/Installer.Core/Models/InstallOptions.cs) | 18 | 3996bc33e9ef |
| [installer/Installer.Core/Models/InstallProgress.cs](../installer/Installer.Core/Models/InstallProgress.cs) | 13 | 76d70070726e |
| [installer/Installer.Core/PathValidationResult.cs](../installer/Installer.Core/PathValidationResult.cs) | 11 | cbea6b84922b |
| [installer/Installer.Core/PathValidator.cs](../installer/Installer.Core/PathValidator.cs) | 271 | 6c5682e8b095 |
| [installer/Installer.Core/PayloadReader.cs](../installer/Installer.Core/PayloadReader.cs) | 99 | 946919da8580 |
| [installer/Installer.Core/RegistryHelper.cs](../installer/Installer.Core/RegistryHelper.cs) | 96 | e9e327beb3b9 |
| [installer/Installer.Core/ScheduledTaskHelper.cs](../installer/Installer.Core/ScheduledTaskHelper.cs) | 73 | d1f83a9476c5 |
| [installer/Installer.Core/SelfRemoval.cs](../installer/Installer.Core/SelfRemoval.cs) | 279 | 00b70f6412fd |
| [installer/Installer.Core/ShortcutHelper.cs](../installer/Installer.Core/ShortcutHelper.cs) | 202 | 0f283ffbef8e |
| [installer/Installer.Core/UninstallerCore.cs](../installer/Installer.Core/UninstallerCore.cs) | 109 | 5289c7ff6c32 |
| [installer/build-setup.ps1](../installer/build-setup.ps1) | 77 | e7eb9ac30e04 |
| [installer/setup.iss](../installer/setup.iss) | 111 | 64fd1f22ec1c |
