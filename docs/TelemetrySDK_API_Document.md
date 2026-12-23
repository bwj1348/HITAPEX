# TelemetrySDK API 文档

> **SDK 版本 2.0.0** · Windows x64 · `GetSDKVersion() == 20000`
>
> **从 1.x 升级时，请同时替换 DLL 和客户端的 `NormalizedData` 定义。** 两版都是 512 字节，2.0.0 在偏移 263 插入了 `validFlagsHigh`。iRacing 扭矩数组从偏移 263 移至 271，手刹、制动力分配等后续字段也后移 8 字节。启动自检见 2.2，完整布局见 4.1，C# 声明的组合方式见附录 A。

## 修订历史

| 文档轮次 | SDK 版本 | 日期 | 说明 |
|---|---|---|---|
| 第九轮勘误 | 2.0.0 | 2026-12-21 | 经交付方确认，偏移 271–294 为 iRacing 原生扭矩数组。更新布局说明、C# 声明和轮询要求。DLL 版本和结构体大小不变。 |
| 第九轮 | 2.0.0 | 2026-12-21 | 更新 512 字节布局与 C# 绑定。支持掩码扩为两个 64 位整数，新增位 59–61。补充 F1 26 赛制判断、Wreckfest 2、各游戏默认端口和端口覆盖示例。 |
| 第八轮 | 1.2.0 | 2026-10-29 | 第四批实测收官·掩码终版刷入（SDK 版本与 ABI 不变，数据支持面更新）：bit 46-58 支持掩码随《遥测支持》表终版逐游戏声明（全 33 游戏列对齐，"部分支持"按支持折叠）；SCS 补声明 gearLabel（bit 5）；SDKTester 第四批参数区恢复掩码检查（N/A 语义与其他参数区一致）。**勘正：currentSector 值域 1-3 → 1-32**（场地赛 1-3；拉力赛段制 split 可 >3，DR2 单赛段实测 7-8），`4.2 / 附录 A 同步；`3.5 补"简单接入只看 validFlags"定位语 |
| 第七轮 | 1.2.0 | 2026-10-15 | 第四批参数扩展·基本盘（无新增导出 API，C ABI 不变，总体积仍 512B）：NormalizedData 新增 13 字段（位 46-58）——手刹 / 制动力分配（前%）/ 差速器（油门侧%）/ 油压（kPa）/ 超车模式 / 本圈 ERS 释放回收（各占预算 %）/ 车灯（开关 bool）/ 当前赛段（1-3）/ 圈时差（对最快圈，可正可负）/ 预计圈时 / 前后车差距（秒）。**本版本全游戏均未声明新位**（数据行为与 1.1.0 等价），映射随 SDK 后续版本逐游戏实装。`4 / `5 / 附录 A 同步（含补录 PMR / Rennsport 两个 GameId）；附录 A 常量 46 → 59 个 |
| 第六轮 | 1.1.0 | 2026-09-17 | 状态机解耦（无新增导出 API，C ABI 不变）：新增 SDK 内部 30Hz 新鲜度采样线程——SHM 游戏的 WAITING_DATA → CONNECTED → STALE 推进不再依赖客户端轮询 GetTelemetryData（与 UDP 收包线程 / iRacing 事件线程行为对齐），GetTelemetryStatus 随 Start 后随时可查；`2.4 / `3.1 / `3.2 / `3.10 / `10.2 相应改写（删除第五轮的"等状态变绿再取数会永久停在 WAITING_DATA"警示——该坑已根除）。勘误：UNKNOWN_AGE 并非不可达——WRC8/9/10 补丁协议无逐帧计数器仍处于该状态（1.0.0 文档表述有误，本轮一并修正） |
| 第五轮（勘误） | 1.0.0 | 2026-09-17 | 调用模型勘误（SDK 代码与 ABI 零变更，纯文档修正）：新增 2.4 标准调用流程——明确纯拉取模型（Start 只建会话不交付数据）、Start 后立即轮询；勘误 `3.1/`3.2/`3.10/`10.2 四处误导表述——SHM 游戏的连接状态推进（WAITING_DATA → CONNECTED）依赖客户端持续调用 GetTelemetryData，"等状态变绿再取数"会永久停在 WAITING_DATA（UDP 游戏因 SDK 后台收包线程自动刷新状态而不受影响） |
| 第四轮（交付终轮） | 1.0.0 | 2026-09-05 | 首个正式版（优化阶段 0-4 + SHM 新鲜度统一化收官，无新增导出 API、ABI 不变）：SHM 新鲜度全游戏接入（R3E/AMS2/SCS/RF2/LMU 补齐，全部适配器提供 dataAge，UNKNOWN_AGE 实际不可达、枚举保留为 ABI 兼容）；dataAgeMs 语义按传输方式分家 + 暂停语义差异说明；StartTelemetry 补充 iRacing 游戏进程前置条件与重试模式。交付前调用方视角审视追加：勘误 `3.2 返回值语义（true ≠ 数据已到达）与 `3.5 掩码静/动态表述（GetSupportedFlags 为启动快照、iRacing 实时以 validFlags 为准）；新增 8.1 UDP 默认监听端口表、10.5 恢复语义与重入安全、附录 A C# 声明全集 |
| 第三轮 | 0.4.0 | 2026-09-03 | 链路健壮性（无新增导出 API，ABI 不变）：UDP 断连恢复——recvfrom 瞬时错误不再永久断流（旧版一次错误即数据冻结），恢复发包自动自愈；SHM 新鲜度采样——AC/ACC/ACRally/ACEvo（physics packetId）与 iRacing（tickCount）脱离 UNKNOWN_AGE，游戏退出/冻结可感知（STALE）；WAITING_DATA 语义扩展到 SHM 空映射。状态机六态不变 |
| 第二轮 | 0.3.0 | 2026-09-02 | 新增错误处理三 API：GetLastTelemetryError / GetLastTelemetryErrorMessage（中文 UTF-8 消息）/ GetTelemetryStatus（SDK/连接状态机 + 数据新鲜度）。第 10 节占位替换为正式内容。数据契约（NormalizedData 布局 / validFlags 位表）与 0.2.0 一致，无破坏性变更 |
| 第一轮 | 0.2.0 | 2026-09-02 | 重排字段与位号，旗语改为 11 个独立布尔值，新增 GetSDKVersion、SetUDPSettings 和 SetRangeCheckEnabled。 |
| — | 0.1.0 | 2026-09-01 | 阶段 0 基础设施：版本号体系（宏单一来源 + .rc 资源）、post-build 拷 DLL |
| （历史） | — | 2026-06-29 | 早期文档曾使用同名版次，已归档。接入时以 DLL 的 SDK 版本号为准。 |

---

## 1. 概述

`TelemetrySDK.dll` 通过 C 接口向客户端提供统一的赛车遥测数据。SDK 从共享内存或 UDP 获取游戏数据，完成单位换算、字段映射和边界校验。客户端调用 `GetTelemetryData` 读取最新的 `NormalizedData`。

- **选择游戏**时查第 7 节的 34 个有效 `GameId`。随附的《遥测支持.csv》包含 71 个参数行和 35 个游戏或格式列，F1 25 和 F1 26 分列，共用启动入口。
- **读取字段**时查本帧的 `validFlags` 和 `validFlagsHigh`。例如，先判断游戏是否提供直道模式状态，再读取该状态的开关值。详见第 5 节。
- **判断连接和数据新鲜度**时查 `GetTelemetryStatus`。UDP 默认端口、修改和恢复方法见第 8 节。

---

## 2. 快速开始（C#）

### 2.1 部署

- `TelemetrySDK.dll`（x64）放到客户端可执行文件同目录；平台位数必须一致。
- DLL 静态链接 VC 运行库（`/MT`），无需安装 VC_redist，无其他依赖文件。

### 2.2 启动时检查 DLL 和字段偏移

下面的示例按 2.0 系列布局接入。先核对 SDK 主版本，再用 `Marshal.SizeOf` 和 `Marshal.OffsetOf` 检查 C# 封送后的结构。偏移从 0 开始，以字节计。使用附录 A 所列声明，在首次启动遥测前执行一次。

```csharp
int version = TelemetryAPI.GetSDKVersion();
if (version / 10000 != 2)
    throw new InvalidOperationException($"需要 TelemetrySDK 2.x，实际版本编码为 {version}");

