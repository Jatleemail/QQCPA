SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

-- 目标库 = 当前连接库
DECLARE @SourceDb sysname = N'OldSageLightDB';

IF OBJECT_ID(N'dbo._mig_table') IS NULL
    THROW 51900, N'请先运行 00-preflight.sql', 1;
IF DB_ID(@SourceDb) = DB_ID()
    THROW 51902, N'源库与目标库不能相同', 1;

CREATE TABLE #check
(
    No int NOT NULL,
    Name nvarchar(200) NOT NULL,
    Fail nvarchar(max) NULL
);

DECLARE @tbl sysname, @pk sysname, @pkCount int, @sql nvarchar(max),
        @colsO nvarchar(max), @colsN nvarchar(max), @n bigint, @expected bigint,
        @fail nvarchar(max), @sum bigint, @snapSum bigint, @rows bigint, @snapRows bigint;

/* ============================================================
   1. 行数与基线一致
   ============================================================ */
SET @fail = NULL;
DECLARE cur1 CURSOR LOCAL FAST_FORWARD FOR
    SELECT t.TableName, b.SourceRows
    FROM dbo._mig_table t JOIN dbo._mig_baseline b ON b.TableName = t.TableName
    ORDER BY t.LoadOrder;
OPEN cur1;
FETCH NEXT FROM cur1 INTO @tbl, @expected;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @c = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@tbl) + N';';
    EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @n OUTPUT;
    IF @n <> @expected
        SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @tbl, N' expected=', @expected, N' got=', @n);
    FETCH NEXT FROM cur1 INTO @tbl, @expected;
END
CLOSE cur1;
DEALLOCATE cur1;
INSERT #check VALUES (1, N'行数与基线一致', @fail);

/* ============================================================
   2/3. 主键集合与共享列哈希（仅单列主键的表）
   ============================================================ */
SET @fail = NULL;
DECLARE cur2 CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName FROM dbo._mig_table ORDER BY LoadOrder;
OPEN cur2;
FETCH NEXT FROM cur2 INTO @tbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @pk = NULL;
    SELECT @pk = MAX(CASE WHEN ic.key_ordinal = 1 THEN c.name END),
           @pkCount = COUNT(*)
    FROM sys.indexes i
    JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
    JOIN sys.columns c ON c.object_id = i.object_id AND c.column_id = ic.column_id
    WHERE i.object_id = OBJECT_ID(N'dbo.' + @tbl) AND i.is_primary_key = 1;

    IF @pkCount = 1 AND @pk IS NOT NULL
    BEGIN
        -- 主键集合：源有目标无
        SET @sql = N'
SELECT @c = COUNT_BIG(*) FROM ' + QUOTENAME(@SourceDb) + N'.dbo.' + QUOTENAME(@tbl) + N' o
WHERE NOT EXISTS (SELECT 1 FROM dbo.' + QUOTENAME(@tbl) + N' n
                  WHERE n.' + QUOTENAME(@pk) + N' = o.' + QUOTENAME(@pk) + N');';
        EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @n OUTPUT;
        IF @n > 0
            SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @tbl, N' source-only=', @n);

        -- 主键集合：目标有源无
        SET @sql = N'
SELECT @c = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@tbl) + N' n
WHERE NOT EXISTS (SELECT 1 FROM ' + QUOTENAME(@SourceDb) + N'.dbo.' + QUOTENAME(@tbl) + N' o
                  WHERE o.' + QUOTENAME(@pk) + N' = n.' + QUOTENAME(@pk) + N');';
        EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @n OUTPUT;
        IF @n > 0
            SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @tbl, N' target-only=', @n);

        -- 共享列哈希（排除规则列）
        -- 每列单独 SHA2 再拼接：BINARY_CHECKSUM 会忽略 xml、且长文本只看前 255 字符
        SET @sql = N'
