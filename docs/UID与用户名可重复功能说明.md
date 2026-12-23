# uid 与用户名可重复 · 功能更新说明

> 2026-10-20 · 基于《用户系统api文档》v1.0 之后的增量变更。完整字段与端点细节见 [用户系统api文档.md](./用户系统api文档.md)，本文只讲**这次改了什么、客户端要做什么**。
>
> **给做代码对比的人/AI**：本文与随附的全量文档为同一版本快照——**一切以随附全量文档为准**，本文只是差异说明。不要用历史留存的全量文档副本做对比基准。

## 一、功能概述

用户身份标识体系变更：

- 每个用户新增 **`uid`**：注册时服务端自动生成的 **8 位纯数字**（如 `"12345678"`），全局唯一，**不可指定、不可修改**，是账号的唯一标识
- **`username` 变为可重复的昵称**：不再全局唯一，仍可通过 update-me 修改；只用于展示
- **密码登录（`POST /api/auth/local`）仅支持邮箱**：`identifier` 传用户名一律返回 `AUTH_INVALID_CREDENTIALS`（用户名可重复后，按用户名查登录会产生歧义，已移除该方式）

## 二、响应字段变更（加性，向后兼容）

以下端点的响应 user 对象**新增 `uid` 字段**：

| 端点 | 变更 |
|------|------|
| `POST /api/auth/local/register-otp` | `data.user.uid` |
| `POST /api/auth/verify-otp` | `data.user.uid` |
| `POST /api/auth/local`（密码登录） | `data.user.uid` |
| `POST /api/auth/refresh-token` | `data.user.uid` |
| `POST /api/auth/change-password` | `data.user.uid` |
| `PUT /api/auth/update-me` | `data.uid` |
| `GET /api/users/me` | `data.uid`（非 private 字段，自动返回） |
| `POST /api/user-presets/import` | `data.owner.uid`（配合 `owner.username` 区分作者） |

- `uid` 是字符串类型（`"12345678"`），不是数字，注意反序列化别丢前导零语义
- 不处理该字段不影响现有功能；需要"区分用户/展示 ID"的场景直接取用

## 三、行为变更（破坏性，需处理）

### 1. 密码登录仅支持邮箱

`POST /api/auth/local` 的 `identifier` **只认邮箱**。传用户名登录返回：

```json
{ "success": false, "error": { "status": 400, "code": "AUTH_INVALID_CREDENTIALS", "message": "邮箱或密码错误" } }
```

新错误码 **`AUTH_INVALID_CREDENTIALS`**（400）：邮箱未注册 / 传用户名作 identifier / 密码错误，三者**统一返回**（防账号枚举）。客户端登录页应把输入框明确为"邮箱"。

另：未激活账号密码登录现在返回 `AUTH_USER_NOT_ACTIVATED`（与验证码登录语义对齐）。

### 2. 错误码 `AUTH_USERNAME_TAKEN` 移除

注册与改用户名**不再返回** `AUTH_USERNAME_TAKEN`（用户名可重复，无占用检查）。客户端应删掉对应的"用户名已被占用"分支与 UI 提示。

### 3. JWT 语义增强（无需处理，知悉即可）

密码登录签发的 JWT 现在也带 `token_version`——改密/重置密码后，密码登录拿到的旧 JWT 与其他登录方式一样立即作废（401 后走统一的全局登出逻辑）。

## 四、文档勘误（重要，请核对——不是 API 变更）

随附全量文档修正了两处**示例错误**。**实际 API 行为从未变过**，只是旧版示例写错了。如果你当时的代码是按旧示例写的，请核对是否已存在隐患（这不是本次要改的东西）：

1. `POST /api/auth/local` 响应的 user **一直有 `publishedAt`** 字段（旧示例漏写）。v5 恒返回，可忽略
2. `GET /api/users/me` 默认响应（不带 populate）**没有** `image` / `role` / `user_profile` 等关联字段——这些 key 整个不出现（不是 `null`），需 populate 才返回。旧示例把它们写进默认响应是错的。若客户端反序列化假设 `image` 或 `role` 必存在，属于按错误文档写出的潜在 bug，请顺带检查

## 五、明确不变的部分（防止对比时误改）

- 所有端点的**请求体零变化**：register 仍传 `email + username + password`；`/auth/local` 仍传 `identifier + password`（只是 identifier 只认邮箱了）
- username 格式/长度校验不变（2-20 字符，中文/字母/数字/下划线/连字符）
- **`AUTH_WRONG_PASSWORD` 保留且语义不变，别动**——它是"修改密码时原密码错误"（已登录场景，可明说）；新码 `AUTH_INVALID_CREDENTIALS` 是"登录失败"（未认证场景，统一模糊防枚举）。两者都是 400 但场景不同，勿混淆
- **`uid` 不在 JWT payload 里**（payload 仍是 `id + token_version`），uid 只能从各接口响应获取，不要尝试解 token
- User 现有三种 ID，用途分工不变 + 新增：`id`（数字主键，内部标识，照旧）、`documentId`（Strapi 文档 ID，与用户系统流程无关，照旧）、`uid`（新增，**需要对外展示唯一标识时用它**，如个人主页、预设作者）
- 错误响应结构、限流策略（429 / `retry_after`）、token_version 作废机制、401 全局拦截约定均不变

## 六、客户端接入清单

- [ ] 登录页：密码登录输入框明确为**邮箱**，移除"可用用户名登录"的提示与逻辑
- [ ] 登录失败处理：新增 `AUTH_INVALID_CREDENTIALS` 分支（提示"邮箱或密码错误"）；删除 `AUTH_USERNAME_TAKEN` 相关处理
- [ ] 用户模型：新增 `uid` 字段（string），从注册/激活/登录响应中保存
- [ ] 展示唯一 ID 的场景（个人主页、预设作者标注等）改用 `uid`；`username` 仅作昵称展示
- [ ] 预设导入：`owner` 新增 `uid`，需要唯一区分作者时用它，不要用 `username` 做相等判断
- [ ] 注册/改用户名表单：移除"用户名已占用"的错误提示与重名校验逻辑
