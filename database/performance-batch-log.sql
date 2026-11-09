-- 项目财务总表「批处理绩效」日志表与权限模块（2026-11-09）
-- 幂等：表/索引/模块/角色授权不存在才创建；物理外键有意省略（与 DB-first 惯例一致）。

IF OBJECT_ID(N'dbo.Sys_PerformanceBatchLog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sys_PerformanceBatchLog (
        BatchID      INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        CreateTime   DATETIME NOT NULL,
        UserID       INT NULL,
        UserName     NVARCHAR(50) NULL,
        FileName     NVARCHAR(260) NULL,
        TotalCount   INT NOT NULL,
        SuccessCount INT NOT NULL,
        FailCount    INT NOT NULL
    );
END
GO

IF OBJECT_ID(N'dbo.Sys_PerformanceBatchLogDetail', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sys_PerformanceBatchLogDetail (
        DetailID      BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        BatchID       INT NOT NULL,
        RowNo         INT NOT NULL,
        ProjectID     INT NULL,
        ProjectNumber NVARCHAR(100) NULL,
        ProjectName   NVARCHAR(200) NULL,
        OldValue      BIT NULL,
        NewValue      BIT NULL,
        IsSuccess     BIT NOT NULL,
        Message       NVARCHAR(200) NULL
    );
    CREATE NONCLUSTERED INDEX IX_Sys_PerformanceBatchLogDetail_BatchID
        ON dbo.Sys_PerformanceBatchLogDetail (BatchID);
END
GO

-- 权限模块：财务总表 → 批处理日志（不挂菜单、不可导航）
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = N'004001002')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isPublic, isListMenu, Sort, CreateTime)
    VALUES
        (N'004001002', N'批处理日志', N'004001001', NULL, 0, 0, 2, GETDATE());
GO

-- 默认授予：系统管理员(3)、会计(34)、出纳(35)
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 3 AND ModuleID = N'004001002')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (3, N'004001002', 1, GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 34 AND ModuleID = N'004001002')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (34, N'004001002', 1, GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 35 AND ModuleID = N'004001002')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (35, N'004001002', 1, GETDATE());
GO
