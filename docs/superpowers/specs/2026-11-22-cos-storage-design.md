# COS 存储迁移设计（2026-11-22）

## 意图与动因

QQCPA 的文件存储从「FileServer 本机磁盘 + FTP」迁移到腾讯云 COS 存储桶
`qqcpa-1253429497`（地域 `ap-beijing`），根前缀 `QQCPA/`。目的：文件不再依赖单机磁盘、
统一云端存储。同时把老系统文件（已在 `Oldsagelight/全企新系统/Upload/`）迁移到
`QQCPA/` 专属目录。

## 已确认的决策（来自用户）

1. **架构 B**：客户端不直连 COS；FileServer 作为唯一 COS 访问方（密钥不下发客户端）。
   客户端与 FileServer 之间的协议（HTTP 分块上传、SignalR、下载端点）不变。
2. **双写**：新上传的文件写 COS（主）**同时**在本地磁盘（原 FTP/聊天/项目文件根目录）
   保留一份灾备副本。FTP 服务器继续运行，FTP 通道不删。
3. **老文件只迁 COS**，不落本地 FTP。
4. **读源是 COS**：下载、exists、列目录一律查 COS；本地副本不参与读路径。
5. 新 QQCPA 数据库中老系统记录**已迁移完成**（QQCPA.MigrationTool 做过），DB 中的路径
   指向 MigrationTool 产出的布局——COS 布局必须严格对齐该布局。
7. 本地三个根目录（Chat/ProjectFiles/Files）里的现有文件是**测试文件**，不回填 COS，
   切换后不可见即接受。
8. 切换方式：**统一停机更新**——停所有客户端、更新到新版后一起切，无需灰度兼容代码。
9. 密钥沿用现有（用户确认权限够用；用户已在对话中提供，存 appsettings.local.json）。
6. COS SDK：`Tencent.QCloud.Cos.Sdk` 5.4.51（已装在 QQCPA.csproj；FileServer 需新增同样引用）。
   Region：`ap-beijing`。

## 目标 / 非目标 / 反目标

**目标**
- 聊天、项目文件、知识库、个人文件四个域的新上传全部落 COS `QQCPA/` 前缀下。
- 客户端聊天/项目文件域零改动；知识库 FTP 通道改走 HTTP。
- 老系统 COS 文件按既有映射迁到 `QQCPA/`，可对账、可重跑（幂等）。
- COS 密钥不入 git（appsettings.local.json，已有 DingTalk secret 先例）。

**非目标**
- 不删 FTP 服务器与 FTP 通道；不做本地→COS 的存量回填（本地根目录现有文件均为
  测试文件，切换后不可见已由用户接受；本次只迁老系统 COS 文件）。
- 客户端不做 COS 直传/预签名 URL。

**反目标**
- 密钥出现在任何入库文件或客户端配置中。
- 下载/列举语义回归（断点续传、批量 exists 容错、空目录可见性）。

## COS 键布局（与现有 DB 路径严格对齐）

镜像现有三个本地物理根，仅换前缀 `QQCPA/`：

| 域 | COS 键 | 现有本地根（灾备副本落点） |
|---|---|---|
| 聊天 | `QQCPA/Chat/{projectId}/{rel}` | `C:\QQCPA_ChatFiles\{projectId}\{rel}` |
| 项目文件 | `QQCPA/ProjectFiles/{projectId}/{rel}` | `C:\QQCPA_ProjectFiles\{projectId}\{rel}` |
| 知识库 | `QQCPA/Knowledge/File/ServiceSystem/...` | FTP 根（默认 `C:\QQCPA_Files`）同树 |
| 个人文件 | `QQCPA/MyFiles/{userId}/{name}` | FTP 根同树 |
| 老文件迁移落点 | `QQCPA/ProjectFiles/{项目ID}/历史文件/{分类}/`、`QQCPA/Knowledge/...`、`QQCPA/Legacy/{分支}/`、`QQCPA/ProjectFiles/_orphan/...` | 无本地副本 |

