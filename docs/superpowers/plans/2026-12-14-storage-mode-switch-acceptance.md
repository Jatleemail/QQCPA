# 存储开关端到端验收记录（2026-12-14）

## 环境

- 仓库：`C:\Work\Project\QQCPA`（master）
- FileServer：`dotnet publish -c Release` 到临时目录，`storage.json` 指向 `%TEMP%\qqcpa-local-roots`，**故意删除 appsettings.local.json**（无任何 COS 密钥）。
- 迁移工具：`dotnet run --project QQCPA.CosMigrator`
- 数据库：本机 `sagelightdb`（含老库业务数据与项目/报告 ID）
- 源：`OldSageLightApplication/Upload` 样例（140MB，35 个文件）
- 访问地址：`http://127.0.0.1:5000`（本机 `localhost` 解析到 ::1，Kestrel 0.0.0.0 未监听 IPv6，故用 IPv4 回环）

## 结果

| 项目 | 结果 |
|---|---|
| `/healthz` | `{"status":"ok","storage":"Local"}`，无 COS 密钥启动成功 |
| dry-run | 退出码 0；total=35，copied=35，failed=0 |
| 正式导入 | total=35，copied=35，skipped=0，**failed=0**，字节 146,674,516 |
| DB 对账 | checked=454，verified=20，known-gap=0，missing=434，unmappable=2 |
| 导入退出码 | 1（因 sample 只含 35 个文件，DB 中 454 条记录大量缺失；`failed` 仍为 0） |
| HTTP 下载 | 成功：`Knowledge/Share/公司证照/...jpg`，1,180,788/1,180,788 字节，中文路径 URL 编码正确 |
| COS 路径 | Task 6 的 `RealCos_PutExistsDelete_RoundTrip` 已对真实桶 `QQCPA/_test/legacy` 往返成功并清理 |

## 说明与残留

- `missing=434` 是样例子集造成的预期结果：生产用完整 1.2TB 磁盘副本导入，残留缺失应通过 `--known-gaps` 签字扣除；`failed=0` 是本轮真正的导入健康指标。
- `unmappable=2` 正好是 `File_Management` 中 Path/FullPath 均为空的 2 条历史记录，与设计一致。
- 控制台重定向时中文标签（“根:”）可能按代码页显示为乱码；CSV 报告为 UTF-8 BOM，内容正常。
- 验收后已删除临时发布目录、临时数据根与导入报告；结果 JSON 保留到任务记录完成。
- 评审修复后复验：71 个新增/相关单测通过；COS 模式 FileServer + 真实 COS 的 `CosDownloadRangeTests` 6/6 通过；直接 COS 套件 23/23；backup 脚本临时根复验通过。
- 评审修复：大小写/重复目标冲突检测（collision）、Local mkdir 失败 rethrow、sync 后 DB 对账、`--verify hash` 明确拒绝、备份覆盖 Knowledge 根。
