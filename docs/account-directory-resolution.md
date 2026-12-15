# 微信 4.x 账号目录解析与老账号兼容修复记录

> 适用：完整 SDK（数据库读取 / 热同步）。社区版只做 UI 自动化时通常不需要关心本文。
>
> 一句话结论：**微信 4.x 的账号目录名是 `<contact.username>_<4位数据后缀>`，不是“微信号（alias）_后缀”。** 普通账号的 `username` 是 `wxid_...`，但老账号或特殊账号的 `username` 可能是非 `wxid_` 的自定义字符串。

---

## 1. 背景：目录名到底由什么决定

微信 4.x 的存储结构通常是：

```text
<存储根目录>\<账号目录>\db_storage\
```

例如：

```text
D:\xwechat_files\wxid_example_abcd\db_storage
```

旧版 SDK 对账号目录名的理解是：不是 `wxid_*`，就是 `<微信号>_<4位后缀>`。这个假设在老账号上不成立。

真实数据里可以看到这样的账号目录：

```text
<存储根目录>\legacy-user_c6ed\db_storage
```

对应的 `contact.db` 自身行可能是：

| 字段 | 示例值 | 说明 |
|---|---|---|
| `username` | `legacy-user` | 账号在微信数据库里的真实 username |
| `alias` | `alias_demo` | 用户设置的微信号 |
| `nick_name` | `nick_demo` | 当前昵称 |

也就是说：

- 目录前缀 `legacy-user` 是 **`contact.username`**；
- 它既不是 `alias`，也不是 `nick_name`；
- 它不一定以 `wxid_` 开头；
- 中间表里的 `FromWechatWxId` 实际应该填这个 `contact.username`。名字叫 `WxId`，但它的值是账号的 `username`，不能假设一定是 `wxid_...`。

> 另外，`WeChatStorageRoot` 要填的是**存储根目录**，不要填成某个账号目录，例如不要填 `...\xwechat_files\account_xxxx`。账号目录由 SDK 从根目录自动发现。

---

## 2. 故障现象与排查过程

### 2.1 第一层问题：账号目录根本没被发现

旧实现会在发现账号目录时先按名字过滤：

- 只认 `wxid_*`；
- 或只认纯字母数字前缀的 `<alias>_<4位hex>`。

客户账号目录前缀包含 `-` / `_`，在“名称过滤”阶段就被跳过，最终报：

```text
未在 ...\xwechat_files 找到 db_storage / wxid_* 账号目录
```

于是后面虽然 PID 正确，也根本没有机会进入 PID 选号逻辑。这是第一个坑：**目录发现不应该先卡名称正则，应该先按结构判断（子目录存在 `db_storage`），名称留到拿到目录之后再解析。**

### 2.2 第二层问题：密钥取到了，但自身 username 解析失败

第一轮修复后，日志变成：

```text
解析到 db_storage
密钥逐库校验通过：31 个数据库全部可读
未从 contact.db 解析到本账号真实 wxid，已跳过数据库读取引擎
```

也就是说：

- `db_storage` 已经定位正确；
- 密钥也已经恢复；
- 但 `UserName` 为空，数据库读取和热同步仍然被跳过；
- 下游出现大量 `fromWechatWxId 不能为空`。

**关键教训：账号目录能找到 / 密钥能取到，不代表账号自身 username 已经解析出来，这是两个独立的阶段。**

### 2.3 独立诊断探针

为了确认 `contact.db` 里自身行到底长什么样，完整 SDK 仓库增加了一个独立诊断探针：

```text
WeChatAuto4_X/Diagnostics/WeChatAccountProbe
```

这个探针：

- 不执行 UI 自动化，不点微信窗口；
- 只使用存储根目录，不写死账号目录名；
- 可以从运行中的微信进程恢复密钥（只读进程内存）；
- 打开（并可选导出）解密后的 `contact.db`；
- 输出自身行候选、表结构、行数、`local_type` 分布、匹配阶段和放宽探查结果。

探针最终定位到：自身行的 `username` 就是目录前缀，`alias` 和 `nick_name` 都是另外的值。

---