SELECT @co = STRING_AGG(
                 N''ISNULL(HASHBYTES(''''SHA2_256'''', CONVERT(varbinary(max), o.'' + QUOTENAME(c.name) + N'')), 0x)'',
                 N'' + '') WITHIN GROUP (ORDER BY c.column_id),
       @cn = STRING_AGG(
                 N''ISNULL(HASHBYTES(''''SHA2_256'''', CONVERT(varbinary(max), n.'' + QUOTENAME(c.name) + N'')), 0x)'',
                 N'' + '') WITHIN GROUP (ORDER BY c.column_id)
FROM sys.columns c
JOIN ' + QUOTENAME(@SourceDb) + N'.sys.columns oc
  ON oc.object_id = OBJECT_ID(@src + N''.dbo.'' + @tb) AND oc.name = c.name
WHERE c.object_id = OBJECT_ID(N''dbo.'' + @tb)
  AND NOT EXISTS (SELECT 1 FROM dbo._mig_column_rule r
                  WHERE r.TableName = @tb AND r.ColumnName = c.name);';
        SET @colsO = NULL;
        SET @colsN = NULL;
        EXEC sp_executesql @sql,
             N'@src sysname, @tb sysname, @co nvarchar(max) OUTPUT, @cn nvarchar(max) OUTPUT',
             @src = @SourceDb, @tb = @tbl, @co = @colsO OUTPUT, @cn = @colsN OUTPUT;

        IF @colsO IS NOT NULL
        BEGIN
            SET @sql = N'
SELECT @c = COUNT_BIG(*)
FROM ' + QUOTENAME(@SourceDb) + N'.dbo.' + QUOTENAME(@tbl) + N' o
JOIN dbo.' + QUOTENAME(@tbl) + N' n ON n.' + QUOTENAME(@pk) + N' = o.' + QUOTENAME(@pk) + N'
WHERE HASHBYTES(''SHA2_256'', ' + @colsO + N') <> HASHBYTES(''SHA2_256'', ' + @colsN + N');';
            EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @n OUTPUT;
            IF @n > 0
                SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @tbl, N' hash-diff=', @n);
        END
    END
    FETCH NEXT FROM cur2 INTO @tbl;
END
CLOSE cur2;
DEALLOCATE cur2;
INSERT #check VALUES (2, N'主键集合与共享列哈希', @fail);

/* ============================================================
   4. 转换列断言
   ============================================================ */
SET @fail = NULL;

IF EXISTS (SELECT 1 FROM dbo.Contract_BaseInfo
           WHERE ISNULL(ContractNumber, N'') <> ISNULL(Name, N''))
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'ContractNumber<>Name');
IF EXISTS (SELECT 1 FROM dbo.Contract_BaseInfo WHERE IsAutoCreated <> 0)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'IsAutoCreated<>0');
IF EXISTS (SELECT 1 FROM dbo.Contract_Receiveable WHERE ReceiveableNumber IS NOT NULL)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'ReceiveableNumber not null');
IF EXISTS (SELECT 1 FROM dbo.Contract_Payable WHERE PayableNumber IS NOT NULL)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'PayableNumber not null');
IF EXISTS (SELECT 1 FROM dbo.Fina_HasReceived
           WHERE HasReceivedNumber IS NOT NULL OR BeginTime IS NOT NULL OR EndTime IS NOT NULL)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'HasReceived number/time not null');
IF EXISTS (SELECT 1 FROM dbo.Fina_HasPayable WHERE HasPayableNumber IS NOT NULL)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'HasPayableNumber not null');
IF EXISTS (SELECT 1 FROM dbo.Proj_BaseInfo WHERE SubServiceTypeID IS NOT NULL)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'SubServiceTypeID not null');

SET @sql = N'
SELECT @c = COUNT_BIG(*)
FROM dbo.Proj_BaseInfo n
JOIN ' + QUOTENAME(@SourceDb) + N'.dbo.Proj_BaseInfo o ON o.ProjectID = n.ProjectID
WHERE n.IsPerformance IS NULL
   OR ISNULL(CAST(n.IsPerformance AS int), 0) <> ISNULL(CAST(o.IsPerformance AS int), 0);';
EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @n OUTPUT;
IF @n > 0
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'IsPerformance mismatch=', @n);

IF EXISTS (SELECT 1 FROM dbo.Proj_ReportInfo
           WHERE ReportFolderName <> N'报告信息 # ' + CAST(ReportID AS nvarchar(20)))
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'ReportFolderName format');
IF EXISTS (SELECT 1 FROM dbo.Proj_SignReport
           WHERE ModifyFolderName <> N'报告修改 # ' + CAST(SignReportID AS nvarchar(20)))
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'ModifyFolderName format');