老系统源：`Oldsagelight/全企新系统/Upload/`，沿用 MigrationTool 映射规则
（`Upload\Project\Project\{分类}\{id}\` → 项目 ID 解析后落项目目录，孤儿落 `_orphan`；
`Upload\Knowledge` → Knowledge 根；其余顶层分支 → `QQCPA/Legacy/{分支}/`）。

## 方案选择

- **A：客户端直连 COS**（SDK 装客户端、密钥进客户端配置）——否决：密钥可被反编译提取；
  每台客户机需出公网；客户端改动面大。
- **B（选定）：FileServer 代理**——客户端协议不变；`ChatUploadService` 存储层换 COS；
  知识库 FTP 客户端代码改走已有 HTTP 知识库端点；密钥仅在 FileServer。
- 预签名 URL 方案未单独评估：属 A 的变体（密钥仍在服务端、客户端拿 URL 直传桶），
  双写需求使其复杂化（预签名直传无法同步落本地副本），并入 A 一并否决。

## 架构与组件设计

### 1. `CosStorageService`（QQCPA.FileServer 新增）

封装 COSClient（单例）：
- `PutAsync(key, Stream)` / `GetObjectStream(key)` / `HeadExists(key)`
- `ListAsync(prefix, max)`（含 CommonPrefixes）
- `DeleteAsync(key)` / `DeletePrefixAsync(prefix)`
- `ServerSideCopyAsync(sourceKey, destKey)`（迁移工具用）
- 配置：`Cos:Bucket=qqcpa-1253429497`、`Cos:Region=ap-beijing`、
  `Cos:SecretId`、`Cos:SecretKey`（后者只在 appsettings.local.json）。
- 失败重试策略：COS SDK 自带的重试 + 幂等键（同 key 重 PUT 覆盖）。

### 2. `ChatUploadService` 存储层改造

- **分片临时文件仍在本地磁盘**（`_temp/{uploadId}.part`）：续传/offset 校验依赖本地
  文件长度，协议不动。
- **`Complete`（两个重载）改为双写**：先 `PutAsync` 上传 COS（主），成功后把 .part 移动
  到本地最终路径（灾备副本，沿用现有 File.Move）。COS 失败 → 整个 Complete 失败，
  客户端重试（幂等：uploadId 确定性，重试会重建 .part——注意：本地 .part 已被消费时
  按现协议即 FileNotFound，客户端整档重传，与现状语义一致，不改）。
- **下载端点**：从 COS 流式读取（`Results.Stream(...)`）。**Range 必须支持**：客户端
  `ChatFolderDownloader` 的文件夹下载对 `.part` 断点续传依赖 HTTP Range，且验收项含
  断点续传。实现：解析 Range 头转成 COS Get 的 range 参数，透传 206/416 语义。
- **`FileExists`/`GetExisting`（批量，≤20000 条）**：不再逐条 HeadObject（20000 次
  请求不可接受）；改为对每个请求路径的父前缀做 ListObjects 汇总判断，或一次性
  ListPrefix 全量缓存。实现细节留构建者，验收标准：单批 20000 条的 exists 调用
  在秒级返回。
- **`ListFiles`**：改用 COS ListObjects（delimiter='/' 模拟目录）；`ChatFolderDir`
  来自 CommonPrefixes；目录 mtime 无对应物，返回 null（record 字段本就可空）。
- **mkdir**：COS 无目录。写 0 字节对象 `{rel}/`（尾斜杠约定，与腾讯控制台建目录
  行为一致）作为标记；ListFiles 的 files 枚举须过滤掉 `*​/` 结尾的标记对象。
- **`Delete`（项目文件域）**：删 COS 键（file）或前缀（folder，含删除 `dir/` 标记），
  同时尽力删除本地副本；kind 语义（file/folder/missing）不变，folder 计数用
  ListPrefix 结果。
- 空目录标记对象的键（`path/`）不得出现在下载与 exists 的可见文件里（过滤规则同上）。

### 3. 知识库/个人文件客户端改造（`QQCPA\Services\FileService.cs`）

- 删除 FluentFTP 依赖路径，改调 FileServer 已有的 `/api/knowledge/*` HTTP 端点
  （init/chunk/complete 分块上传；`/api/knowledge/files/{path}` 下载；exists/folder
  端点支撑重名检测）。
- `File_Management` 记录写入逻辑不变（Name/Path/FullPath 语义保留；FullPath 改存
  COS 风格路径或保留相对路径——构建者按现有消费方对 FullPath 的解析约定选择，
  保守做法是维持现状格式）。
- `CreateDirectoryAsync`/`DeleteDirectoryAsync` 走 HTTP 新端点（FileServer 需为
  knowledge 域补 mkdir/delete 端点，复用项目文件域实现）。
- 客户端不再需要 FtpHost/FtpPort/FtpUsername/FtpPassword 配置（可保留配置键但不再
  使用；FileServerBase 地址配置沿用现有聊天 HTTP 配置）。

### 4. 老系统 COS 文件迁移工具（新控制台项目 `QQCPA.CosMigrator`）

- 输入：源前缀 `Oldsagelight/全企新系统/Upload/`、目标前缀 `QQCPA/`、
  oldsagelightdb 连接串（sa/1qaz!QAZ，仅用于项目 ID 解析——复用 MigrationTool 的
  `ProjectPathResolver`/`ProjectLookup` 映射逻辑，可源码级复用或抽共享库）。
- **迁移清单以 COS 完整列举为准，老库（oldsagelightdb）为核对标准**（用户指定
  「以老库记载为准」）：逐对象列举源前缀并按映射规则分类迁移；迁移完成后对老库
  文件记录表（File_Management 的 Path+Name、Sys_MessageBoard 的 FilePath、
  Proj_ModifyReportLog 的 DocPath）逐条推算期望目标键并在 COS 上核对，未命中的
  全部进对账报告。COS 上存在但老库无记录的对象同样单列报告（散置根对象默认
  不拷贝）。
- 逐对象 **COS 服务端 CopyObject**（不经本机流量）+ 目标键对齐第 5 节布局。
- 幂等：目标键已存在且大小一致则跳过；可中断重跑。
- 产出对账报告（CSV：源键→目标键、大小、状态、孤儿明细），迁移后跑一轮
  「DB 路径 → COS 存在性」抽样核对（核对新 QQCPA DB 中 File_Management 等表的
  路径在 COS 上可命中）。
- 旧 `QQCPA.MigrationTool` 保留不动（本地磁盘时代工具，留作参考）。

### 5. 测试与验证

- FileServer 单元/集成测试：COS 层用真实桶的专用测试前缀（`QQCPA/_test/`，测完清理），
  或接口抽象后 fake；沿用现有 BackendSession/端点测试基建。
- 客户端 FileService 改造的测试沿用现有 UITests 模式（ChatUploadManagerTests 等
  先例）。
- 手工验收：上传→COS 控制台可见 + 本地副本可见；下载打开正常；断点续传；重名加
  (1)；空目录可见；删除后 COS 与本地都消失。
- 迁移工具先 dry-run 模式（只打印映射不拷贝）。

## 约束

- 密钥（SecretId/SecretKey）只进 FileServer 的 appsettings.local.json（不入 git），
  文档与任何入库文件中只出现占位符。
- FileServer 运行时全解决方案构建必失败（锁自身 exe）——构建前须停 FileServer。
- 跑聊天后端测试前不能有 QQCPA.exe 在跑。

## 我做的决定（可推翻）

- **COS 源根下的散置对象**：`Upload/` 根下直接躺着的约 388 个对象（不在任何分支里，
  部分超过 100 MB）——迁移主体是 DB 驱动的，这些默认**不拷贝**，在对账报告中单列
  （若老库记录能解析出其中某文件的路径，则该文件按记录正常迁移）。
- **COS 成功但本地副本失败**（磁盘满/杀软锁等）：操作视为成功，记错误日志——本地是
  尽力而为的灾备副本，COS 是唯一事实源（与决策 4 一致）。「本地副本可见」验收项按
  尽力而为口径理解。删除同理：COS 删除成功即成功，本地删除失败只记日志。
- **单对象 >5 GB**：`PutAsync` 单次 PutObject 上限 5 GB。本设计对 >5 GB 的单文件明确
  拒绝（上传 Complete 报错，客户端提示），不做分片上传——内网业务文件无此量级，
  需要时再升级。分块上传协议本身不限大小，此限制仅由存储层引入。
- **对账口径**：DB 路径 → COS 存在性核对为**报告制**（不作为切换闸门）；两条
  Path/FullPath 均为 NULL 的 `File_Management` 记录（终财务报表.pdf、北京保策账户
  信息.pdf）保持原样，在对账报告中单列，不做 DB 清理。

## 留给构建者的

- exists 批量的具体实现（前缀 List 汇总 vs 缓存）。
- 下载端点 Range 支持的实现深度。
- FullPath 字段格式取舍。
- COS 请求失败的重试/超时参数（SDK 默认起步）。
- 迁移工具 dry-run/执行模式的具体 CLI 形态。
