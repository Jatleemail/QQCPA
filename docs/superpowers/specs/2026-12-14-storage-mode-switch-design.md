# 文件存储开关设计：Cos / Local 双形态部署（2026-12-14）

## 背景与目的

以后的生产环境只有一台 Windows Server，是否存在腾讯云 COS 尚不确定。部署时必须能用**一个开关**选择文件存储形态：

- **开关打开（Cos）**：新系统上传的文件沿用现有 COS 双写；老系统的上传文件迁移到 COS `QQCPA/` 前缀。
- **开关关闭（Local）**：不依赖任何云服务；新上传与老文件全部落在部署服务器的 QQCPA.FileServer 本地盘（即 COS 改造前的业务布局）。

老系统文件来源已确认：把老服务器上的 `Upload` 目录拷到生产服务器的一个固定目录（例如 `D:\LegacyUpload`），由部署流程按开关迁移。

## 已确认的决策（来自用户）

1. 老文件来源是老服务器磁盘上的 `Upload` 目录，不是现有 COS 桶。用户确认该目录是约 **1.2TB 的完整副本**；生产部署不需要访问现有 COS 桶，也不需要先从 COS 补齐。
2. 两种形态都要支持；未来可能从 Local 再加 COS。
3. 采用**方案 A**：单点开关 + FileServer 双后端 + 统一迁移器（见“方案选择”）。
4. 本次生产上线按“新系统数据全新环境”设计：当前开发库与 COS 中的新系统聊天/项目/知识上传属于测试数据，不随部署迁移；只迁老库业务数据 + 老服务器 `Upload` 文件。若生产已存在新系统真实数据，需要额外一段搬运，见文末“已确认前提”。

## 目标 / 非目标 / 反目标

**目标**

- 一个开关决定 FileServer 的存储后端；客户端（WPF）与 QQCPA.Server 零改动。
- 两种模式下，文件在逻辑上是同一套路径布局，DB 记录与 UI 路径不变。
- 老 `Upload` 全量迁移到所选后端：可干跑、可重跑、幂等、有 CSV 对账报告。
- Local 模式不需要 COS 密钥；Cos 模式保持现有行为。
- 支持以后 Local ↔ Cos 的整体同步，切换开关不重装系统。

**非目标**

- 不把老系统 `Customer / Finance / Personnel / BBS / ImportExcel / System` 等附件做成新 UI 可浏览的功能。它们和现在 COS 模式一样，原样归档到 `Legacy`，保证文件不丢即可。
- 不改数据库结构，不改 DB 中的文件路径语义。
- 不删除 FTP 服务；Local 模式下 FTP 继续服务同一个知识库根。
- 不做客户端直连 COS、预签名 URL、多租户存储。
- 部署时不读取或补齐现有 COS `QQCPA/`：用户确认老服务器磁盘是全量副本；需要时由 `sync --from cos` 主动执行。

**反目标**

- 两个后端出现两套不同的目录布局。
- COS 读不到时静默回退本地，掩盖漏迁。
- 迁移过程中先删源、后验证。
- 密钥进入客户端、脚本仓库或迁移报告。

## 现状核实（2026-12-14）

**文件读写的唯一决策点是 QQCPA.FileServer**

- WPF 客户端 `FileService` / `ChatFileService` 只调 FileServer 的 HTTP 端点；QQCPA.Server 的 `ChatFileProxyService` / `FileServerBridge` 同样只代理 FileServer。客户端和网页端不引用 COS SDK。
- FileServer 当前构造三个 `ChatUploadService`：
  - 聊天：根 `C:\QQCPA_ChatFiles`，COS 基键 `QQCPA/Chat`
  - 项目文件：根 `C:\QQCPA_ProjectFiles`，COS 基键 `QQCPA/ProjectFiles`
  - 知识库/个人文件/附件：根 `C:\QQCPA_Files`（默认等于 FTP 根），COS 基键 `QQCPA`

**FileServer 目前是 COS 必选**

- `Program.cs` 在启动时校验 `Cos:SecretId/SecretKey`，缺失直接抛异常。
- COS 是读路径的唯一事实源；本地盘只是上传完成后的尽力而为灾备副本。
- 本地分支仍完整保留在 `ChatUploadService`：单参构造时 `_cos = null`，exists / list / mkdir / delete / complete 都有本地实现；缺的是下载/Range 的本地实现。

**老文件本地布局已经存在**