## 3. 修复方案

### 3.1 账号目录发现先按结构，不先按名字

- 根目录下只要子目录包含 `db_storage`，就作为候选账号目录；
- 目录名解析放到候选目录拿到之后；
- 发现阶段不再要求名字以 `wxid_` 开头。

### 3.2 目录名解析支持自定义 username

- 在最后一个 `_` 处拆出前缀和 `<4位hex>` 后缀，前缀允许合法的 `-` / `_`；
- `wxid_*` 目录保持原逻辑：直接取前缀作为 username；
- 自定义前缀目录不再直接当成 alias/nickname，而是进入 `contact.db` 确认。

### 3.3 自身 username 的匹配顺序

对非 `wxid_*` 账号目录，按以下顺序在 `contact` 表中唯一定位：

1. UIA 读取到的微信号（alias）：按 `alias` 匹配；
2. UIA 读取到的昵称：按 `nick_name` 匹配（必须唯一）；
3. 目录前缀：按 `username` 直接匹配（必须唯一）。

匹配时**不能再要求 `username LIKE 'wxid_%'`**，因为老账号的 `username` 可能就是非 `wxid_` 的自定义字符串。

**重要约束：目录前缀只参与 `username` 匹配，不参与 `alias` / `nick_name` 匹配。** 否则如果某个好友的 alias/nickname 恰好等于本账号的 `username`，可能先误命中好友。

### 3.4 唯一性仍然保留

- alias 命中多行：返回 `null`，不猜；
- nickname 命中多行：返回 `null`，不猜；
- username 命中多行：返回 `null`，不猜；
- 没有唯一可信的结果时，宁可不启动数据库读取引擎，也不要写错账号归属。

### 3.5 对普通账号零影响

- `wxid_*` 目录仍然直接从目录名取 username，不查 `contact.db`；
- 普通账号不会增加额外查询，也不会改变既有 `FromWechatWxId`；
- 新增的延迟解析只发生在自定义目录（非 `wxid_*`）上。

---

## 4. 踩坑清单

1. **只认 `wxid_*` 或简单字母数字前缀正则**
   - 老账号目录前缀可能包含 `-` / `_`，或本身就是非 `wxid_` 的 `username`；
   - 不能只看名字就决定目录是否合法。

2. **把目录前缀当成“微信号（alias）”**
   - 真实例子表明前缀是 `contact.username`；
   - `alias` 是另一个字段，`nick_name` 又是另一个字段。

3. **默认 `contact.username` 一定以 `wxid_` 开头**
   - 普通账号如此，老账号/特殊账号不一定；
   - 加 `username LIKE 'wxid_%'` 会把自身行直接过滤掉。

4. **以为 `id=1` 一定是自己**
   - 实际 `id=1` 可能是 `notifymessage` 等服务通知；
   - 不要靠行号猜自己，应该通过唯一匹配确认。

5. **把目录前缀放进 alias/nickname 选择器**
   - 如果好友的 alias/nickname 恰好等于本账号 username，会优先误命中好友；
   - 修复后目录前缀只用于 username 兜底匹配。

6. **在目录发现阶段按名称过滤**
   - 结构上明明是账号目录，却因为名字没匹配正则直接消失；
   - 应先按 `db_storage` 结构发现，再解析名字。

7. **把异常吞掉，只返回 `null`**
   - 日志无法区分“contact.db 打开失败 / 没有匹配 / 匹配有歧义”；
   - 诊断版应输出失败类型、匹配阶段和候选行信息。

8. **试图依赖 UI 自动化拿账号身份**
   - 账号目录用户名 / 密钥恢复不需要点微信界面；
   - 只在需要读库时使用根目录、PID/密钥和 `contact.db` 即可。

9. **把 `WeChatStorageRoot` 配置成账号目录**
   - 应配置存储根目录，例如 `D:\xwechat_files`；
   - 多账号共用同一个根目录。

10. **忽略数据敏感性**
    - 诊断探针导出的 `contact.db` 是解密后的联系人数据；
    - 仅用于排查，应只通过可信渠道交给开发/维护人员，不要随意传播。

---