if (Marshal.SizeOf<NormalizedData>() != 512 ||
    Marshal.OffsetOf<NormalizedData>(nameof(NormalizedData.validFlags)).ToInt32() != 255 ||
    Marshal.OffsetOf<NormalizedData>(nameof(NormalizedData.validFlagsHigh)).ToInt32() != 263 ||
    Marshal.OffsetOf<NormalizedData>(nameof(NormalizedData.steeringWheelTorqueST)).ToInt32() != 271 ||
    Marshal.OffsetOf<NormalizedData>(nameof(NormalizedData.handbrake)).ToInt32() != 295 ||
    Marshal.OffsetOf<NormalizedData>(nameof(NormalizedData.isStraightModeActive)).ToInt32() != 343)
    throw new InvalidOperationException("NormalizedData 布局不匹配，请核对第 4.4 节");
```

加载失败时，先检查 `TelemetrySDK.dll` 的位置和进程位数。若版本或偏移检查失败，更新客户端声明和 DLL 后再启动。

### 2.3 最小调用链

以下控制台示例轮询约 5 秒。图形界面可在定时器中执行循环体，关闭窗口时停止会话。

```csharp
int gameId = (int)GameId.F1_2025;  // F1 25 和 F1 26 共用
if (!TelemetryAPI.StartTelemetry(gameId))
    throw new InvalidOperationException($"启动失败，错误码 {TelemetryAPI.GetLastTelemetryError()}");

try
{
    var data = new NormalizedData();
    var status = new TelemetryStatus();
    for (int i = 0; i < 150; i++)
    {
        if (!TelemetryAPI.GetTelemetryData(ref data)) break;
        TelemetryAPI.GetTelemetryStatus(ref status);
        if (status.connState == (int)TelemetryConnState.Connected &&
            (data.validFlags & ValidFlags.Speed) != 0)
            Console.WriteLine($"{data.speed:F1} km/h");
        System.Threading.Thread.Sleep(33);
    }
}
finally
{
    TelemetryAPI.StopTelemetry();
}
```

示例只在 F1 连接正常时显示速度。接入 WRC 8/9/10 时也要处理 `UnknownAge`，详见 10.2。

切换游戏 = `StopTelemetry()` → `StartTelemetry(新gameId)`。同一时刻只有一个会话。运行中直接再调 `StartTelemetry`（同游戏或换游戏）也是安全的——内部会自动停止旧会话后切换，手动 Stop 只是更显式（详见 10.5）。

### 2.4 标准调用流程（生命周期）

SDK 为**纯拉取模式**：`StartTelemetry` 只建立会话（打开数据源），不向客户端交付任何数据——取数必须轮询 `GetTelemetryData`。连接状态由 SDK 内部自动推进（UDP = 收包线程 / iRacing = 事件线程 / 其余共享内存游戏 = 30Hz 采样线程，**1.1.0 起不依赖客户端轮询**），Start 后随时可查。标准循环 = **Start 成功后立即开始轮询取数，退出前 Stop，全程不中断**。

```
StartTelemetry(gameId)
   │
   ├─ false → GetLastTelemetryError() 查因
   │           （iRacing GAME_NOT_RUNNING：提示开游戏后重调 Start；其余码提示重试）
   │
   └─ true ─→ 立即进入轮询循环（一般 30–60 Hz，iRacing 完整扭矩波形至少 60 Hz）
        ┌────────────────────────────────────────────────────────┐
        │ GetTelemetryData(ref data)  ← 每帧必调，唯一取数出口     │
        │ GetTelemetryStatus(ref st)  ← 可选显示（状态自动推进）   │
        │ 按 st.connState 刷新状态灯，按本帧掩码判位取值          │
        └────────────────────────────────────────────────────────┘
   退出前 StopTelemetry()（幂等）；切游戏 = Stop → Start(新 gameId)
```

**规则速记**：

1. **Start 后立即轮询取数，不等任何状态**。取数与状态是两条独立通路：状态灯由 SDK 内部采样自动刷新，取数只能靠本循环（SDK 无推送无回调）。
2. 等待首包期间，`GetTelemetryData` 可以返回 `true`。此时数值可能仍是初值，支持位也可能已置位。
3. `GetTelemetryStatus` 纯只读快照，只做显示，不作为任何取数分支的前置条件。
4. SDK 缓存最新帧。普通遥测建议以 30–60 Hz 轮询。读取 iRacing 完整力反馈波形时请至少以 60 Hz 轮询，详见第 4.5 节。

---

## 3. API 详解（10 个导出函数）

全部 `extern "C"` + `__cdecl`，Windows x64。

### 3.1 StartTelemetry

```c
bool StartTelemetry(int gameId);
```

传入 `GameId`，内部创建对应适配器并连接数据源。`true` = 初始化成功（**不代表立即有数据**——数据在游戏开始发送/写入后到达，新鲜度走 3.10 GetTelemetryStatus）。`false` = 失败，失败原因用 `GetLastTelemetryError()` 查询（5 类错误码 + 中文消息，见第 10 节）。**运行中重复调用是安全的**——内部先自动停止当前会话再启动新会话，不会报错或泄漏资源（详见 10.5）。

**iRacing** 需要先启动模拟器进程。若返回 `TEL_ERR_GAME_NOT_RUNNING`，待游戏建立共享内存后重新调用 `StartTelemetry`。UDP 监听类游戏可以先启动 SDK，再由游戏发送遥测。若监听端口被占用，请按第 8 节调整端口。

### 3.2 GetTelemetryData

```c
bool GetTelemetryData(NormalizedData* outData);
```

普通遥测建议以 30–60 Hz 轮询，iRacing 完整力反馈波形要求至少 60 Hz。会话已启动且 `outData` 指针有效时返回 `true`，其余情况返回 `false`。每次成功调用都会写入 `validFlags` 和 `validFlagsHigh`。等待首包或数据停更时，业务字段可能保留初值或上一帧的值。用 `GetTelemetryStatus` 判断连接状态和新鲜度。

C# 侧传 `ref NormalizedData`；建议固定一个结构体实例反复复用（`new` 即零初始化），不要每帧 new。

**连接状态推进与本调用无关**（1.1.0 起）：SHM 游戏的状态由 SDK 内部 30Hz 采样线程自动刷新，只查 `GetTelemetryStatus` 不取数也能正常报 CONNECTED / STALE；但取数仍然只有本调用这一条路（见 2.4）。

### 3.3 StopTelemetry

```c
void StopTelemetry();
```

销毁适配器、释放底层连接。幂等。未启动时调用也安全。

### 3.4 GetSDKVersion

```c
int GetSDKVersion();
```

版本编码为 `主版本 × 10000 + 次版本 × 100 + 修订版本`。2.0.0 返回 `20000`。启动自检见 2.2。

### 3.5 GetSupportedFlags

```c
uint64_t GetSupportedFlags();
```

`GetSupportedFlags()` 返回 `StartTelemetry` 成功时保存的**低 64 位快照**。未启动、启动失败或停止后返回 0。可用它预先安排界面，运行中请按第 5 节读取本帧掩码。

| 读取位置 | 位号 | 更新时机 |
|---|---|---|
| `GetSupportedFlags()` | 0–63 | 成功启动时保存，再次启动时重新获取 |
| `data.validFlags` | 0–63 | 每次成功取数时写入，包含当前适用的动态位 |
| `data.validFlagsHigh` | 64–127 | 每次成功取数时写入，2.0.0 中为 0 |

**iRacing** 会随车型和会话重新扫描可用变量。**F1** 的启动快照只含系列共用位，满足 2026 赛制条件后，帧掩码才会增加位 59–61。缓存启动快照会漏掉这些变化。

### 3.6 SetUDPSettings

```c
bool SetUDPSettings(int gameId, const TelemetryUDPSettings* settings);
```

按 `gameId` 保存监听端口和原始 UDP 包转发目标。设置成功返回 `true`，在下次 `StartTelemetry(gameId)` 时生效。传入空指针可清除该 ID 的配置。支持范围、参数校验及 C# 示例见第 8 节。

### 3.7 SetRangeCheckEnabled

```c
void SetRangeCheckEnabled(bool enabled);
```

健康层运行时开关，默认 `true`（生产行为）。`false` = 开发测试旁路——连 NaN/Inf 清洗一起跳过，直出适配器原始真值（超界值正是单位换算错误的诊断信号，置 0 会销毁线索）。可运行中随时切换，对之后的每次 `GetTelemetryData` 立即生效。

### 3.8 GetLastTelemetryError

```c
int GetLastTelemetryError();
```

返回最近一次 `StartTelemetry` 失败码（`TelemetryErrorCode`，见第 10 节错误码表）。成功启动后为 `TEL_ERR_NONE(0)`。**错误槽只记 StartTelemetry 失败**——`GetTelemetryData` 空转不写错误，客户端轮询循环不会覆盖启动诊断信息。

### 3.9 GetLastTelemetryErrorMessage

```c
int GetLastTelemetryErrorMessage(char* buf, int bufSize);
```

返回失败码对应的**中文错误消息**（UTF-8 编码，逐条带"用户该做什么"，可直接弹窗展示）。返回值 = 写入字节数（含结尾 null）：

- `buf = null` 或 `bufSize <= 0`：探长模式，仅返回所需长度，不写入；
- `bufSize` 小于所需：截断写入（保证 null 终止），返回 `bufSize`。

C# 侧用 `byte[]` 接收后 `Encoding.UTF8` 解码（P/Invoke 声明见附录 A；用 `string` 参数封送会乱码）。

### 3.10 GetTelemetryStatus

```c
bool GetTelemetryStatus(TelemetryStatus* outStatus);
```

读取 20 字节的状态快照。仅当 `outStatus` 为空指针时返回 `false`。SDK 未启动时返回 `true`，连接状态为 `IDLE`，`lastError` 仍可用于诊断启动失败。

SDK 独立更新链路状态。UDP 收包会刷新数据年龄，即使收到的包无法解析为完整遥测帧。`CONNECTED` 表示链路近期有数据，具体字段按第 5 节判定。

---

## 4. NormalizedData 数据布局

### 4.1 2.0.0 内存布局与迁移

`NormalizedData` 固定为 **512 字节，按 1 字节对齐**。C++ 使用 `#pragma pack(1)`，C# 使用 `LayoutKind.Sequential, Pack = 1`。下表中的偏移是从结构体起点计算的字节位置。第 5 节的位号用于查掩码，两者分别计算。

