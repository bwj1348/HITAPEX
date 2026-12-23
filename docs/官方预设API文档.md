# 官方预设 API 文档

版本：v1.1 · 更新日期：2026-11-12

本文说明官方预设的列表查询、游戏和设备筛选、分页，以及预设 JSON 文件的获取方式。第 7 节提供 HTTP 实测响应。

## 1. 接入变化与功能约定

与原先直接读取 `name` 和 `config_data` 的方式相比：

- 预设内容从 `config_data` JSON 字段改为 `preset_file` 单文件字段。列表返回文件信息，客户端需下载文件后解析 JSON。
- 预设可以关联一个设备、多个游戏，支持通过关联游戏的 `steam_id`、关联设备的 `vid` 和 `pid` 查询。
- 列表接口路径仍为 `/api/device-presets`。不带筛选条件时查询全部已发布官方预设，但结果仍分页，需逐页获取。

文件内容原样提供，文件内部的参数结构由客户端约定。查询依据是后台维护的设备、游戏关联，不会自动读取 JSON 内的游戏或设备信息来筛选。

## 2. 请求与认证

```http
GET /api/device-presets
Authorization: Bearer <客户端应用API令牌>
```

| 项目 | 约定 |
| --- | --- |
| 服务地址 | 使用当前环境的后端站点地址，例如 `http://192.168.1.214:1337` |
| 认证 | 使用“客户端应用”API Token，与用户是否登录无关 |
| 请求体 | 无，参数放在 URL Query 中 |
| 发布状态 | 默认查询已发布内容，无须传入 `status=published` |
| 文件信息 | 添加 `populate[preset_file]=true` |

## 3. 查询方式

以下示例中的 `<steam_id>`、`<vid>`、`<pid>` 替换为实际值。参数值需进行 URL 编码；在 Apifox 的 Params 中填写即可。

### 3.1 查询全部已发布预设

```http
GET /api/device-presets?populate[preset_file]=true
```

返回当前页的预设及其文件信息。

### 3.2 按游戏 steam_id 筛选

```http
GET /api/device-presets?filters[games][steam_id][$eq]=<steam_id>&populate[preset_file]=true
```

预设关联的游戏中，只要包含该 `steam_id` 对应的游戏，即可匹配。无须先查询游戏的 `documentId`。

### 3.3 按设备 VID、PID 筛选

```http
GET /api/device-presets?filters[device][vid][$eq]=<vid>&filters[device][pid][$eq]=<pid>&populate[preset_file]=true
```

关联设备的 VID、PID 必须同时匹配。参数按后台保存的字符串值填写，保留原有前缀和补零，不自行转换进制。

### 3.4 同时按游戏和设备筛选

```http
GET /api/device-presets?filters[games][steam_id][$eq]=<steam_id>&filters[device][vid][$eq]=<vid>&filters[device][pid][$eq]=<pid>&populate[preset_file]=true
```

三个筛选条件同时生效，得到适用于指定游戏和指定设备的官方预设。

### 3.5 查询参数汇总

| 参数名 | 值示例 | 用途 |
| --- | --- | --- |
| `status` | `published` | 查询已发布内容 |
| `filters[games][steam_id][$eq]` | `6` | 按关联游戏的 `steam_id` 等值筛选 |
| `filters[device][vid][$eq]` | 实际 VID | 按关联设备的 VID 等值筛选 |
| `filters[device][pid][$eq]` | 实际 PID | 按关联设备的 PID 等值筛选 |
| `populate[preset_file]` | `true` | 加载文件信息，下载预设时需要 |

`$eq` 表示等于。不能直接用 `steam_id=6`、`vid=...` 或 `pid=...` 代替上述关联筛选参数。不传游戏、设备条件时，不按该条件筛选。

## 4. 分页

所有查询方式均支持分页。当前默认每页 25 条，每页最多 100 条，页码从 1 开始。

| 参数名 | 示例值 | 说明 |
| --- | --- | --- |
| `pagination[page]` | `1` | 当前页码 |
| `pagination[pageSize]` | `100` | 每页数量 |
| `pagination[withCount]` | `true` | 返回分页总数信息，当前默认开启 |
| `sort[0]` | `documentId:asc` | 按文档标识排序，逐页获取时保持相同排序 |

例如分页获取全部预设：

```http
GET /api/device-presets?status=published&populate[preset_file]=true&pagination[page]=1&pagination[pageSize]=100&sort[0]=documentId:asc
```

读取 `meta.pagination.pageCount`，依次查询后续页。筛选条件、加载字段、每页数量和排序保持一致，只递增 `pagination[page]`。不应把第一次请求的 `data` 当作全部预设。

## 5. 返回字段与文件下载

### 5.1 列表字段

以下说明用于解释字段；完整响应报文见第 7 节。

