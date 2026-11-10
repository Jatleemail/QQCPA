-- 实收批量导入日志（2026-11-10）
-- 幂等：表/索引/模块/角色授权不存在才创建；物理外键有意省略（与 DB-first 惯例一致）。

IF OBJECT_ID(N'dbo.Sys_RealCollectionImportBatch', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sys_RealCollectionImportBatch (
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

IF OBJECT_ID(N'dbo.Sys_RealCollectionImportBatchDetail', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Sys_RealCollectionImportBatchDetail (
        DetailID         BIGINT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        BatchID          INT NOT NULL,
        Identifier       NVARCHAR(50) NULL,
        Title            NVARCHAR(100) NULL,
        Amount           MONEY NULL,
        DetailCount      INT NOT NULL,
        DetailAmount     MONEY NULL,
        RealCollectionID INT NULL,
        IsSuccess        BIT NOT NULL,
        Message          NVARCHAR(1000) NULL
    );
    CREATE NONCLUSTERED INDEX IX_Sys_RealCollectionImportBatchDetail_BatchID
        ON dbo.Sys_RealCollectionImportBatchDetail (BatchID);
END
GO

-- 权限模块：收款管理 → 导入日志（不挂菜单、不可导航）
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = N'004002003')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isPublic, isListMenu, Sort, CreateTime)
    VALUES
        (N'004002003', N'导入日志', N'004002', NULL, 0, 0, 3, GETDATE());
GO

-- 默认授予：系统管理员(3)、会计(34)、出纳(35)
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 3 AND ModuleID = N'004002003')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (3, N'004002003', 1, GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 34 AND ModuleID = N'004002003')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (34, N'004002003', 1, GETDATE());
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule WHERE RoleID = 35 AND ModuleID = N'004002003')
    INSERT INTO dbo.Sys_RoleModule (RoleID, ModuleID, CanLook, CreateTime)
    VALUES (35, N'004002003', 1, GETDATE());
GO