| 起始偏移 | 字节数 | 字段或区域 | 客户端处理 |
|---:|---:|---|---|
| 0 | 255 | `throttle` 至 `isVscActive` | 位 0–45，包含 11 个旗语状态 |
| 255 | 8 | `validFlags` | 低 64 位，`uint64_t` / `ulong` |
| 263 | 8 | `validFlagsHigh` | 新增的高 64 位，`uint64_t` / `ulong` |
| 271 | 24 | `steeringWheelTorqueST[6]` | iRacing 方向盘力反馈扭矩，6 个连续的 `float`，单位 N·m |
| 295 | 46 | `handbrake` 至 `gapBehind` | 位 46–58，相对 1.x 后移 8 字节 |
| 341 | 1 | `isOvertakeAvailable` | 位 59 |
| 342 | 1 | `isStraightModeAvailable` | 位 60 |
| 343 | 1 | `isStraightModeActive` | 位 61 |
| 344 | 120 | `_reserved` | 保留空间 |
| 464 | 48 | SDK 尾部内部区 | C# 用 `_sdkTail[48]` 占位，至偏移 511 结束 |

从 1.x 迁移时，请用第 4.4 节的定义整体替换客户端里的旧结构。两个掩码紧挨排列，中间没有填充字节。客户端可读取偏移 271 的扭矩数组，忽略 `_reserved` 和 `_sdkTail`。`TelemetryStatus` 和 UDP 配置结构各有自己的对齐规则。

### 4.2 字段表

`f` 表示 32 位浮点数，`i` 表示 32 位有符号整数，`b` 表示 1 字节布尔值。

| 位段 | 组 | 字段（类型 · 语义） |
|---|---|---|
| 0-5 | 驾驶输入 | 0 throttle(f) 0-1 · 1 brake(f) 0-1 · 2 steer(f) -1左~1右 · 3 clutch(f) 0=松开~1=踩到底 · 4 gear(i) 0=N/1+前进/负=倒档（-1=R1，-2=R2…） · 5 gearLabel(char[8]) |
| 6-9 | 车辆动态 | 6 speed(f) km/h（恒非负） · 7 rpm(f) · 8 maxRpm(f) · 9 shiftRpm(f) 建议换挡转速 |
| 10-18 | 轮胎 | 10 tyrePressure(f[4]) kPa · 11 tyreCoreTemp(f[4]) °C · 12 tyreTempInner(f[4]) · 13 tyreTempMiddle(f[4]) · 14 tyreTempOuter(f[4]) · 15 tyreWear(f[4]) 0-100 递增% · 16 brakeTemp(f[4]) °C · 17 isWheelLocked(bool[4]) · 18 isWheelSlipping(bool[4]) |
| 19-29 | 动力系统 | 19 fuelRemaining(f) 升 · 20 fuelRemainingPct(f) 0-1 · 21 waterTemp(f) °C · 22 oilTemp(f) °C · 23 turboPressure(f) bar · 24 ersCharge(f) 0-1 · 25 ersDeployMode(i) 枚举随游戏见 4.3 · 26 ersRecoveryLevel(i) 0-100 · 27 isEngineRunning(b) · 28 isIgnitionOn(b) · 29 enginePowerMode(i) |
| 30-38 | 辅助系统 | 30 isPitLimiterActive(b) · 31 isInPits(b) · 32 isTcActive(b) · 33 tcLevel(i) · 34 tcCutLevel(i) · 35 isAbsActive(b) · 36 absLevel(i) · 37 isDrsAvailable(b) · 38 isDrsActive(b) |
| 39-45 | 赛事状态 | 39 currentLap(i) 1起计 · 40 totalLaps(i) · 41 position(i) · 42 currentLapTime(f) 秒 · 43 lastLapTime(f) · 44 bestLapTime(f) · 45 旗语 11 bool（共用 VALID_RACE_FLAG 一位） |
| 无独立位 | iRacing 力反馈 | `steeringWheelTorqueST` (f[6])，从最旧到最新，见第 4.5 节 |
| 46-58 | 第四批扩展 | 46 handbrake(f) 0-1 · 47 brakeBias(f) 前% 0-100 · 48 differentialPower(f) 油门侧% 0-100 · 49 oilPressure(f) kPa · 50 isOvertakeActive(b) · 51 ersDeployedThisLap(f) % · 52 ersHarvestedThisLap(f) % · 53 isHeadlightOn(b) · 54 currentSector(i) 1-32（场地赛 1-3；拉力赛段制 split 可 >3） · 55 deltaToBestLap(f) 秒可正可负 · 56 estimatedLapTime(f) 秒 · 57 gapAhead(f) 秒 · 58 gapBehind(f) 秒 |
| 59–61 | 超车资格与直道模式 | 59 isOvertakeAvailable(b) · 60 isStraightModeAvailable(b) · 61 isStraightModeActive(b) |

旗语 11 bool 顺序（绿旗居首，其余按 FlagType 枚举序）：`isGreenFlag / isBlueFlag / isYellowFlag / isBlackFlag / isWhiteFlag / isCheckeredFlag / isPenaltyFlag / isOrangeFlag / isRedFlag / isScActive / isVscActive`。可同帧并发多旗。

### 4.3 约定速查

- 速度使用 km/h，温度使用 °C，胎压和油压使用 kPa，涡轮压力使用 bar，圈时使用秒，燃油量使用升。
- **踏板方向统一**：throttle / brake / clutch 均为踏板行程语义，0=松开、1=踩到底；
- **speed 恒非负**：速度幅值，倒车行驶时也是正值、不回负；
- **轮胎/刹车数组顺序**：`[0]=FL, [1]=FR, [2]=RL, [3]=RR`；
- **胎温三层位置**：Inner = 靠车体中心一侧，Middle = 胎面中心，Outer = 胎体外侧；
- `tyreWear` 统一为 **0-100 递增百分比**（0=全新，100=完全磨损）；
- **gear 负值为倒档**：-1=R1、-2=R2、-3=R3（SCS 卡车多倒档）；0=空挡，1+=前进档；
- `gearLabel`：7 字符 + null 终止；SCS 卡车复合档位输出 `"4H"/"R1"/"1L"` 等，其他游戏留空 `""`；
- `ersDeployMode` 的枚举取决于游戏。F1 系列中 0 表示无部署，1 表示中等，2 表示飞行圈，3 表示增压。LMU 使用 MGU-K 功率地图档位。
- **圈时无效值**：尚无有效圈速时（本圈未完成 / 无历史圈速）输出 0 且有效位仍置位——客户端按 0 / 极小值过滤；
- `isWheelLocked` 和 `isWheelSlipping` 分别表示四个车轮的抱死和打滑判定。客户端使用位 17 和 18 分别判断支持情况。
- 拉力类游戏（ACRally/EAWRC/DiRT/WRCG）的 `isWheelLocked` 仅判定前轮，后两元素恒 false。

**第四批扩展（位 46-58）约定**：

