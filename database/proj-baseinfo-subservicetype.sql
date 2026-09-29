-- ProjectWindow 基本信息「子服务类型」列（2026-09-28）。
-- Sys_FileDictionary 的 FileType='ServiceSystem' 是一棵四级树，项目实际只用两级：
--   Level 2 = 服务类型（Proj_BaseInfo.ServiceTypeID，全部 20524 行都指这里）
--   Level 3 = 子服务类型（本次新增，靠 ParentID 找子节点）
-- 老项目从未存过该字段 → 可空、无默认值：20524 行存量数据保持 NULL，旧行为不变。

IF COL_LENGTH(N'dbo.Proj_BaseInfo', N'SubServiceTypeID') IS NULL
    ALTER TABLE dbo.Proj_BaseInfo ADD SubServiceTypeID INT NULL;
GO
