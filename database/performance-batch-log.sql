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

-- 表/字段注释：写入 MS_Description 扩展属性，SSMS「扩展属性」中可见。
-- 幂等：已存在则更新、不存在则新增；ColumnName 为 NULL 表示表级注释。
DECLARE @props TABLE (
    TableName   sysname NOT NULL,
    ColumnName  sysname NULL,
    Description nvarchar(1000) NOT NULL
);

INSERT INTO @props (TableName, ColumnName, Description) VALUES
(N'Sys_PerformanceBatchLog', NULL,
 N'批处理绩效导入批次头：每次导入一行，记录操作人、来源文件与成功/失败计数。'),
(N'Sys_PerformanceBatchLog', N'BatchID',
 N'批次ID（自增主键）。'),
(N'Sys_PerformanceBatchLog', N'CreateTime',
 N'导入执行时间。'),
(N'Sys_PerformanceBatchLog', N'UserID',
 N'操作人用户ID，对应 Sys_User.UserID。'),
(N'Sys_PerformanceBatchLog', N'UserName',
 N'操作人姓名快照。'),
(N'Sys_PerformanceBatchLog', N'FileName',
 N'导入的 Excel 文件名。'),
(N'Sys_PerformanceBatchLog', N'TotalCount',
 N'本次导入的数据行总数。'),
(N'Sys_PerformanceBatchLog', N'SuccessCount',
 N'成功行数（含“成功（无变化）”）。'),
(N'Sys_PerformanceBatchLog', N'FailCount',
 N'失败行数。'),
(N'Sys_PerformanceBatchLogDetail', NULL,
 N'批处理绩效导入明细：每行一条处理结果，成功与失败均记录，用于历史查询与日志导出。'),
(N'Sys_PerformanceBatchLogDetail', N'DetailID',
 N'明细ID（自增主键）。'),
(N'Sys_PerformanceBatchLogDetail', N'BatchID',
 N'所属批次ID，对应 Sys_PerformanceBatchLog.BatchID。'),
(N'Sys_PerformanceBatchLogDetail', N'RowNo',
 N'该行在导入 Excel 中的行号。'),
(N'Sys_PerformanceBatchLogDetail', N'ProjectID',
 N'项目ID，对应 Proj_BaseInfo.ProjectID。'),
(N'Sys_PerformanceBatchLogDetail', N'ProjectNumber',
 N'项目编号快照（最长 100 字符）。'),
(N'Sys_PerformanceBatchLogDetail', N'ProjectName',
 N'项目名称快照（最长 200 字符）。'),
(N'Sys_PerformanceBatchLogDetail', N'OldValue',
 N'更新前绩效：1=是，0=否，NULL=未知。'),
(N'Sys_PerformanceBatchLogDetail', N'NewValue',
 N'本次目标绩效：1=是，0=否，NULL=未更新或失败。'),
(N'Sys_PerformanceBatchLogDetail', N'IsSuccess',
 N'该行是否处理成功：1=成功，0=失败。'),
(N'Sys_PerformanceBatchLogDetail', N'Message',
 N'失败原因或结果说明（如“成功（无变化）”）。');

DECLARE @table sysname, @column sysname, @desc nvarchar(1000), @exists bit;
DECLARE prop_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName, ColumnName, Description FROM @props;
OPEN prop_cursor;
FETCH NEXT FROM prop_cursor INTO @table, @column, @desc;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF @column IS NULL
    BEGIN
        SET @exists = CASE WHEN EXISTS (
            SELECT 1 FROM sys.extended_properties
            WHERE major_id = OBJECT_ID(N'dbo.' + @table)
              AND minor_id = 0
              AND name = N'MS_Description') THEN 1 ELSE 0 END;

        IF @exists = 1
            EXEC sys.sp_updateextendedproperty
                @name = N'MS_Description', @value = @desc,
                @level0type = N'SCHEMA', @level0name = N'dbo',
                @level1type = N'TABLE',  @level1name = @table;
        ELSE
            EXEC sys.sp_addextendedproperty
                @name = N'MS_Description', @value = @desc,
                @level0type = N'SCHEMA', @level0name = N'dbo',
                @level1type = N'TABLE',  @level1name = @table;
    END
    ELSE
    BEGIN
        SET @exists = CASE WHEN EXISTS (
            SELECT 1 FROM sys.extended_properties
            WHERE major_id = OBJECT_ID(N'dbo.' + @table)
              AND minor_id = COLUMNPROPERTY(OBJECT_ID(N'dbo.' + @table), @column, 'ColumnId')
              AND name = N'MS_Description') THEN 1 ELSE 0 END;

        IF @exists = 1
            EXEC sys.sp_updateextendedproperty
                @name = N'MS_Description', @value = @desc,
                @level0type = N'SCHEMA', @level0name = N'dbo',
                @level1type = N'TABLE',  @level1name = @table,
                @level2type = N'COLUMN', @level2name = @column;
        ELSE
            EXEC sys.sp_addextendedproperty
                @name = N'MS_Description', @value = @desc,
                @level0type = N'SCHEMA', @level0name = N'dbo',
                @level1type = N'TABLE',  @level1name = @table,
                @level2type = N'COLUMN', @level2name = @column;
    END

    FETCH NEXT FROM prop_cursor INTO @table, @column, @desc;
END
CLOSE prop_cursor;
DEALLOCATE prop_cursor;
GO