- `brakeBias` 统一为**前端制动力百分比** 0-100（典型 50-70；值越大制动越靠前）；
- `differentialPower` 为差速器**油门侧锁定率** 0-100（设置值，非实时动态量）；
- `handbrake` 为手刹行程 0-1（模拟量；仅布尔数据源的游戏输出 0/1）；
- `isHeadlightOn` 仅表示普通大灯开/关（方向灯 / 雨灯 / 闪灯 / 雨刷不在契约内）；
- `currentSector` **1 起计**（场地赛 1-3；拉力赛段制 split 可 >3，值域 1-32）；
- `deltaToBestLap` 为本圈行驶至当前位置用时与最快圈同位置用时之差，**正 = 慢于最快圈，负 = 快于**；无基准圈时语义随游戏（以《遥测支持》表备注为准）；
- `ersDeployedThisLap` / `ersHarvestedThisLap` 为本圈 ERS 释放 / 回收量，**各占本圈释放 / 回收预算的百分比** 0-100（如 F1 释放预算 4MJ、MGU-K 回收预算 2MJ，满额 = 100）；
- `gapAhead` / `gapBehind` 为与前 / 后车的时间差距（秒，非负）；无前车 / 后车时语义随游戏；

**F1 26 的超车与直道模式**

| 字段 | 位号 | 值为 `true` 时的含义 |
|---|---:|---|
| `isOvertakeAvailable` | 59 | 获得超车资格，游戏内仪表变蓝并显示“超车模式” |
| `isOvertakeActive` | 50 | ERS 正在增压。普通增压和超车增压都会使 `ersDeployMode == 3` |
| `isStraightModeAvailable` | 60 | 直道模式可用，包含已激活的时段 |
| `isStraightModeActive` | 61 | 直道模式正在工作 |

在位 50 和 59 都受支持时，`isOvertakeAvailable && isOvertakeActive` 可用于显示“超车增压”。仅有超车资格时，位 59 对应的值为 `true`，位 50 对应的值为 `false`。直道模式激活时，SDK 将可用和激活两个值都设为 `true`。

F1 26 的三个新增位要求 SDK 收到 **2026 格式**的车辆遥测包和扩展车辆遥测包（ID 16），两包的会话与玩家索引匹配，且玩家车辆采用 2026 赛制。等待匹配数据、切回旧格式或使用旧赛制时，这三个支持位为 0。即使三个开关值都为 `false`，满足条件时三个支持位仍为 1。

### 4.4 C# 结构定义（可直接粘贴）

下列定义可与附录 A 组合使用。请保留所有固定长度数组和占位区。

```csharp
[StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Ansi)]
public struct NormalizedData
{
    // —— 驾驶输入（bit 0-5）——
    public float throttle;                                   // 0.0-1.0
    public float brake;                                      // 0.0-1.0
    public float steer;                                      // -1.0(左) ~ 1.0(右)
    public float clutch;                                     // 0.0-1.0，1=踩到底（与油门/刹车同向）
    public int gear;                                         // 0=N, 1+=前进, -1=R
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 8)]
    public string gearLabel;                                 // "4H"/"R1" 等，空串=""

    // —— 车辆动态（bit 6-9）——
    public float speed;                                      // km/h
    public float rpm;
    public float maxRpm;
    public float shiftRpm;                                   // 建议换挡转速

    // —— 轮胎（bit 10-18；[0]=FL [1]=FR [2]=RL [3]=RR）——
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public float[] tyrePressure;                             // kPa
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public float[] tyreCoreTemp;                             // °C
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public float[] tyreTempInner;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public float[] tyreTempMiddle;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public float[] tyreTempOuter;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public float[] tyreWear;                                 // 0-100 递增%
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)]
    public float[] brakeTemp;                                // °C
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4, ArraySubType = UnmanagedType.U1)]
    public bool[] isWheelLocked;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4, ArraySubType = UnmanagedType.U1)]
    public bool[] isWheelSlipping;

    // —— 动力系统（bit 19-29）——
    public float fuelRemaining;                              // 升
    public float fuelRemainingPct;                           // 0.0-1.0
    public float waterTemp;                                  // °C
    public float oilTemp;                                    // °C
    public float turboPressure;                              // bar
    public float ersCharge;                                  // 0.0-1.0
    public int ersDeployMode;                                // 档位索引
    public int ersRecoveryLevel;                             // 0-100
    [MarshalAs(UnmanagedType.U1)] public bool isEngineRunning;
    [MarshalAs(UnmanagedType.U1)] public bool isIgnitionOn;
    public int enginePowerMode;                              // 档位索引

    // —— 辅助系统（bit 30-38）——
    [MarshalAs(UnmanagedType.U1)] public bool isPitLimiterActive;
    [MarshalAs(UnmanagedType.U1)] public bool isInPits;
    [MarshalAs(UnmanagedType.U1)] public bool isTcActive;
    public int tcLevel;                                      // 0=关, 1+=级别
    public int tcCutLevel;                                   // 0=关, 1+=级别
    [MarshalAs(UnmanagedType.U1)] public bool isAbsActive;
    public int absLevel;                                     // 0=关, 1+=级别
    [MarshalAs(UnmanagedType.U1)] public bool isDrsAvailable;
    [MarshalAs(UnmanagedType.U1)] public bool isDrsActive;

    // —— 赛事状态（bit 39-45）——
    public int currentLap;                                   // 1 起计
    public int totalLaps;
    public int position;
    public float currentLapTime;                             // 秒
    public float lastLapTime;
    public float bestLapTime;

    // —— 旗语（bit 45 共用一位；绿旗居首；可同帧并发多旗）——
    [MarshalAs(UnmanagedType.U1)] public bool isGreenFlag;
    [MarshalAs(UnmanagedType.U1)] public bool isBlueFlag;
    [MarshalAs(UnmanagedType.U1)] public bool isYellowFlag;
    [MarshalAs(UnmanagedType.U1)] public bool isBlackFlag;
    [MarshalAs(UnmanagedType.U1)] public bool isWhiteFlag;
    [MarshalAs(UnmanagedType.U1)] public bool isCheckeredFlag;
    [MarshalAs(UnmanagedType.U1)] public bool isPenaltyFlag;
    [MarshalAs(UnmanagedType.U1)] public bool isOrangeFlag;
    [MarshalAs(UnmanagedType.U1)] public bool isRedFlag;
    [MarshalAs(UnmanagedType.U1)] public bool isScActive;    // 安全车
    [MarshalAs(UnmanagedType.U1)] public bool isVscActive;   // 虚拟安全车

    // 支持掩码
    public ulong validFlags;                                 // 偏移 255，位 0–63
    public ulong validFlagsHigh;                             // 偏移 263，位 64–127

    // iRacing 原生 FFB 信号 SteeringWheelTorque_ST，偏移 271，单位 N·m。
    // 每个 60 Hz 帧携带 6 个 360 Hz 子样本，[0] 最旧，[5] 最新。
    // SDK 取前 6 项，不足时尾补零。仅 iRacing 填充，其他游戏全零。
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
    public float[] steeringWheelTorqueST;

    // 扩展字段（位 46–58，从偏移 295 开始）
    public float handbrake;                                  // 0.0-1.0 手刹行程
    public float brakeBias;                                  // 前端制动力百分比 0-100
    public float differentialPower;                          // 差速器油门侧锁定率 0-100
    public float oilPressure;                                // kPa
    [MarshalAs(UnmanagedType.U1)] public bool isOvertakeActive;
    public float ersDeployedThisLap;                         // 本圈 ERS 释放量 %（占释放预算）
    public float ersHarvestedThisLap;                        // 本圈 ERS 回收量 %（占回收预算）
    [MarshalAs(UnmanagedType.U1)] public bool isHeadlightOn;
    public int currentSector;                                // 1-32（场地赛 1-3，拉力赛段制可 >3）
    public float deltaToBestLap;                             // 秒，正 = 慢于最快圈
    public float estimatedLapTime;                           // 秒
    public float gapAhead;                                   // 秒，与前车差距
    public float gapBehind;                                  // 秒，与后车差距

    [MarshalAs(UnmanagedType.U1)] public bool isOvertakeAvailable;
    [MarshalAs(UnmanagedType.U1)] public bool isStraightModeAvailable;
    [MarshalAs(UnmanagedType.U1)] public bool isStraightModeActive;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 120)]
    public byte[] _reserved;                                 // 偏移 344
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)]
    public byte[] _sdkTail;                                  // 偏移 464，内部占位
}
```

C# 封送时，单个 `bool` 使用 `UnmanagedType.U1`，布尔数组使用 `ArraySubType = UnmanagedType.U1`。`gearLabel` 按 ANSI 定长字符串封送，占 8 字节。结构体含数组引用，跨线程传递快照时要复制数组。