## 5. 对原有功能的影响评估

| 场景 | 影响 |
|---|---|
| 普通 `wxid_*` 账号 | 行为不变：仍直接取目录前缀作为 username；不打开 `contact.db` 做判断 |
| 老账号 / 自定义 username 目录 | 从“无法发现/无法解析”变为可发现，并通过 `contact.db` 唯一确认自身 username |
| 多账号按 PID 选号 | 候选目录改为结构发现，老账号也能参与 PID 映射 |
| 中间表 `FromWechatWxId` | 对普通账号不变；对老账号现在是真实 `contact.username`（可能不是 `wxid_` 开头） |
| 错误提示 | 目录存在但无 `db_storage`、目录名无法识别等情况会给出更明确的提示 |
| 完整 SDK 公共 API | 增加 `TryGetOwnerWxId` / `TryGetOwnerWxIdWithDiagnostics`；`BuildAccountInfo` 对无法识别的名字不再直接抛异常，而是返回 `NameRecognized=false`，供上层选择如何报错 |
| 诊断探针 | 独立项目，不参与 SDK 主程序运行；社区版不包含该探针 |
| 打包 | 探针不在 WeChatAuto 的项目引用链中，不影响 SDK NuGet 包内容 |
| HTTP WebAPI 控制器 | 不需要改代码。控制器不直接解析账号目录；SSE 的 `wxid` 字段会使用修复后的 `UserName`（老账号可能是非 `wxid_` 的 username），`clientId` 路由仍按昵称 / 微信号匹配 |

---

## 6. 排查建议

遇到“根目录正确但账号解析失败”时，按顺序确认：

1. 配置的是不是**存储根目录**，不是某个账号目录；
2. 根目录下是否存在含 `db_storage` 的账号目录；
3. 账号目录名是否是 `<username>_<4位后缀>`（`username` 可能是非 `wxid_`）；
4. 是否能拿到正确的 PID（多账号时）；
5. 密钥恢复是否成功，`contact.db` 是否能打开；
6. `contact.db` 的自身行是否能用 UIA alias / nickname / 目录前缀唯一匹配；
7. 如果仍失败，收集诊断探针的输出和 `contact.db` 做进一步分析。

诊断日志中建议重点看这些关键词：

```text
[账号诊断] 目录=...
[账号诊断] 匹配选择器：alias=[...] nickname=[...]
[账号诊断] 阶段2 ...
[账号诊断] 阶段3 ...
[账号诊断] 阶段4 username=...
[账号诊断] 命中 username=...
[账号诊断] 未能从 contact.db 解析到真实 wxid
```

---

## 7. 验证记录

- 账号目录 / 自身 username 解析相关单元测试：**17 个全部通过**；
- 覆盖场景：
  - `wxid_*` 目录；
  - 含 `-` / `_` 的目录前缀；
  - 非 `wxid_` 自身 username；
  - alias / nickname / username 三种匹配；
  - 好友 alias 与目录前缀相同时不误命中；
  - 同名歧义返回 `null`；
  - 明文 / 加密 `contact.db`；
  - 目录发现和诊断错误信息；
  - `wxid_*` 目录不依赖 `contact.db` 的回归。
- 完整解决方案 Debug 构建通过，0 个错误。

---

## 8. 相关代码位置（完整 SDK 仓库）

```text
WeChatAuto4_X/WeChatAuto/DataBase_SDK/Core/WxWinKey.Accounts.cs
WeChatAuto4_X/WeChatAuto/DataBase_SDK/Core/WxWinKey.Owner.cs
WeChatAuto4_X/WeChatAuto/DataBase_SDK/WeChatKeyRecovery.cs
WeChatAuto4_X/WeChatAuto/Components/WeChatClient_Vip.cs
WeChatAuto4_X/WeChatAuto.Tests/DataBase/AccountDirectoryResolutionTests.cs
WeChatAuto4_X/Diagnostics/WeChatAccountProbe
```

首次上线遇到老账号目录解析问题的用户，建议直接升级到包含本次修复的完整 SDK 版本。普通 `wxid_*` 账号无需修改配置。