`QQCPA.MigrationTool` 就是“以前的业务逻辑”的迁移工具：

- `Upload\Project\Project\{分类}\{id}\` → `C:\QQCPA_ProjectFiles\{项目ID}\历史文件\{中文分类}\`
- `Upload\Knowledge\` → `C:\QQCPA_Files\Knowledge\`
- 其余顶层分支 → `C:\QQCPA_LegacyFiles\{分支}\`

**老文件 COS 布局**

`QQCPA.CosMigrator` + `KeyMapper` 以 COS 风格的逻辑键表达同一套布局：

| 老 Upload 相对路径 | 逻辑键（`QQCPA/` 之下） | 新系统是否展示 |
|---|---|---|
| `Project/Project/{分类}/{id}/...` | `ProjectFiles/{项目ID}/历史文件/{中文分类}/...`；解析失败 `ProjectFiles/_orphan/...` | 是（项目历史文件） |
| `Knowledge/...` | `Knowledge/...` | 是（知识库） |
| 其余分支 | `Legacy/{原相对路径}` | 否（归档） |
| `Upload` 根下散置文件 | `Legacy/_root/{文件名}`（需 include-root） | 否（归档） |

**老库文件引用现状（本机 OldSageLightDB 快照）**

- `File_Management` 389 行：387 行 `Path` 指向 `/Knowledge/File/ServiceSystem/...`，2 行 Path/FullPath 均为空。没有 Customer/Finance/Personnel 的 File_Management 记录。
- `Sys_MessageBoard` 67 行非空 `FilePath`，全部是 `/BBS/{id}/...`。
- `Proj_ModifyReportLog` 本快照 0 行；生产老库可能有值，迁移工具需兼容。
- 2026-12-10 的知识库审计发现 387 条记录中 297 条在 COS 无对象；老服务器磁盘上的 `Upload` 是这些文件的最后可能来源。迁移对账必须把“记录存在但源文件缺失”单独列出，不能当成迁移失败静默吞掉。

**历史规模（用于磁盘与时间规划，实际以枚举为准）**

- 老 `Upload` 约 243k 个对象、约 **1.2TB**（用户确认老服务器磁盘是完整副本，实际以枚举为准）。
- 当前仓库里的 `OldSageLightApplication/Upload` 只是 140MB 的样例，用于干跑和布局验证，不是生产全量。

## 方案选择

- **方案 A（采用）：单点开关 + FileServer 双后端 + 统一迁移器。** 开关放在 FileServer 目录；FileServer 在 Cos / Local 之间选择存储实现；迁移工具复用同一套 `KeyMapper`，向 COS 或本地根写出同一套逻辑路径。改动集中在 FileServer 读路径与迁移工具；客户端、Server 不动。
- 方案 B：按模式发两套包。看似不碰运行时，但迁移工具仍要补“本地→COS”，两套包容易漂移，运维容易装错。不采用。
- 方案 C：`IBlobStore` 存储接口大重构。长期最干净，但改动面大、回归风险高；现有本地分支已覆盖大部分操作，本次属于过度设计。留作以后重构。

## 设计

### 1. 开关

**文件**：FileServer 安装目录下的 `storage.json`（与 exe 同级，例如 `C:\QQCPA\FileServer\storage.json`）。它同时承担两个职责：开关，以及本机部署特有的根路径覆盖。

```json
{
  "Storage": {
    "Mode": "Local",
    "LegacyRoot": "D:\\QQCPA_LegacyFiles"
  },
  "FtpServer": { "RootPath": "D:\\QQCPA_Files" },
  "ProjectFiles": { "RootPath": "D:\\QQCPA_ProjectFiles" },
  "Chat": { "RootPath": "D:\\QQCPA_ChatFiles" },
  "Knowledge": { "RootPath": "D:\\QQCPA_Files" }
}
```

- `Storage:Mode` 取值 `Cos` 或 `Local`，大小写不敏感；缺失文件或缺失键默认 `Cos`；非法值启动直接失败并写明允许值。
- 其余键可选：只写需要覆盖的根；`Knowledge:RootPath` 未写时等于 `FtpServer:RootPath`。
- **为什么把根也放这里**：`appsettings.json` 随 `dotnet publish` 被覆盖，部署脚本 `Send-Directory` 会把 `C:\QQCPA\FileServer` 下的发布文件整体刷新。生产根若写在 `appsettings.json`，每次重发布都会悄悄退回仓库默认的 `C:\QQCPA_*`。`storage.json` 不进 publish 输出，重发布不会碰它，开关和根一起保留。
- `Program.cs` 在 `appsettings.local.json` 之后再叠加 `storage.json`（最高优先级）。
- 启动日志打印：`存储模式=Cos bucket=... region=...` 或 `存储模式=Local roots=...`（不打印密钥）。
- `/healthz` 返回 `{ "status": "ok", "storage": "Local" }`（Cos 模式返回 `"Cos"`），供部署脚本和监控判断。
- 写入该文件时使用 UTF-8 **无 BOM**（PowerShell 5.1 的 `Set-Content -Encoding UTF8` 会带 BOM，改用 `[IO.File]::WriteAllText(..., New-Object Text.UTF8Encoding($false))`）。
- 仓库只放 `storage.example.json`；`storage.json` 由运维/部署脚本在服务器上创建。

### 2. 逻辑路径与本地根映射

统一定义“逻辑键”= COS 中 `QQCPA/` 之后的相对路径（如 `ProjectFiles/123/历史文件/基本信息/a.pdf`）。两个后端都按同一逻辑键运作：

| 逻辑键前缀 | COS 实际键 | Local 根 | 根下相对路径 |
|---|---|---|---|
| `ProjectFiles/` | `QQCPA/ProjectFiles/...` | `ProjectFiles:RootPath`（默认 `C:\QQCPA_ProjectFiles`） | 去掉 `ProjectFiles/` |
| `Chat/` | `QQCPA/Chat/...` | `Chat:RootPath`（默认 `C:\QQCPA_ChatFiles`） | 去掉 `Chat/` |
| `Knowledge/`、`MyFiles/`、`Customer/`、`Finance/`、`Personnel/` | `QQCPA/{原样}` | `Knowledge:RootPath`（默认等于 `FtpServer:RootPath`，默认 `C:\QQCPA_Files`） | 去掉 `QQCPA/` |
| `Legacy/` | `QQCPA/Legacy/...` | `Storage:LegacyRoot`（默认 `C:\QQCPA_LegacyFiles`） | 去掉 `Legacy/` |

- 这三个运行期根与 `ChatUploadService` 的构造参数一一对应，不新增概念。
- `Legacy` 不参与 FileServer 读写，只由迁移工具写入；加 `Storage:LegacyRoot` 配置只是为了导入时不用另记路径。
- 逻辑键统一用 `/`；本地落盘时转成 `\`。

### 3. FileServer 双后端改造

**启动选择**

- `Mode=Cos`：保持现状。校验 `Cos:SecretId/SecretKey`，构造 `CosStorageService`，三个服务用双写构造。
- `Mode=Local`：不读取、不校验 COS 配置；三个服务用单参构造（`_cos = null`）。FTP 服务照常启动，根仍是 `FtpServer:RootPath`。
- 两个模式共用同一套端点与路由，不改 URL。

**本地读路径（本次唯一缺失的能力）**

- `ChatUploadService` 增加本地实现：
  - `GetFileSizeAsync(projectId, rel)` / `GetFileSizeAsync(rel)`：本地文件存在返回长度，否则 null。
  - `OpenReadAsync(...)`：打开 `FileStream`，定位到 `first`，返回“流 + 对象总长度”。端点按 `end - start + 1` 精确拷贝，避免多写。
  - 知识库域的空目录不新增客户端能力：WPF 知识库面板目前只从文件清单推导目录，不消费服务端返回的 `Directories`；COS 模式今天也不显示空文件夹。Local 模式与 COS 现状保持一致，不把“知识库空目录可见”列为验收项（项目文件面板本身支持空目录，不受影响）。
- `Program.cs` 的 `SendCosFileAsync` 改名为 `SendFileAsync`，对两个后端一视同仁；Range 解析、200/206/416 语义不变。
- 已有的本地分支保持：exists、批量 exists、list、mkdir、delete、complete。
- `CompleteCore` 在 `_cos = null` 时本来就走 `File.Move`；`_temp` 与最终文件在同一个根卷内，移动是原子的。**Local 模式下 `File.Move` 失败必须上抛**（它是主写入，不能像 COS 灾备副本那样只记日志后返回成功）；COS 模式下本地副本失败仍保持“尽力而为”。补一条本地模式落盘失败的测试。

**不改的部分**

- 客户端、QQCPA.Server、DB、FTP 配置、钉钉、聊天协议、分块上传协议。
- Cos 模式的双写与读路径。

### 4. 老文件迁移工具（扩展现有 `QQCPA.CosMigrator`）

保留项目名，新增两个子命令；现有无子命令的 COS→COS 调用继续可用（视为 `import --source cos --dest cos`）。

**4.1 `import`：老 Upload → 目标后端**

```
QQCPA.CosMigrator import
  --fileserver-dir C:\QQCPA\FileServer     # 读 appsettings.json + appsettings.local.json + storage.json
  --source-root D:\LegacyUpload
  [--dest auto|cos|local]                  # 默认 auto = 开关值
  [--source cos|local]                     # 默认 local
  [--include-root true|false]              # 默认 true：根下散置文件进 Legacy/_root
  [--move]                                 # Local 目标时可消费暂存；默认复制并保留源
  [--verify length|hash]                   # 默认 length；--move 跨卷时建议 hash
  [--known-gaps known-gaps.csv]            # 已签字的已知缺失清单，不计入失败
  [--dry-run]
  [--conn <新库连接串>]                    # 默认读 FileServer 配置或命令行传入
  [--report D:\file-migration-report.csv]
  [--concurrency 8]