### 4.5 iRacing 方向盘力反馈扭矩

`steeringWheelTorqueST` 对应 iRacing 原生信号 `SteeringWheelTorque_ST`。仅 `GameId.IRacing`（266410）填充该字段，其他游戏的六项恒为 0。该数组不占用 `validFlags` 或 `validFlagsHigh` 的位。请按游戏 ID 和连接状态判断能否使用，零扭矩也是有效读数。

```cpp
// NormalizedData 中位于 validFlagsHigh 和 handbrake 之间
float steeringWheelTorqueST[6];
```

- **布局与顺序**　偏移 271–294 为 6 个连续的 32 位浮点数，单位 N·m。游戏变量的 `count` 当前为 6。SDK 最多复制前 6 项，数量不足时在数组尾部补 0。`[0]` 最旧，`[5]` 最新。下一个字段 `handbrake` 从偏移 295 开始。
- **采集**　游戏每秒交付 60 帧，每帧携带 6 个 360 Hz 子样本。获取完整波形需要至少以 60 Hz 轮询 `GetTelemetryData`。SDK 只缓存最新帧，提高轮询频率可能重复读到同一帧，长时间阻塞则可能漏帧。
- **消费**　使用 `GetTelemetryStatus` 检查连接及数据年龄。跨线程传递时复制六项，在发送线程中按 `[0]` 至 `[5]` 顺序消费，目标间隔为 1/360 秒（约 2.78 ms）。读取失败、断连或数据过期时停止使用旧样本。

---

## 5. 字段支持掩码

### 5.1 位定义

2.0.0 已分配位 0–61，全部位于 `validFlags`。位 62–63 和 `validFlagsHigh` 的全部 64 位留作扩展。下表列出 C++ 宏、C# 的 `ValidFlags` 常量和对应字段。

| 位 | 宏 / C# 常量 | 字段 |
|---|---|---|
| 0 | VALID_THROTTLE / Throttle | throttle |
| 1 | VALID_BRAKE / Brake | brake |
| 2 | VALID_STEER / Steer | steer |
| 3 | VALID_CLUTCH / Clutch | clutch |
| 4 | VALID_GEAR / Gear | gear |
| 5 | VALID_GEAR_LABEL / GearLabel | gearLabel[8] |
| 6 | VALID_SPEED / Speed | speed |
| 7 | VALID_RPM / Rpm | rpm |
| 8 | VALID_MAX_RPM / MaxRpm | maxRpm |
| 9 | VALID_SHIFT_RPM / ShiftRpm | shiftRpm |
| 10 | VALID_TYRE_PRESSURE / TyrePressure | tyrePressure[4] |
| 11 | VALID_TYRE_CORE_TEMP / TyreCoreTemp | tyreCoreTemp[4] |
| 12 | VALID_TYRE_TEMP_INNER / TyreTempInner | tyreTempInner[4] |
| 13 | VALID_TYRE_TEMP_MIDDLE / TyreTempMiddle | tyreTempMiddle[4] |
| 14 | VALID_TYRE_TEMP_OUTER / TyreTempOuter | tyreTempOuter[4] |
| 15 | VALID_TYRE_WEAR / TyreWear | tyreWear[4] |
| 16 | VALID_BRAKE_TEMP / BrakeTemp | brakeTemp[4] |
| 17 | VALID_WHEEL_LOCKED / WheelLocked | isWheelLocked[4]（一位覆盖整个数组） |
| 18 | VALID_WHEEL_SLIPPING / WheelSlipping | isWheelSlipping[4]（同上） |
| 19 | VALID_FUEL / Fuel | fuelRemaining |
| 20 | VALID_FUEL_PCT / FuelPct | fuelRemainingPct |
| 21 | VALID_WATER_TEMP / WaterTemp | waterTemp |
| 22 | VALID_OIL_TEMP / OilTemp | oilTemp |
| 23 | VALID_TURBO_PRESSURE / TurboPressure | turboPressure |
| 24 | VALID_ERS_CHARGE / ErsCharge | ersCharge |
| 25 | VALID_ERS_DEPLOY / ErsDeploy | ersDeployMode |
| 26 | VALID_ERS_RECOVERY / ErsRecovery | ersRecoveryLevel |
| 27 | VALID_ENGINE_RUNNING / EngineRunning | isEngineRunning |
| 28 | VALID_IGNITION / Ignition | isIgnitionOn |
| 29 | VALID_ENGINE_POWER / EnginePower | enginePowerMode |
| 30 | VALID_PIT_LIMITER / PitLimiter | isPitLimiterActive |
| 31 | VALID_IN_PITS / InPits | isInPits |
| 32 | VALID_TC_ACTIVE / TcActive | isTcActive |
| 33 | VALID_TC_LEVEL / TcLevel | tcLevel |
| 34 | VALID_TC_CUT / TcCut | tcCutLevel |
| 35 | VALID_ABS_ACTIVE / AbsActive | isAbsActive |
| 36 | VALID_ABS_LEVEL / AbsLevel | absLevel |
| 37 | VALID_DRS_AVAILABLE / DrsAvailable | isDrsAvailable |
| 38 | VALID_DRS_ACTIVE / DrsActive | isDrsActive |
| 39 | VALID_CURRENT_LAP_NUM / CurrentLapNum | currentLap |
| 40 | VALID_TOTAL_LAPS / TotalLaps | totalLaps |
| 41 | VALID_POSITION / Position | position |
| 42 | VALID_CURRENT_LAP / CurrentLap | currentLapTime |
| 43 | VALID_LAST_LAP / LastLap | lastLapTime |
| 44 | VALID_BEST_LAP / BestLap | bestLapTime |
| 45 | VALID_RACE_FLAG / RaceFlag | 旗语 11 bool 共用一位 |
| 46 | VALID_HANDBRAKE / Handbrake | handbrake |
| 47 | VALID_BRAKE_BIAS / BrakeBias | brakeBias |
| 48 | VALID_DIFFERENTIAL / Differential | differentialPower |
| 49 | VALID_OIL_PRESSURE / OilPressure | oilPressure |
| 50 | VALID_OVERTAKE_ACTIVE / OvertakeActive | isOvertakeActive |
| 51 | VALID_ERS_DEPLOYED_LAP / ErsDeployedLap | ersDeployedThisLap |
| 52 | VALID_ERS_HARVESTED_LAP / ErsHarvestedLap | ersHarvestedThisLap |
| 53 | VALID_HEADLIGHT / Headlight | isHeadlightOn |
| 54 | VALID_CURRENT_SECTOR / CurrentSector | currentSector |
| 55 | VALID_DELTA_TO_BEST / DeltaToBest | deltaToBestLap |
| 56 | VALID_ESTIMATED_LAP / EstimatedLap | estimatedLapTime |
| 57 | VALID_GAP_AHEAD / GapAhead | gapAhead |
| 58 | VALID_GAP_BEHIND / GapBehind | gapBehind |
| 59 | VALID_OVERTAKE_AVAILABLE / OvertakeAvailable | isOvertakeAvailable |
| 60 | VALID_STRAIGHT_MODE_AVAILABLE / StraightModeAvailable | isStraightModeAvailable |
| 61 | VALID_STRAIGHT_MODE_ACTIVE / StraightModeActive | isStraightModeActive |

### 5.2 按帧读取

先调用 `GetTelemetryData(ref data)`，再用**同一帧**的掩码判断是否读取目标字段。位为 0 时字段内容未定义，界面可显示“—”。位为 1 时再解释数值，`0` 和 `false` 都可能是有效状态。请勿通过与 `0` 或 `-1` 比较来推断字段支持情况。

```csharp
// data 为本次成功取数的结果
bool supportsStraightMode = (data.validFlags & ValidFlags.StraightModeActive) != 0;
bool? straightModeActive = supportsStraightMode ? data.isStraightModeActive : (bool?)null;
Console.WriteLine(straightModeActive switch
{
    true => "直道模式已激活",
    false => "直道模式未激活",
    null => "—"
});
```

- 一个轮胎或车轮数组共用一位。例如位 10 对应四轮胎压。边界校验可以将某个异常元素置 0，支持位仍然有效。
- 11 个旗语共用位 45。至少支持一种旗语时该位置 1，具体支持的种类查《遥测支持.csv》。多种旗语可以同时触发。Wreckfest 2 的旗语位为 0，车轮抱死和打滑位为 1。
- 遇到“部分支持”时，掩码按支持处理。SCS 卡车的数值挡位和挡位标签分别查位 4、5，可优先显示有效的非空标签。
- iRacing 换车、F1 切换格式或赛制后，请重新判断每帧的支持位。字段支持、开关当前值和链路新鲜度分别由掩码、字段值和 `GetTelemetryStatus` 提供。