INSERT #check VALUES (3, N'转换列断言', @fail);

/* ============================================================
   5. 编号唯一与保留
   ============================================================ */
SET @fail = NULL;

IF EXISTS (SELECT 1 FROM dbo.Proj_ReportInfo WHERE ReportNumber IS NULL OR ReportName IS NULL)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'nuNLL report name/number');
IF EXISTS (SELECT 1 FROM dbo.Proj_ReportInfo GROUP BY ReportNumber HAVING COUNT(*) > 1)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'ReportNumber duplicate');
IF EXISTS (SELECT 1 FROM dbo.Proj_SignReport WHERE ModifyNumber IS NULL)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'NULL ModifyNumber');
IF EXISTS (SELECT 1 FROM dbo.Proj_SignReport GROUP BY ModifyNumber HAVING COUNT(*) > 1)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'ModifyNumber duplicate');
IF EXISTS (SELECT 1 FROM dbo._mig_report_number m
           JOIN dbo.Proj_ReportInfo r ON r.ReportID = m.ReportID
           WHERE r.ReportNumber <> m.ReportNumber)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'preserved ReportNumber changed');
IF EXISTS (SELECT 1 FROM dbo._mig_sign_number m
           JOIN dbo.Proj_SignReport s ON s.SignReportID = m.SignReportID
           WHERE s.ModifyNumber <> m.ModifyNumber)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'preserved ModifyNumber changed');

INSERT #check VALUES (4, N'编号唯一与保留', @fail);

/* ============================================================
   6. 外键孤儿（两条已知外键允许等于源库孤儿数）
   ============================================================ */
SET @fail = NULL;
DECLARE @fkName sysname, @child sysname, @parent sysname, @refCount bigint;
DECLARE @join nvarchar(max), @notnull nvarchar(max), @j nvarchar(300), @nn nvarchar(300);
DECLARE cur6 CURSOR LOCAL FAST_FORWARD FOR
    SELECT name, OBJECT_NAME(parent_object_id), OBJECT_NAME(referenced_object_id)
    FROM sys.foreign_keys WHERE is_disabled = 0 ORDER BY name;
OPEN cur6;
FETCH NEXT FROM cur6 INTO @fkName, @child, @parent;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @join = NULL;
    SET @notnull = NULL;
    SELECT @join = STRING_AGG(N'p.' + QUOTENAME(pc.name) + N' = c.' + QUOTENAME(cc.name), N' AND ')
                      WITHIN GROUP (ORDER BY f.constraint_column_id),
           @notnull = STRING_AGG(N'c.' + QUOTENAME(cc.name) + N' IS NOT NULL', N' AND ')
                      WITHIN GROUP (ORDER BY f.constraint_column_id)
    FROM sys.foreign_key_columns f
    JOIN sys.columns cc ON cc.object_id = f.parent_object_id AND cc.column_id = f.parent_column_id
    JOIN sys.columns pc ON pc.object_id = f.referenced_object_id AND pc.column_id = f.referenced_column_id
    WHERE f.constraint_object_id = OBJECT_ID(N'dbo.' + @fkName);

    IF @join IS NULL
        THROW 51901, @fkName, 1;

    SET @sql = N'
SELECT @c = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@child) + N' c
WHERE ' + @notnull + N'
  AND NOT EXISTS (SELECT 1 FROM dbo.' + QUOTENAME(@parent) + N' p WHERE ' + @join + N');';
    SET @n = -1;
    EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @n OUTPUT;
    IF @n < 0
        SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @fkName, N' check failed');

    IF @fkName IN (N'FK_Cust_Organization_Cust_Channel', N'FK_Proj_ReportInfo_Proj_BaseInfo')
    BEGIN
        SET @sql = N'