```

- **配置同源**：`--fileserver-dir` 让工具读取与 FileServer 完全相同的模式、三个根、`Knowledge:RootPath`、`Storage:LegacyRoot`、`Cos:*`，避免“服务读 A、迁移写 B”。命令行参数可覆盖。
- **源是磁盘全量副本**：`--source local` 只读 `--source-root`，不列举、不比较现有 COS `QQCPA/`；生产部署不依赖旧 COS 桶。`--source cos` 只用于历史 COS 源或测试。
- **DB 用新库**：必须在 `database/migration/full` 跑完之后执行；映射只用新库的 `Proj_BaseInfo` / `Proj_ReportInfo` / `Proj_SignReport`（ID 与老库一致），生产上不需要保留老库。
- **枚举**：`Directory.EnumerateFiles(sourceRoot, "*", RecurseSubdirectories, AttributesToSkip=None)`，相对路径转 `/`。
- **映射**：构造 `sourceKey = "Upload/" + rel`，调用现有 `KeyMapper.Map("Upload", "QQCPA", ...)`。源前缀是合成字符串，只用于剥离；映射结果就是第 2 节的逻辑键。
- **写 COS**：`PutObjectAsync(destKey)`；先 `HeadObjectAsync` 等长则跳过；并发上传；单文件 >5GB 记 failed 并在报告单列（现有 PutObject 上限，不实现分片）。
- **写本地**：按第 2 节把逻辑键落到根；先比长度再决定跳过/覆盖。
- **`--move` 的边界**：默认不加 `--move`，复制并保留 `D:\LegacyUpload`，回滚源就是暂存目录；这需要“源 + 目标”两份空间。加 `--move` 表示接受消费暂存：
  - 源/目标同卷：`File.Move` 是元数据操作，不动数据，直接移动。
  - 跨卷：复制 → 校验（默认长度，`--verify hash` 时 SHA-256）→ 删源。
  - 无论哪种，**老服务器上的原始 `Upload` 必须保留到验收通过**；它才是 `--move` 场景的回滚源。若老服务器在验收前就要下线，则不要用 `--move`，按 2 倍磁盘规划。
- **幂等/可重跑**：目标等长即跳过；中断后重跑只补缺。
- **报告 CSV**：`SourcePath,DestKey,Size,Status,DbRef,Error`；Status 至少包含 `copied / skipped / failed / orphan-target / legacy-target / report-only / known-gap`。
- **已知缺口**：DB 对账把缺失行写入报告；`--known-gaps` 指向一份已签字的 CSV（至少含 `SourceKey` 或记录主键），命中行标记为 `known-gap`，不计入退出码；未命中的缺失仍返回非 0。首次运行先生成清单，运维确认 297 条知识库历史缺失与 2 条 Path/FullPath 全空记录后再重跑。
- **退出码**：复制失败 >0；DB 对账有未列入 `--known-gaps` 的缺失也返回非 0。已知缺口只有进入签字清单后才放行。
- **路径问题**：Local 目标捕获 `PathTooLongException / IOException / ArgumentException`，逐文件记 failed（Windows 长路径、保留名、尾随空格/点），不中断整批；报告里给出原因。

**4.2 `sync`：两种存储形态之间整体搬迁（以后切换开关用）**

```
QQCPA.CosMigrator sync --from local --to cos --fileserver-dir C:\QQCPA\FileServer [--report ...]
QQCPA.CosMigrator sync --from cos --to local --fileserver-dir C:\QQCPA\FileServer [--report ...]
```

- `local → cos`：枚举三个运行期根 + Legacy 根，按第 2 节反推逻辑键，上传到 `QQCPA/...`；排除 `_temp`；本地空目录在 COS 写 0 字节 `.../` 标记对象。
- `cos → local`：列举 `QQCPA/` 前缀，按第 2 节落本地；标记对象还原成目录；排除 `_temp`。
- 幂等、等长跳过；完成后做同样的 DB 对账（口径见第 6 节：`sync` 时 DB 里可能已有新系统自建记录，不能只用老文件映射规则）。
- 运行前提：先停 FileServer，同步完成后再改开关、启动。禁止运行中切换。
- 这一步是“以后有 COS 了”的答案；可以与主交付同批实现，也可作为紧随其后的第二阶段，由实施计划决定。

**4.3 与现有 `QQCPA.MigrationTool` 的关系**

- `MigrationTool` 保留不动，作为本地布局的历史参考/核对工具。
- 新工具在 Local 模式下的落点与它一致（同样的三个根与 `Legacy` 根），因此两者结果可以互相核对。

### 5. 部署流程

**5.1 磁盘与目录规划（关键）**

- 老 `Upload` 约 1.2TB。推荐把 **暂存目录和三个数据根放在同一块大盘**（例如 `D:`），这样 `--move` 只做元数据移动，不需要 2.4TB 空间：
  - `D:\LegacyUpload`（暂存）
  - `D:\QQCPA_Files`、`D:\QQCPA_ProjectFiles`、`D:\QQCPA_ChatFiles`、`D:\QQCPA_LegacyFiles`
- 这些根写在 `storage.json`（见 §1），**不要改 `appsettings.json`**：`FtpServer:RootPath`、`ProjectFiles:RootPath`、`Chat:RootPath`、`Knowledge:RootPath`、`Storage:LegacyRoot`。`Knowledge:RootPath` 未写时自动等于 FTP 根。这样重新发布不会把生产根冲回 `C:\QQCPA_*`。
- 如果只能放在 `C:`：默认复制模式需要“暂存 1.2TB + 目标 1.2TB”的可用空间；只有一份空间时用同卷 `--move`，并把老服务器原始 `Upload` 作为验收前的回滚源。
- Cos 模式：暂存盘需要 1.2TB，上传完成后可删；本地不保留 1.2TB 副本（与 2026-11-22 决策一致：老文件只迁 COS）。
- FTP 的 PASV 端口/公网地址配置不变。

**5.2 Local 模式部署步骤**

1. 把老服务器 `Upload`（约 1.2TB，完整副本）拷到 `D:\LegacyUpload`。
2. 停 `QQCPAFileServer`、`QQCPAServer` 和所有客户端。
3. 按现有 `database/migration/full` 流程迁库并验收。
4. 在 `C:\QQCPA\FileServer\storage.json` 写入 `Mode=Local` 及 `D:` 根覆盖（见 §1 示例）。
5. 检查磁盘余量与目录权限（服务账号对数据根可读写）。
6. 执行：
   ```
   # 推荐：复制并保留暂存（需要源 + 目标两份空间）
   QQCPA.CosMigrator import --fileserver-dir C:\QQCPA\FileServer ^
     --source-root D:\LegacyUpload --conn "<新库连接串>" ^
     --report D:\file-migration-report.csv

   # 磁盘只够一份时：同卷移动；老服务器原始 Upload 必须保留到验收
   # 追加 --move --verify hash
   ```
7. 检查报告：复制失败、DB 对账缺失、路径非法逐条确认；已知 297 条知识库缺失用 `--known-gaps` 签字放行。
8. 启动 FileServer，`/healthz` 应返回 `storage=Local`。
9. 抽查：知识库文件下载、项目历史文件列出/下载、报告文件夹、上传/断点续传/重命名/删除。
10. 启动 Server 与客户端。默认复制模式下暂存保留到验收后；`--move` 模式下回滚源是老服务器原始 `Upload`，验收前不得下线或删除。

**5.3 Cos 模式部署步骤**

1. 拷 `Upload`（约 1.2TB，完整副本）到 `D:\LegacyUpload`。
2. 停三个服务。
3. 迁库并验收。
4. 在 `appsettings.local.json` 填 `Cos:SecretId/SecretKey`；`storage.json` 写 `Mode=Cos`（及需要的根覆盖）。
5. 评估上行带宽（1.2TB 在公网可能是数小时到数天；腾讯云同地域 CVM 走内网会快很多）。
6. 执行 `import --dest cos`（不用 `--move`，源保留直到验收）。
7. 检查报告与 DB 对账；抽查 COS 控制台与客户端下载。
8. 启动，`/healthz` 返回 `storage=Cos`。
9. 验收后删除暂存。

**5.4 以后切换形态**

- Local → Cos：停 FileServer → `sync --from local --to cos` → `storage.json` 的 `Mode` 写 `Cos` → 启动 → 验收。
- Cos → Local：停 FileServer → 确认磁盘 ≥ COS 前缀大小 → `sync --from cos --to local` → `storage.json` 的 `Mode` 写 `Local` → 启动 → 验收。
- 切换前必须同步完成；没有“边读边回退”的隐式逻辑。

### 6. 验证与对账

- **迁移自身**：源枚举数 vs `copied + skipped + failed`；源/目标逐文件等长；报告无 failed（或已知例外清单）。
- **DB 对账**：`File_Management`（Path+Name）、`Sys_MessageBoard`（FilePath）、`Proj_ModifyReportLog`（DocPath）逐条核对目标存在性；缺失单独列 CSV。
  - **两个候选键**：老库记录的 `import` 落点可能是 `Legacy/...`，而同一行在运行期的路径可能是 `MyFiles/...`、`Customer/...` 等。对每条记录同时检查「导入映射键」和「运行期逻辑键」，任一存在即通过，并在报告中记录命中哪一个；两边都没有才算缺失。否则 `sync` 之后新系统自建的 `/MyFiles`、`/Customer` 记录会被误报为缺失。
  - **已知缺口**：用 `--known-gaps` 签字清单扣除已知的 297 条知识库历史缺失；2 条 Path/FullPath 全空的记录按 `unmappable` 报告，不参与缺失计数。
- **运行期**：Local 模式下 `/healthz`、知识库下载、项目历史文件、报告文件夹、上传/续传/exists/mkdir/delete；Cos 模式跑现有回归。
- **开关**：无 `storage.json` 或 `Storage:Mode` → Cos；非法值启动失败；Local 无密钥可启动；Cos 无密钥启动失败且信息清晰；重发布后 `storage.json` 的根覆盖仍生效。

### 7. 运行期行为矩阵

| 操作 | Cos 模式 | Local 模式 |
|---|---|---|
| 上传 complete | 先 Put COS，成功后再落本地副本（尽力而为） | 直接 `File.Move` 到最终路径 |
| 下载/Range | COS Get（支持 Range） | 本地 FileStream + 精确长度拷贝 |
| exists / 批量 exists | COS Head / 前缀列举 | `File.Exists` / 目录列举 |
| 列目录 | COS List（标记对象算目录） | 本地递归枚举（真实目录） |
| mkdir | COS 0 字节标记对象 + 本地目录 | 本地目录（知识库空目录的 UI 可见性与 COS 现状一致） |
| delete | 删 COS 键/前缀 + 本地副本 | 删本地文件/目录 |
| FTP | 只看到本地副本（新上传） | 看到全部本地文件 |
| 老文件 | COS 中的 `QQCPA/...` | 三个本地根 + `Legacy` |

## 风险与对策

| 风险 | 对策 |
|---|---|
| 1.2TB 迁移时间长 | 分窗口执行；工具支持并发、断点重跑、进度与 CSV；Cos 模式提前测上行带宽 |
| Local 模式磁盘不足 | 默认复制模式按“源 + 目标”两份规划；只有一份时同卷 `--move`，回滚源改为老服务器原始 `Upload` |
| Local 模式成为唯一副本 | 明确告知单点风险；附文件备份脚本/计划（robocopy 到外置盘或 NAS），验收时确认 |
| Windows 路径限制/非法名 | 迁移工具逐文件捕获并报告；部署前确认 `LongPathsEnabled`；尾随空格/保留名单独列出 |
| 大小写冲突 | Local 大小写不敏感，COS 敏感；导入时检测同目录仅大小写不同的文件并报告，人工决定 |
| 297 条知识库历史缺失 | 对账报告单列；以老服务器磁盘为准，仍缺的进 `--known-gaps` 签字清单，不阻塞整体迁移 |
| 新系统运行后自建文件记录被误报缺失 | 对账同时检查导入映射键与运行期逻辑键，任一存在即通过；报告记录命中键 |
| 开关与迁移目标不一致 | 工具用 `--fileserver-dir` 读同一份配置；默认 `--dest auto`；报告头部打印生效模式与根 |
| 运行中切开关 | 运行手册强制“停服务→同步→改开关→启动”；FileServer 启动日志与 `/healthz` 明示模式 |
| 重新发布覆盖开关/根 | `storage.json` 不进 publish 输出，开关与根一起保留；部署脚本只在显式传 `-StorageMode` 时写 |
| COS 密钥泄露 | 只在 FileServer 的 `appsettings.local.json`；迁移工具从同一目录读取；日志/报告不回显 |
| FileServer 构建锁 | 沿用现有约束：构建前停 FileServer |
| 单文件 >5GB 上传 COS | 记 failed 并报告；Local 不受限；需要时再实现 COS 分片上传 |

## 测试计划

- **单元**：模式解析（缺失/非法/大小写）；Local 的 size/open/Range/list（项目文件含空目录；知识库与 COS 现状一致）/exists/mkdir/delete；Local `File.Move` 失败必须报错；精确长度拷贝；逻辑键↔本地路径映射；`_temp` 排除；大小写冲突与非法路径报告；迁移映射（Project 命中/孤儿/Knowledge/Legacy/根文件）；双候选键对账与 `--known-gaps` 扣除。
- **集成**：FileServer Local 模式全端点（临时根，不碰 COS）；迁移工具对 140MB 样例做 dry-run 与 Local 实际导入（复制/移动两种）；Cos 模式上传到 `QQCPA/_test/` 专用前缀并清理；`sync local↔cos` 往返等长。
- **端到端**：WPF 客户端 + QQCPA.Server 连 Local FileServer，走知识库、项目文件、聊天、报告文件夹。
- **回归**：现有 COS 测试套件保持通过；构建前停 FileServer、测试前停 QQCPA.exe 的既有约束不变。

## 回滚

- 默认复制模式：迁移是增量写入，不删源；失败时停服务、保留暂存、修复后重跑；必要时按报告删除目标侧本次新增的键/文件。验收通过前不删除 `D:\LegacyUpload`。
- `--move` 模式：暂存被消费，回滚源是老服务器原始 `Upload`（验收前不得下线）；跨卷移动前先做长度或 hash 校验。
- 开关回滚：改回原模式并重启；前提是目标侧已有数据。若刚切到空目标，直接改回。
- DB 迁移按其自身备份/回滚流程执行，与本设计解耦。

## 留给构建者的

- Local 下载的“精确长度”实现方式（包装流 vs 端点按长度循环拷贝），以不改 COS 语义为准。
- 迁移工具的子命令命名与对旧无子命令调用的兼容方式。
- COS 上传的并发/重试/超时默认值（SDK 默认起步）。
- `storage.json` 示例文件的具体字段与 `Storage:Mode` 的读取顺序（以 §1 为准）。
- `--known-gaps` CSV 的列格式（至少含 `SourceKey` 或记录主键）。
- `sync` 与主交付同批还是第二阶段（建议同批实现 `sync`，因为它是“以后加 COS”的唯一退路）。

## 已确认前提

- **老服务器 `Upload` 是约 1.2TB 的完整副本**：用户确认。生产部署按磁盘导入，不访问、不补齐现有 COS 桶；`import` 不会读取 `QQCPA/` 前缀。只有以后主动执行 `sync --from cos --to local` 时才会访问 COS。
- **本次生产上线是新系统数据的全新环境**：当前开发库与 COS 中的新系统聊天/项目/知识上传是测试数据，不随部署迁移；只迁老库业务数据 + 老服务器 `Upload` 文件。若正式环境已有新系统真实数据，需要在实施计划中追加一段搬运。
- **2026-12-10 的 297 条知识库缺失以磁盘为准重新核对**：磁盘既然是全量，导入对账会重新判断这些记录；若磁盘中有对应文件，它们会自动从缺失变为已就位。仍缺的才进入 `--known-gaps`。