### 5.3 用位号读取两个 64 位掩码

按位号遍历参数时，0–63 读低位，64–127 读高位并将位号减去 64。下面的函数接收**位号**，例如 `61`。附录 A 的 `ValidFlags.StraightModeActive` 已经是移位后的掩码，可直接用于 5.2 的按位与操作。

```csharp
static bool SupportsBit(in NormalizedData data, int bit)
{
    if (bit < 0 || bit >= 128)
        throw new ArgumentOutOfRangeException(nameof(bit));

    if (bit < 64)
        return (data.validFlags & (1UL << bit)) != 0;

    return (data.validFlagsHigh & (1UL << (bit - 64))) != 0;
}
```

---

## 6. 数据健康层

- **行为**：`GetTelemetryData` 输出前对连续数值做全局边界校验（范围表 = 物理极限而非工作范围），NaN / Inf / 超界值统一**置 0**；
- 边界校验独立于字段支持判断。清洗异常值时，`validFlags` 和 `validFlagsHigh` 仍按游戏与当前会话写入。
- 布尔值、掩码和预留区跳过数值校验。
- **开关**：`SetRangeCheckEnabled(false)` 旁路——开发期看纯真值（含 NaN），用于诊断单位换算错误（忘 ÷100 的胎压 2500、忘 −273.15 的水温 300 这类"离谱值"正是线索）；
- **性能**：~50-150ns/次，60Hz 下可忽略。

---

## 7. GameId 枚举

Steam 游戏使用 Steam App ID，非 Steam 游戏使用自定义 ID。`GAME_UNKNOWN(0)` 为占位值。下表列出可启动的游戏，C# 枚举见附录 A。

| 系列 | 枚举（值） |
|---|---|
| Assetto Corsa | GAME_ASSETTO_CORSA(244210) · GAME_ACC(805550) · GAME_ACRALLY(3917090) · GAME_AC_EVO(3058630) |
| F1 | GAME_F1_2022(1692250) · GAME_F1_2023(2108330) · GAME_F1_2024(2488620) · GAME_F1_2025(3059520) |
| Forza | GAME_FORZA_MOTORSPORT(2440510) · GAME_FORZA_HORIZON_4(1293830) · GAME_FORZA_HORIZON_5(1551360) · GAME_FORZA_HORIZON_6(2483190) |
| DiRT | GAME_DIRT_4(421020) · GAME_DIRT_RALLY_2(690790) |
| rFactor | GAME_RF2(365960) · GAME_LMU(2399420) |
| PCARS/AMS2 | GAME_PCARS2(378860) · GAME_PCARS3(958400) · GAME_AMS2(1066890) |
| WRC | GAME_WRC_8(1004750) · GAME_WRC_9(1267540) · GAME_WRC_10(1462810) · GAME_WRC_GENERATIONS(1953520) · GAME_EA_WRC(1849250) |
| 其他竞速 | GAME_IRACING(266410) · GAME_R3E(211500) · GAME_BEAMNG(284160) |
| PMR / Rennsport / Wreckfest 2 | GAME_PMR(299970) · GAME_RENNSPORT(2077750) · GAME_WRECKFEST2(1203190) |
| 模拟驾驶 | GAME_SCS_ETS2(227300) · GAME_SCS_ATS(270880) |
| 非 Steam | GAME_RBR(22) · GAME_LFS(25) |

**F1 26 使用 `GAME_F1_2025`（3059520）启动**，在游戏的 UDP 设置中选择 2026 格式。四个 F1 游戏 ID 都会根据包头的 `m_packetFormat` 自动识别 2022–2026 格式。切换格式时 SDK 会清空原格式缓存。端口配置按启动时传入的 ID 保存。

---

## 8. UDP 默认端口、覆盖与转发

### 8.1 默认监听端口

下表列出 SDK 使用固定监听端口的游戏。使用默认配置时，直接调用 `StartTelemetry` 即可。同机运行时，在游戏或遥测插件中开启输出，将目标地址设为 `127.0.0.1`，目标端口设为表中数值。跨机器发送时，目标地址填运行 SDK 的主机 IPv4 地址。

| 游戏 | C# 启动 ID（`GameId`） | SDK 默认监听端口 |
|---|---|---:|
| F1 22 / 23 / 24 | `F1_2022` / `F1_2023` / `F1_2024` | 20777 |
| F1 25 / F1 26 | `F1_2025` | 20777 |
| DiRT 4 / DiRT Rally 2.0 | `Dirt4` / `DirtRally2` | 20777 |
| WRC Generations | `WRCGenerations` | 20777 |
| Forza Motorsport（2023） | `ForzaMotorsport` | 1024 |
| Forza Horizon 4 / 5 | `ForzaHorizon4` / `ForzaHorizon5` | 1024 |
| Forza Horizon 6 | `ForzaHorizon6` | 20440 |
| EA Sports WRC | `EAWRC` | 26666 |
| Live for Speed / BeamNG.drive（OutGauge） | `LFS` / `BeamNG` | 30000 |
| Richard Burns Rally | `RBR` | 30000 |
| Project Motor Racing | `PMR` | 7576 |
| Wreckfest 2 | `Wreckfest2` | 23123 |

- **Project Motor Racing** 支持本机单播，也监听组播组 `224.0.0.150`，默认端口为 `7576`。
- **Rennsport** 使用主动注册。SDK 绑定系统分配的本地端口，向 `127.0.0.1` 的 `559`、`9000`、`9001` 发送注册和更新请求。游戏向请求的源端口回传数据。这三个数值是游戏端的注册目标端口。
- 第 7 节其余游戏走共享内存。共享内存游戏和 Rennsport 均不适用 `SetUDPSettings` 的端口覆盖与转发。

### 8.2 结构体

```c
typedef struct TelemetryForwardTarget {
    char     ip[40];    // IPv4 字符串，null 终止
    uint16_t port;
} TelemetryForwardTarget;

typedef struct TelemetryUDPSettings {
    uint16_t listenPort;                       // 0 = 不覆盖，用适配器默认端口
    uint32_t forwardCount;                     // 0 = 不转发，最大 8
    TelemetryForwardTarget forwardTargets[8];  // 仅前 forwardCount 个生效
} TelemetryUDPSettings;
```

两个配置结构使用自然对齐。`TelemetryForwardTarget` 占 42 字节。`TelemetryUDPSettings` 占 344 字节，其中 `listenPort` 位于偏移 0，随后填充 2 字节，`forwardCount` 和 `forwardTargets` 分别位于偏移 4 和 8。

```csharp
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
public struct TelemetryForwardTarget
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 40)]
    public string ip;
    public ushort port;
}

[StructLayout(LayoutKind.Sequential)]
public struct TelemetryUDPSettings
{
    public ushort listenPort;
    public uint forwardCount;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
    public TelemetryForwardTarget[] forwardTargets;
}
```

### 8.3 参数与生效时间

1. **按游戏保存**。在 `StartTelemetry(gameId)` 前调用 `SetUDPSettings`，两处传入相同的 `gameId`。再次设置会整体替换这个 ID 的配置。配置在 DLL 加载期间跨多次停止和启动保留。
2. **选择端口**。`listenPort` 为 1–65535 时覆盖监听端口，为 0 时采用 8.1 的默认值。SDK 只调整本地监听，游戏的发送目标端口需同步修改。
3. **可选转发**。`forwardCount` 取 0–8。SDK 将收到的 UDP 原始字节转发给数组前 `forwardCount` 个目标。每个目标须提供有效 IPv4 地址和非零端口。目标为 `127.0.0.1` 且端口等于本机监听端口时，SDK 跳过该目标。
4. **检查返回值**。设置成功返回 `true`。传入非空配置时，游戏 ID 不支持、目标数超限或目标地址、端口无效都会返回 `false`，此前保存的配置继续有效。实际绑定端口发生在启动时。若启动失败且错误码为 `TEL_ERR_UDP_PORT_IN_USE`，释放被占用端口或换用空闲端口。
5. **修改或清除**。已启动时建议先 `StopTelemetry()`，再更新配置并重新启动。传 `nullptr`（C# 用 `IntPtr.Zero`）会清除该游戏的端口覆盖和全部转发目标。清除和修改都在下一次启动时生效。

### 8.4 C# 示例

**覆盖端口**。以 F1 25 / 26 为例，先将游戏端的 UDP 目标设为 `127.0.0.1:20778`。下面的代码可替换 2.3 中启动会话的部分，后面接同一段轮询和停止逻辑。