SELECT @c = COUNT_BIG(*) FROM ' + QUOTENAME(@SourceDb) + N'.dbo.' + QUOTENAME(@child) + N' c
WHERE ' + @notnull + N'
  AND NOT EXISTS (SELECT 1 FROM ' + QUOTENAME(@SourceDb) + N'.dbo.' + QUOTENAME(@parent) + N' p WHERE ' + @join + N');';
        EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @refCount OUTPUT;
        IF @n <> @refCount
            SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @fkName, N' expected=', @refCount, N' got=', @n);
    END
    ELSE IF @n > 0
        SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @fkName, N' orphans=', @n);

    FETCH NEXT FROM cur6 INTO @fkName, @child, @parent;
END
CLOSE cur6;
DEALLOCATE cur6;
INSERT #check VALUES (5, N'外键孤儿', @fail);

/* ============================================================
   7. 保留表引用
   ============================================================ */
SET @fail = NULL;
DECLARE @rrTable sysname, @rrCol sysname, @rrRefTable sysname, @rrRefCol sysname, @refDb sysname;
DECLARE cur7 CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName, ColumnName, RefTable, RefColumn FROM dbo._mig_retained_ref;
OPEN cur7;
FETCH NEXT FROM cur7 INTO @rrTable, @rrCol, @rrRefTable, @rrRefCol;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @refDb = CASE WHEN EXISTS (SELECT 1 FROM dbo._mig_table WHERE TableName = @rrRefTable)
                      THEN @SourceDb ELSE DB_NAME() END;
    SET @sql = N'
SELECT @c = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@rrTable) + N' c
WHERE c.' + QUOTENAME(@rrCol) + N' IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM ' + QUOTENAME(@refDb) + N'.dbo.' + QUOTENAME(@rrRefTable) + N' p
                  WHERE p.' + QUOTENAME(@rrRefCol) + N' = c.' + QUOTENAME(@rrCol) + N');';
    EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @n OUTPUT;
    IF @n > 0
        SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @rrTable, N'.', @rrCol, N'=', @n);
    FETCH NEXT FROM cur7 INTO @rrTable, @rrCol, @rrRefTable, @rrRefCol;
END
CLOSE cur7;
DEALLOCATE cur7;
INSERT #check VALUES (6, N'保留表引用', @fail);

/* ============================================================
   8. 设置表、触发器、计数器、自增种子
   ============================================================ */
SET @fail = NULL;
DECLARE @keepTable sysname;
DECLARE cur8 CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName FROM dbo._mig_settings_snapshot ORDER BY TableName;
OPEN cur8;
FETCH NEXT FROM cur8 INTO @keepTable;
WHILE @@FETCH_STATUS = 0
BEGIN
    IF @keepTable = N'Proj_NumberRule'
    BEGIN
        SET @sql = N'
SELECT @c = COUNT_BIG(*),
       @s = ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(NumberRoleID, ReferenceID, InstitutionID, Annual,
              ServiceTypeID, MarkName, DigitCapacity, InitialNumber, ReserveNumber, Expression,
              Sort, CreateTime, CreateUserID)), 0)
FROM dbo.Proj_NumberRule;';
    END
    ELSE
    BEGIN
        SET @sql = N'SELECT @c = COUNT_BIG(*), @s = ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(*)), 0) FROM dbo.' + QUOTENAME(@keepTable) + N';';
    END
    EXEC sp_executesql @sql, N'@c bigint OUTPUT, @s bigint OUTPUT', @c = @rows OUTPUT, @s = @sum OUTPUT;
    SELECT @snapRows = RowCnt, @snapSum = Checksum FROM dbo._mig_settings_snapshot WHERE TableName = @keepTable;
    IF @rows <> @snapRows OR @sum <> @snapSum
        SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @keepTable, N' checksum/rows changed');
    FETCH NEXT FROM cur8 INTO @keepTable;
END
CLOSE cur8;
DEALLOCATE cur8;

IF EXISTS (SELECT 1 FROM dbo.Proj_NumberRule r
           WHERE ISNULL(r.SequenceNumber, 0) <
                 ISNULL((SELECT MAX(TRY_CONVERT(int, p.SequenceNumber))
                         FROM dbo.Proj_BaseInfo p
                         WHERE p.ReferenceID = r.ReferenceID
                           AND p.InstitutionID = r.InstitutionID
                           AND p.Annual = r.Annual
                           AND p.ServiceTypeID = r.ServiceTypeID), 0))
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'Proj_NumberRule counter behind');

