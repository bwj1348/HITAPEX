# 客户端安装包 API 文档

版本：v1.0 · 更新日期：2026-11-12

本文说明客户端检测更新时如何查询推荐版本、获取更新日志和安装包，以及校验下载文件。第 6 节提供 Apifox 实测响应。

## 1. 功能约定

- 使用现有列表接口 `/api/client-installers`，通过 `is_recommended` 筛选推荐版本。
- 默认查询已发布内容，无须传入 `status=published`。保存草稿不会直接改变已发布结果。
- 推荐版本由后台指定，不保证是所有版本中版本号最大的一个。
- 当前人工保证每次查询最多匹配一个已发布推荐版本，允许没有推荐；接口暂未实现重复推荐检测。
- 后端提供推荐目标，客户端根据本地版本判断是否需要更新。当前不通过此接口执行强制更新或自动降级。

## 2. 请求与查询条件

```http
GET /api/client-installers?filters[is_recommended][$eq]=true&populate[installer]=true
Authorization: Bearer <客户端应用API令牌>
```

服务地址使用当前环境的后端站点地址。认证使用应用 API Token，与用户是否登录无关；GET 请求无请求体，筛选条件放在 URL Query 中。

在 Apifox 的 Params 中填写：

| 参数名 | 值 | 说明 |
| --- | --- | --- |
| `filters[is_recommended][$eq]` | `true` | 仅查询推荐版本，检测更新时需要 |
| `populate[installer]` | `true` | 加载安装包文件对象，包含下载地址和 SHA-256 |
| `locale` | 后端提供的语言代码 | 可选；指定版本记录及日志的语言，不传时使用后端默认语言 |

`$eq` 表示等于。直接传 `is_recommended=true` 不等同于上述 Strapi 筛选条件；省略推荐筛选会查询到其他已发布版本。

需要指定语言时：

```http
GET /api/client-installers?filters[is_recommended][$eq]=true&populate[installer]=true&locale=<locale>
```

当前类型启用了多语言，查询结果取决于所选语言中已发布的记录。接口不自动跨语言补齐记录或日志。

该接口返回分页列表，当前默认每页 25 条。检测更新时保持默认分页并读取 `meta.pagination.total`，不设置每页仅一条或直接取第一条，以免忽略重复推荐配置。

## 3. 返回字段

成功响应使用统一格式，`data` 始终是列表，文件字段 `installer` 则是单个对象。

| 路径 | 类型 | 说明 |
| --- | --- | --- |
| `success` | boolean | 成功时为 `true` |
| `data` | array | 当前页匹配的推荐版本列表 |
| `meta.pagination` | object | 包含 `page`、`pageSize`、`pageCount`、`total` |
| `message` | string | 请求提示文本 |
| `data[].documentId` | string | 版本记录的文档标识 |
| `data[].version` | string | 推荐版本号 |
| `data[].log` | string / null | 当前语言的更新日志，富文本字符串；也可能为空字符串 |
| `data[].is_recommended` | boolean | 使用上述推荐筛选时为 `true` |
| `data[].locale` | string | 当前记录的语言代码 |
| `data[].installer` | object / null | 安装包文件对象，需要 `populate[installer]` 才加载 |

`installer` 中客户端主要使用：

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `name` | string | 安装包文件名 |
| `ext` | string / null | 文件扩展名 |
| `mime` | string | 文件 MIME 类型 |
| `size` | number | 媒体库文件大小，单位 KB，不是字节数 |
| `url` | string | 文件下载地址，可为相对或绝对地址 |
| `sha256` | string / null | 文件原始字节的 SHA-256，由 64 个小写十六进制字符组成；null 表示尚未生成 |

`installer` 不使用 `[0]` 取值。媒体对象已有的 `hash` 用于文件命名，不作为 SHA-256 校验值。

## 4. 版本判断、下载与校验

先根据查询结果判断是否继续：

| 查询结果 | 客户端处理 |
| --- | --- |
| 没有匹配记录，`total` 为 0 | 当前没有可提供的推荐版本，结束本次检查；不据此认定本地已经是最新版本 |
| 只有一条匹配记录 | 读取 `version`，按客户端约定的版本比较规则与本地版本比较 |
| 多条匹配记录，`total` 大于 1 | 作为推荐配置异常处理，停止本次更新，不随意取第一条；接口本身仍可能返回 HTTP 200 |

推荐版本高于本地版本时提供更新；相同则无须更新，低于本地版本时保持当前版本，不自动降级。版本号不要按普通字符串字典顺序比较，例如 `1.10` 与 `1.9`。

需要更新时：读取 `installer.url` → 下载文件 → 校验 SHA-256 → 校验通过后执行安装流程。

- `url` 为完整的 `https://...` 或 `http://...` 地址时，直接使用。
- `url` 为 `/uploads/...` 时，相对于后端站点根地址解析，不能拼接 `/api`。
- 文件下载是独立的 GET 请求，返回文件原始内容，不使用列表接口的 `success/data` 包装。
- 客户端对下载文件的原始字节计算 SHA-256，与 `installer.sha256` 比较。一致后才允许使用安装包；不一致应停止并提示重新下载，缺少校验值时也应停止使用该文件。
- 安装包字段为空、下载失败或校验失败时，均不能继续执行安装。

## 5. 请求失败

失败时读取 `error.code` 等错误信息，不将请求失败当作没有推荐或已经是最新版本。

| HTTP 状态 | 错误码 | 说明 |
| --- | --- | --- |
| 400 | `SYSTEM_VALIDATION_ERROR` | 查询参数不合法，检查 filters、populate 等参数 |
| 401 / 403 | `SYSTEM_UNAUTHORIZED` | 认证或访问授权失败 |
| 429 | `SYSTEM_RATE_LIMITED` | 请求过于频繁，按 `Retry-After` 延后请求 |
| 500 | `SYSTEM_INTERNAL` | 服务端异常，稍后重试 |

文件下载失败按下载请求本身处理，其响应不保证使用 `/api` 的错误包装。

## 6. 实测响应

以下为推荐版本查询的 Apifox 实测成功响应，加载了 `installer`。本次返回一条 `zh-Hans` 语言的推荐记录，安装包文件对象中包含 `sha256`。

```json
{
    "success": true,
    "data": [
        {
            "id": 13,
            "documentId": "x636isbvn4vqjx6xcce65f2g",
            "log": "歪比巴卜\n歪比歪比\n哇哇哦！",
            "version": "2.0.0",
            "createdAt": "2026-10-16T07:36:02.235Z",
            "updatedAt": "2026-11-12T08:02:48.877Z",
            "publishedAt": "2026-11-12T08:02:48.890Z",
            "locale": "zh-Hans",
            "is_recommended": true,
            "installer": {
                "id": 181,
                "documentId": "vznorx7u3odidf52sz3gid2n",
                "name": "HITAPEX_Setup(2).exe",
                "alternativeText": null,
                "caption": null,
                "width": null,
                "height": null,
                "formats": null,
                "hash": "HITAPEX_Setup_2_3a33c869b8",
                "ext": ".exe",
                "mime": "application/x-msdownload",
                "size": 260161.94,
                "url": "/uploads/HITAPEX_Setup_2_3a33c869b8.exe",
                "previewUrl": null,
                "provider": "local",
                "provider_metadata": null,
                "createdAt": "2026-10-16T08:20:38.691Z",
                "updatedAt": "2026-11-12T06:49:49.611Z",
                "publishedAt": "2026-10-16T08:20:38.691Z",
                "sha256": "7bb318015659da439b91dd97ff78ac22bb42f04d0aed31e78e87d29863c047d9"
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