```csharp
int gameId = (int)GameId.F1_2025;
var settings = new TelemetryUDPSettings
{
    listenPort = 20778,
    forwardCount = 0,
    forwardTargets = new TelemetryForwardTarget[8]
};

if (!TelemetryAPI.SetUDPSettings(gameId, ref settings))
    throw new InvalidOperationException("请检查游戏 ID 和 UDP 配置");
if (!TelemetryAPI.StartTelemetry(gameId))
    throw new InvalidOperationException($"启动失败，错误码 {TelemetryAPI.GetLastTelemetryError()}");
```

**同时转发**。若另一程序在本机监听 `20779`，在上例 `SetUDPSettings` 调用前加入以下代码。若只需要转发并使用 SDK 默认监听端口，将 `listenPort` 设为 0，游戏目标端口也调回 `20777`。

```csharp
settings.forwardCount = 1;
settings.forwardTargets[0] = new TelemetryForwardTarget { ip = "127.0.0.1", port = 20779 };
```

**恢复默认**。将游戏的发送目标改回 `127.0.0.1:20777`，在同一进程中清除配置并重新启动。结束轮询后照常调用 `StopTelemetry()`。

```csharp
TelemetryAPI.StopTelemetry();
if (!TelemetryAPI.SetUDPSettings(gameId, IntPtr.Zero))
    throw new InvalidOperationException("清除 UDP 配置失败");
if (!TelemetryAPI.StartTelemetry(gameId))
    throw new InvalidOperationException($"恢复默认端口失败，错误码 {TelemetryAPI.GetLastTelemetryError()}");
```

---

## 9. 注意事项

- **线程模型**：API 非线程安全，`GetTelemetryData` 等请在同一线程序列调用（典型：UI 线程/渲染循环）；SDK 内部自建接收线程（UDP 游戏）与共享内存读取，调用方无需关心；
- 普通遥测建议以 30–60 Hz 轮询。iRacing 完整扭矩波形要求至少 60 Hz，每帧含 6 个子样本（第 4.5 节）。
- **资源管理**：进程退出前调 `StopTelemetry()`；忘记调用由 OS 兜底回收（套接字/文件映射句柄），但建议显式；
- **位数匹配**：DLL 与客户端必须同为 x64；
- 升级 DLL 后按 2.2 核对主版本和关键字段偏移。切换游戏后，建议为新会话创建独立的 `NormalizedData` 实例。

---

## 10. 错误处理与状态机

三个 API 协作：`StartTelemetry` 失败 → `GetLastTelemetryError` 拿错误码 → `GetLastTelemetryErrorMessage` 拿中文消息（弹窗给用户）；运行中每帧 `GetTelemetryStatus` 判连接/新鲜度（UI 状态灯）。

### 10.1 错误码表（TelemetryErrorCode）

| 错误码 | 值 | 含义 | 用户该做什么 |
|---|---|---|---|
| `TEL_ERR_NONE` | 0 | 无错误（上次启动成功或尚未调用） | — |
| `TEL_ERR_INVALID_GAME_ID` | 1 | gameId 不在支持列表 | 检查 `GameId` 枚举传参 |
| `TEL_ERR_GAME_NOT_RUNNING` | 2 | 共享内存映射不存在 | 先启动游戏并打开遥测输出，再重新连接 |
| `TEL_ERR_UDP_PORT_IN_USE` | 3 | UDP 监听端口被占用（bind 10048） | 关掉占用端口的程序，或 `SetUDPSettings` 换端口 |
| `TEL_ERR_WINSOCK_FAILURE` | 4 | Winsock 初始化/socket 创建失败 | 检查系统网络组件 |
| `TEL_ERR_INIT_FAILED` | 5 | 其他初始化失败 | 重试；持续失败按消息里的系统错误码反馈 |

错误槽约定：**只记 `StartTelemetry` 失败**，成功即清 `TEL_ERR_NONE`；`GetTelemetryData` 空转（未启动）只返回 false、不写错误——防客户端轮询循环覆盖诊断信息。`TEL_ERR_GAME_NOT_RUNNING` 仅 iRacing 在游戏未运行时触发；其余游戏（含 ACC/AC 等共享内存游戏）无游戏也能启动成功，连接状态走 10.2。

### 10.2 连接状态机（TelemetryConnState）

```
IDLE ──StartTelemetry 成功──→ ┌─ !IsConnected ──→ DISCONNECTED（SDK 检测到传输层失效；
                              │                     iRacing sim 退出时也走此分支）
                              ├─ 从未观察到数据 ──→ WAITING_DATA（UDP 未收包 / SHM 数据从未
                              │                     更新——游戏没在发/写数据，不是启动失败）
                              ├─ age ≤ staleTimeoutMs → CONNECTED（数据新鲜）
                              └─ age > staleTimeoutMs → STALE（超阈值没收到新包/新帧——游戏退出、
                                                  卡死、暂停、回菜单都会停更，如实上报）
```

`UNKNOWN_AGE`：仅 **WRC8/9/10**（第三方遥测补丁协议无逐帧计数器）会处于此状态，SDK 不评估其新鲜度；其余游戏均提供 `dataAge`。旧客户端的 switch 分支可安全保留。

**`dataAgeMs` 语义按传输方式分两类**（对客户端用法完全一致：与 `staleTimeoutMs` 比较即可）：

- **UDP 游戏** = 收包年龄——收到新的 UDP 数据即刷新；
- **SHM 游戏** = 数据更新年龄——SDK 内部采样线程（30Hz）检测到共享内存数据被游戏写入即刷新，与客户端是否轮询无关（1.1.0 起；UDP 游戏由后台收包线程刷新）。

**暂停语义差异**：多数游戏（AC 系 / R3E / SCS / AMS2 / iRacing）在游戏暂停、回菜单时数据冻结，超阈值报 STALE——属正常表现；RF2/LMU 在暂停期间引擎通常仍在刷新数据 → 保持 CONNECTED。客户端对 RF2/LMU 不应依赖 STALE 提示暂停状态。

`TelemetryStatus`（20 字节，C# 侧 `Pack=4`）：

| 字段 | 类型 | 语义 |
|---|---|---|
| `sdkState` | int32 | `TEL_SDK_IDLE(0)` / `TEL_SDK_RUNNING(1)` |
| `connState` | int32 | 连接状态机六态（语义见 10.2 图）：IDLE(0) / WAITING_DATA(1) / CONNECTED(2) / STALE(3) / DISCONNECTED(4) / UNKNOWN_AGE(5，仅 WRC8/9/10 使用) |
| `lastError` | int32 | 错误槽透传（同 `GetLastTelemetryError()`） |
| `dataAgeMs` | uint32 | 数据年龄（UDP = 收包年龄；SHM = 数据更新年龄）；`0xFFFFFFFF` = 未知/尚无数据 |
| `staleTimeoutMs` | uint32 | STALE 判定阈值（默认 5000ms；透传给客户端可展示） |

UI 态建议：`WAITING_DATA` 显示"等待游戏数据"（黄）而非报错；`CONNECTED` 绿 / `STALE` 橙（"超 X ms 无数据"——注意暂停/菜单中 STALE 属正常表现，RF2/LMU 除外见上方暂停语义）/ `UNKNOWN_AGE` 灰白（仅 WRC8/9/10 使用）/ `DISCONNECTED` 红。

### 10.3 C# 状态类型与消息解码

```csharp
public enum TelemetryConnState          // connState 字段取值（六态）
{
    Idle = 0,                           // SDK 未启动
    WaitingData = 1,                    // 已启动但从未观察到数据（游戏没在发/写）
    Connected = 2,                      // 数据新鲜（dataAgeMs ≤ staleTimeoutMs）
    Stale = 3,                          // 超阈值无新数据（游戏退出/暂停/回菜单）
    Disconnected = 4,                   // 传输层失效（如 iRacing sim 退出）
    UnknownAge = 5                      // 仅 WRC8/9/10（补丁协议无逐帧计数器）使用
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct TelemetryStatus {          // 20 字节
    public int sdkState;
    public int connState;               // TelemetryConnState
    public int lastError;
    public uint dataAgeMs;               // 0xFFFFFFFF = 未知/尚无数据
    public uint staleTimeoutMs;
}
```

导出函数的声明见附录 A。需要获取启动失败的中文消息时，先查询字节数，再按 UTF-8 解码，忽略结尾的空字符。

```csharp
int need = TelemetryAPI.GetLastTelemetryErrorMessage(null, 0);
var buf = new byte[need];
int written = TelemetryAPI.GetLastTelemetryErrorMessage(buf, need);
string msg = System.Text.Encoding.UTF8.GetString(buf, 0, written - 1);
```