-- 编号快照必须早于清空（空目标清空 0 行时豁免）
DECLARE @reportsBefore bigint = TRY_CONVERT(bigint,
        (SELECT Value FROM dbo._mig_state WHERE Item = N'ReportsBeforeWipe'));
DECLARE @snapTime datetime2 = TRY_CONVERT(datetime2,
        (SELECT Value FROM dbo._mig_state WHERE Item = N'NumberSnapshotTime'), 126);
DECLARE @wipeTime datetime2 = TRY_CONVERT(datetime2,
        (SELECT Value FROM dbo._mig_state WHERE Item = N'WipeTime'), 126);
IF ISNULL(@reportsBefore, 0) > 0
   AND (@snapTime IS NULL OR @wipeTime IS NULL OR @snapTime > @wipeTime)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'number snapshot not before wipe');

IF EXISTS (SELECT 1 FROM sys.triggers
           WHERE name IN (N'InsertProjectName', N'UpadateProjectName',
                          N'InsertRealCollection', N'InsertRealPayable')
             AND is_disabled = 1)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'trigger disabled');

IF (SELECT COUNT(*) FROM sys.triggers
    WHERE name IN (N'InsertProjectName', N'UpadateProjectName',
                   N'InsertRealCollection', N'InsertRealPayable')) <> 4
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'trigger missing');

IF (SELECT COUNT(*) FROM sys.foreign_keys) <> 23
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'FK count <> 23');

IF EXISTS (SELECT 1 FROM sys.foreign_keys WHERE is_disabled = 1)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'FK disabled');

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys
               WHERE name = N'FK_Cust_Organization_Cust_Channel'
                 AND is_disabled = 0 AND is_not_trusted = 1)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'FK_Cust_Organization_Cust_Channel state');

IF NOT EXISTS (SELECT 1 FROM sys.foreign_keys
               WHERE name = N'FK_Proj_ReportInfo_Proj_BaseInfo'
                 AND is_disabled = 0 AND is_not_trusted = 1)
    SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), N'FK_Proj_ReportInfo_Proj_BaseInfo state');

DECLARE @seed bigint, @maxId bigint, @idCol sysname;
DECLARE cur9 CURSOR LOCAL FAST_FORWARD FOR
    SELECT t.TableName
    FROM dbo._mig_table t
    WHERE EXISTS (SELECT 1 FROM sys.columns c
                  WHERE c.object_id = OBJECT_ID(N'dbo.' + t.TableName) AND c.is_identity = 1);
OPEN cur9;
FETCH NEXT FROM cur9 INTO @tbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    SELECT @idCol = c.name
    FROM sys.columns c
    WHERE c.object_id = OBJECT_ID(N'dbo.' + @tbl) AND c.is_identity = 1;

    SET @sql = N'SELECT @v = CAST(IDENT_CURRENT(N''dbo.' + REPLACE(@tbl, '''', '''''') + N''') AS bigint);';
    EXEC sp_executesql @sql, N'@v bigint OUTPUT', @v = @seed OUTPUT;

    SET @sql = N'SELECT @v = ISNULL(MAX(CAST(' + QUOTENAME(@idCol) + N' AS bigint)), 0) FROM dbo.' + QUOTENAME(@tbl) + N';';
    EXEC sp_executesql @sql, N'@v bigint OUTPUT', @v = @maxId OUTPUT;

    IF @seed IS NOT NULL AND @seed < @maxId
        SET @fail = CONCAT(ISNULL(@fail + N'; ', N''), @tbl, N' seed<max');
    FETCH NEXT FROM cur9 INTO @tbl;
END
CLOSE cur9;
DEALLOCATE cur9;

INSERT #check VALUES (7, N'设置表/触发器/计数器/种子', @fail);

/* ============================================================
   汇总
   ============================================================ */
SELECT No, Name, CASE WHEN Fail IS NULL OR Fail = N'' THEN N'PASS' ELSE N'FAIL' END AS Result,
       Fail
FROM #check ORDER BY No;

IF EXISTS (SELECT 1 FROM #check WHERE Fail IS NOT NULL AND Fail <> N'')
    THROW 51999, N'VERIFY FAILED', 1;

PRINT N'VERIFY OK';
DROP TABLE #check;