| 路径 | 类型 | 说明 |
| --- | --- | --- |
| `success` | boolean | 查询成功时为 `true` |
| `data` | array | 当前页的预设列表，没有匹配项时为空数组 |
| `meta.pagination` | object | 页码、每页数量、总页数和总条数 |
| `message` | string | 请求提示文本 |
| `data[].documentId` | string | 预设文档标识 |
| `data[].name` | string / null | 后台填写的预设名称 |
| `data[].preset_file` | object / null | 单个文件对象，需要 `populate[preset_file]` 才加载 |

文件对象中客户端主要使用：

| 字段 | 说明 |
| --- | --- |
| `name` | 文件名 |
| `ext` | 文件扩展名 |
| `mime` | 文件 MIME 类型 |
| `size` | 媒体库文件大小，单位 KB，不是字节数 |
| `url` | 文件下载地址 |
| `sha256` | 文件原始字节的 SHA-256，由 64 个小写十六进制字符组成；null 表示尚未生成 |

`preset_file` 是单个对象，不使用 `[0]` 取值。旧的 `config_data` 字段已移除。

### 5.2 下载与解析

客户端流程为：查询列表 → 读取每个预设的 `preset_file.url` → 下载所需文件 → 校验 SHA-256 → 按 JSON 解析文件内容。

客户端对下载文件的原始字节计算 SHA-256，与 `preset_file.sha256` 比较，一致后才解析和应用预设。不要先解析或重新序列化 JSON 再计算；校验不一致应停止并提示重新下载，缺少校验值时也应停止使用该文件。媒体对象已有的 `hash` 不用于此校验。

- `url` 为完整的 `https://...` 或 `http://...` 地址时，直接使用。
- `url` 为 `/uploads/...` 时，相对于后端站点根地址解析。例如后端为 `https://example.com`，则下载地址为 `https://example.com/uploads/...`，不能拼接成 `/api/uploads/...`。

文件下载是独立的 GET 请求，响应是文件原始内容，不套用列表接口的 `success/data` 包装。当前本机默认媒体地址可直接访问，无须用户登录。文件解析失败应按预设加载失败处理，不能将列表查询成功视为文件内容已经可用。

## 6. 空结果与请求失败

没有匹配预设时，列表请求成功，`data` 为空数组。客户端可展示“暂无可用官方预设”。

| HTTP 状态 | 错误码 | 说明 |
| --- | --- | --- |
| 400 | `SYSTEM_VALIDATION_ERROR` | 查询参数不合法，检查 filters、populate 和分页参数 |
| 401 / 403 | `SYSTEM_UNAUTHORIZED` | 认证或访问授权失败，联系后端核对应用令牌 |
| 429 | `SYSTEM_RATE_LIMITED` | 请求过于频繁，按 `Retry-After` 延后请求 |
| 500 | `SYSTEM_INTERNAL` | 服务端异常，稍后重试 |

列表请求失败时读取 `error.code` 等错误信息，不将失败当作空列表。文件下载失败按下载请求本身处理，其响应不保证使用 `/api` 的错误包装。

## 7. 实测响应

以下为 2026-11-12 的 HTTP 实测响应，加载了 `preset_file`，测试记录及附件已清理，仅用于说明结构。设备、游戏筛选条件只影响匹配条目及分页数值，不改变返回字段结构。

```json
{
    "success": true,
    "data": [
        {
            "id": 66,
            "documentId": "ubwv8vo369qu1zzfg61fbcyj",
            "createdAt": "2026-11-12T06:50:18.457Z",
            "updatedAt": "2026-11-12T06:50:18.457Z",
            "publishedAt": "2026-11-12T06:50:18.468Z",
            "name": "SHA-256 测试预设",
            "preset_file": {
                "id": 206,
                "documentId": "jdfn05qjt40p3vr6beb6l8oc",
                "name": "sha256-08ab2479-ec04-4092-ada3-96b583deb95b.json",
                "alternativeText": null,
                "caption": null,
                "width": null,
                "height": null,
                "formats": null,
                "hash": "sha256_08ab2479_ec04_4092_ada3_96b583deb95b_c812a87054",
                "ext": ".json",
                "mime": "application/json",
                "size": 0.04,
                "url": "/uploads/sha256_08ab2479_ec04_4092_ada3_96b583deb95b_c812a87054.json",
                "previewUrl": null,
                "provider": "local",
                "provider_metadata": null,
                "createdAt": "2026-11-12T06:50:18.256Z",
                "updatedAt": "2026-11-12T06:50:18.256Z",
                "publishedAt": "2026-11-12T06:50:18.256Z",
                "sha256": "a395799391148fab9f39a24fe7705329c4e2850dfac0dc999f14e0360566fdc6"
            }
        }
    ],
    "meta": {
        "pagination": {
            "page": 1,
            "pageSize": 25,
            "pageCount": 1,
            "total": 1
        }
    },
    "message": "请求成功"
}
```