### 10.4 验收与边界

- SDK 侧经 13 场景错误注入验收（无需游戏；含 STALE 自愈 / 跨游戏切换 / 新鲜度全链路）；
- SHM 数据新鲜度 1.0.0 起覆盖除 WRC8/9/10（补丁协议无逐帧计数器）外的全部游戏；1.1.0 起状态推进由 SDK 内部采样线程自动完成、不依赖客户端轮询；UDP 断连自愈已内建——瞬时网络错误不断流，游戏恢复发包自动回 CONNECTED；
- 已知边界（接受不修）：AMS2 圈数制站立发车过渡窗口可能短暂误报 STALE（起步后自愈，消费端可加迟滞过滤）；明确不做：`GetTelemetryData` 返回值语义变更（ABI 兼容约定）。

### 10.5 恢复语义与重入安全

**断线 / 游戏重启后的恢复矩阵**（客户端做重连 UI 的依据）：

| 场景 | 行为 | 客户端动作 |
|---|---|---|
| UDP 游戏，游戏退出后重开 | **自动恢复**——SDK 持续监听，游戏恢复发包即回 CONNECTED | 无需干预 |
| 共享内存游戏（AC 系 / R3E / AMS2 / SCS 等），退出后重进游戏 | **自动恢复**——重进游戏后数据自然续流 | 无需干预 |
| iRacing，sim 退出 | 红 DISCONNECTED | 提示用户 |
| iRacing，sim 重开 | 一般自动恢复 | 长时间未恢复再干预 |

如需手动重连，可调用 `StopTelemetry()` 后重新调用 `StartTelemetry(gameId)`。重试时仍需检查启动结果，并按 10.1 处理端口占用、游戏未启动等错误。

**StartTelemetry 重入安全**：运行中直接再调 `StartTelemetry`（同游戏或换游戏）都是安全的——内部先自动停止当前会话再启动新会话；显式 `Stop → Start` 与之等价，只是更显式。

---

## 附录 A：C# P/Invoke 声明全集（可直接粘贴）

下面提供 10 个导出函数的 C# 声明、`GameId` 枚举和 62 个 `ValidFlags` 常量。将本段复制到新文件，再在文件末尾依次追加 4.4 的 `NormalizedData`、8.2 的两个 UDP 配置结构和 10.3 的第一段状态类型代码。其余调用示例放在业务方法中。

DLL 的 `bool` 返回值和参数均为 1 字节。`SetUDPSettings` 的两个重载映射到同一导出函数，分别用于设置和清除配置。

```csharp
using System;
using System.Runtime.InteropServices;

internal static class TelemetryAPI
{
    const string DLL = "TelemetrySDK.dll";

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool StartTelemetry(int gameId);                    // 1

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool GetTelemetryData(ref NormalizedData data);    // 2

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void StopTelemetry();                               // 3

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int GetSDKVersion();                                // 4

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    internal static extern ulong GetSupportedFlags();                          // 5

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool SetUDPSettings(int gameId, ref TelemetryUDPSettings settings); // 6

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool SetUDPSettings(int gameId, IntPtr settings);   // 6b nullptr 清除配置

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SetRangeCheckEnabled([MarshalAs(UnmanagedType.U1)] bool enabled); // 7

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int GetLastTelemetryError();                        // 8

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    internal static extern int GetLastTelemetryErrorMessage([Out] byte[]? buf, int bufSize); // 9

    [DllImport(DLL, CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static extern bool GetTelemetryStatus(ref TelemetryStatus status); // 10
}

public enum GameId
{
    Unknown = 0,

    // Assetto Corsa 系列
    AssettoCorsa = 244210,
    ACC = 805550,
    ACRally = 3917090,
    Acevo = 3058630,

    // F1 系列
    F1_2022 = 1692250,
    F1_2023 = 2108330,
    F1_2024 = 2488620,
    F1_2025 = 3059520,

    // Forza 系列
    ForzaMotorsport = 2440510,
    ForzaHorizon4 = 1293830,
    ForzaHorizon5 = 1551360,
    ForzaHorizon6 = 2483190,

    // DiRT 系列
    Dirt4 = 421020,
    DirtRally2 = 690790,

    // rFactor / LMU
    RF2 = 365960,
    LMU = 2399420,

    // PCARS / AMS2
    PCars2 = 378860,
    PCars3 = 958400,
    AMS2 = 1066890,

    // WRC 系列
    WRC8 = 1004750,
    WRC9 = 1267540,
    WRC10 = 1462810,
    WRCGenerations = 1953520,
    EAWRC = 1849250,

    // 其他竞速
    IRacing = 266410,
    R3E = 211500,
    BeamNG = 284160,
    PMR = 299970,               // Project Motor Racing
    Rennsport = 2077750,
    Wreckfest2 = 1203190,

    // 模拟驾驶
    SCSEts2 = 227300,
    SCSAts = 270880,

    // 非 Steam
    RBR = 22,
    LFS = 25
}

internal static class ValidFlags
{
    public const ulong Throttle       = 1UL << 0;
    public const ulong Brake          = 1UL << 1;
    public const ulong Steer          = 1UL << 2;
    public const ulong Clutch         = 1UL << 3;
    public const ulong Gear           = 1UL << 4;
    public const ulong GearLabel      = 1UL << 5;
    public const ulong Speed          = 1UL << 6;
    public const ulong Rpm            = 1UL << 7;
    public const ulong MaxRpm         = 1UL << 8;
    public const ulong ShiftRpm       = 1UL << 9;
    public const ulong TyrePressure   = 1UL << 10;
    public const ulong TyreCoreTemp   = 1UL << 11;
    public const ulong TyreTempInner  = 1UL << 12;
    public const ulong TyreTempMiddle = 1UL << 13;
    public const ulong TyreTempOuter  = 1UL << 14;
    public const ulong TyreWear       = 1UL << 15;
    public const ulong BrakeTemp      = 1UL << 16;
    public const ulong WheelLocked    = 1UL << 17;
    public const ulong WheelSlipping  = 1UL << 18;
    public const ulong Fuel           = 1UL << 19;
    public const ulong FuelPct        = 1UL << 20;
    public const ulong WaterTemp      = 1UL << 21;
    public const ulong OilTemp        = 1UL << 22;
    public const ulong TurboPressure  = 1UL << 23;
    public const ulong ErsCharge      = 1UL << 24;
    public const ulong ErsDeploy      = 1UL << 25;
    public const ulong ErsRecovery    = 1UL << 26;
    public const ulong EngineRunning  = 1UL << 27;
    public const ulong Ignition       = 1UL << 28;
    public const ulong EnginePower    = 1UL << 29;
    public const ulong PitLimiter     = 1UL << 30;
    public const ulong InPits         = 1UL << 31;
    public const ulong TcActive       = 1UL << 32;
    public const ulong TcLevel        = 1UL << 33;
    public const ulong TcCut          = 1UL << 34;
    public const ulong AbsActive      = 1UL << 35;
    public const ulong AbsLevel       = 1UL << 36;
    public const ulong DrsAvailable   = 1UL << 37;
    public const ulong DrsActive      = 1UL << 38;
    public const ulong CurrentLapNum  = 1UL << 39;
    public const ulong TotalLaps      = 1UL << 40;
    public const ulong Position       = 1UL << 41;
    public const ulong CurrentLap     = 1UL << 42;
    public const ulong LastLap        = 1UL << 43;
    public const ulong BestLap        = 1UL << 44;
    public const ulong RaceFlag       = 1UL << 45;

    // 扩展字段（位 46–58）
    public const ulong Handbrake         = 1UL << 46;
    public const ulong BrakeBias         = 1UL << 47;
    public const ulong Differential      = 1UL << 48;
    public const ulong OilPressure       = 1UL << 49;
    public const ulong OvertakeActive    = 1UL << 50;
    public const ulong ErsDeployedLap    = 1UL << 51;
    public const ulong ErsHarvestedLap   = 1UL << 52;
    public const ulong Headlight         = 1UL << 53;
    public const ulong CurrentSector     = 1UL << 54;
    public const ulong DeltaToBest       = 1UL << 55;
    public const ulong EstimatedLap      = 1UL << 56;
    public const ulong GapAhead          = 1UL << 57;
    public const ulong GapBehind         = 1UL << 58;
    public const ulong OvertakeAvailable = 1UL << 59;
    public const ulong StraightModeAvailable = 1UL << 60;
    public const ulong StraightModeActive    = 1UL << 61;
}
```
