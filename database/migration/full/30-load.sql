SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

-- 目标库 = 当前连接库
DECLARE @SourceDb sysname = N'OldSageLightDB';

IF OBJECT_ID(N'dbo._mig_table') IS NULL
    THROW 51200, N'请先运行 00-preflight.sql', 1;
IF DB_ID(@SourceDb) = DB_ID()
    THROW 51203, N'源库与目标库不能相同', 1;

DECLARE @tbl sysname, @sql nvarchar(max), @insert nvarchar(max),
        @cols nvarchar(max), @exprs nvarchar(max), @n bigint, @baseRows bigint;

BEGIN TRY
    BEGIN TRAN;

    /* ---------- 禁用会改写数据的触发器与外键 ---------- */
    ALTER TABLE dbo.Proj_BaseInfo DISABLE TRIGGER InsertProjectName;
    ALTER TABLE dbo.Proj_BaseInfo DISABLE TRIGGER UpadateProjectName;
    ALTER TABLE dbo.Fina_RealCollection DISABLE TRIGGER InsertRealCollection;
    ALTER TABLE dbo.Fina_RealPayable DISABLE TRIGGER InsertRealPayable;

    ALTER TABLE dbo.Cust_Organization NOCHECK CONSTRAINT FK_Cust_Organization_Cust_Channel;
    ALTER TABLE dbo.Proj_ReportInfo NOCHECK CONSTRAINT FK_Proj_ReportInfo_Proj_BaseInfo;

    /* ---------- 按 LoadOrder 逐表装载 ---------- */
    DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
        SELECT TableName FROM dbo._mig_table ORDER BY LoadOrder;
    OPEN cur;
    FETCH NEXT FROM cur INTO @tbl;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        -- 列交集 + 转换表达式（源库名是变量，三段名必须动态拼接）
        SET @cols = NULL;
        SET @exprs = NULL;
        SET @sql = N'
SELECT @c = STRING_AGG(QUOTENAME(c.name), N'','') WITHIN GROUP (ORDER BY c.column_id),
       @e = STRING_AGG(
                CASE WHEN r.ExprTemplate IS NOT NULL THEN r.ExprTemplate
                     WHEN oc.name IS NOT NULL THEN N''o.'' + QUOTENAME(c.name)
                     ELSE N''NULL'' END, N'','') WITHIN GROUP (ORDER BY c.column_id)
FROM sys.columns c
LEFT JOIN ' + QUOTENAME(@SourceDb) + N'.sys.columns oc
  ON oc.object_id = OBJECT_ID(@src + N''.dbo.'' + @tb) AND oc.name = c.name
LEFT JOIN dbo._mig_column_rule r
  ON r.TableName = @tb AND r.ColumnName = c.name
WHERE c.object_id = OBJECT_ID(N''dbo.'' + @tb);';
        EXEC sp_executesql @sql,
             N'@src sysname, @tb sysname, @c nvarchar(max) OUTPUT, @e nvarchar(max) OUTPUT',
             @src = @SourceDb, @tb = @tbl, @c = @cols OUTPUT, @e = @exprs OUTPUT;

        IF @cols IS NULL
            THROW 51202, @tbl, 1;

        SET @insert = N'INSERT INTO dbo.' + QUOTENAME(@tbl) + N' (' + @cols + N')
SELECT ' + @exprs + N' FROM ' + QUOTENAME(@SourceDb) + N'.dbo.' + QUOTENAME(@tbl) + N' o;';

        IF EXISTS (SELECT 1 FROM sys.columns
                   WHERE object_id = OBJECT_ID(N'dbo.' + @tbl) AND is_identity = 1)
            SET @sql = N'SET IDENTITY_INSERT dbo.' + QUOTENAME(@tbl) + N' ON;'
                     + @insert
                     + N'SET IDENTITY_INSERT dbo.' + QUOTENAME(@tbl) + N' OFF;';
        ELSE
            SET @sql = @insert;

        EXEC sp_executesql @sql;

        -- 行数断言
        SET @sql = N'SELECT @c = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@tbl) + N';';
        EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @n OUTPUT;
        SELECT @baseRows = SourceRows FROM dbo._mig_baseline WHERE TableName = @tbl;
        IF @n <> @baseRows
            THROW 51201, @tbl, 1;

        PRINT CONCAT(N'loaded ', @tbl, N' rows=', @n);
        FETCH NEXT FROM cur INTO @tbl;
    END
    CLOSE cur;
    DEALLOCATE cur;

    /* ---------- 恢复触发器与外键（在提交前完成，保证原子） ---------- */
    ALTER TABLE dbo.Proj_BaseInfo ENABLE TRIGGER InsertProjectName;
    ALTER TABLE dbo.Proj_BaseInfo ENABLE TRIGGER UpadateProjectName;
    ALTER TABLE dbo.Fina_RealCollection ENABLE TRIGGER InsertRealCollection;
    ALTER TABLE dbo.Fina_RealPayable ENABLE TRIGGER InsertRealPayable;

    ALTER TABLE dbo.Cust_Organization WITH NOCHECK CHECK CONSTRAINT FK_Cust_Organization_Cust_Channel;
    ALTER TABLE dbo.Proj_ReportInfo WITH NOCHECK CHECK CONSTRAINT FK_Proj_ReportInfo_Proj_BaseInfo;

    COMMIT;
    PRINT N'LOAD OK';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK;

    ALTER TABLE dbo.Proj_BaseInfo ENABLE TRIGGER InsertProjectName;
    ALTER TABLE dbo.Proj_BaseInfo ENABLE TRIGGER UpadateProjectName;
    ALTER TABLE dbo.Fina_RealCollection ENABLE TRIGGER InsertRealCollection;
    ALTER TABLE dbo.Fina_RealPayable ENABLE TRIGGER InsertRealPayable;

    ALTER TABLE dbo.Cust_Organization WITH NOCHECK CHECK CONSTRAINT FK_Cust_Organization_Cust_Channel;
    ALTER TABLE dbo.Proj_ReportInfo WITH NOCHECK CHECK CONSTRAINT FK_Proj_ReportInfo_Proj_BaseInfo;

    THROW;
END CATCH;
