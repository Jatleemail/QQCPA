SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

-- 目标库 = 当前连接库（sqlcmd -d 指定）。不写 USE，避免演练时误连真实库。
DECLARE @SourceDb sysname = N'OldSageLightDB';
DECLARE @CleanOrphans bit = 0;

PRINT N'Target DB: ' + DB_NAME();
PRINT N'Source DB: ' + @SourceDb;

IF DB_ID(@SourceDb) IS NULL
    THROW 51000, N'源库不存在', 1;
IF DB_ID(@SourceDb) = DB_ID()
    THROW 51001, N'源库与目标库不能相同', 1;

/* ============================================================
   1. 元数据登记表
   ============================================================ */
DROP TABLE IF EXISTS dbo._mig_table;
DROP TABLE IF EXISTS dbo._mig_column_rule;
DROP TABLE IF EXISTS dbo._mig_setting_key;
DROP TABLE IF EXISTS dbo._mig_retained_ref;
DROP TABLE IF EXISTS dbo._mig_baseline;
DROP TABLE IF EXISTS dbo._mig_settings_snapshot;
DROP TABLE IF EXISTS dbo._mig_state;

CREATE TABLE dbo._mig_table
(
    TableName sysname NOT NULL PRIMARY KEY,
    LoadOrder int NOT NULL,
    WipeOrder int NOT NULL
);

CREATE TABLE dbo._mig_column_rule
(
    TableName sysname NOT NULL,
    ColumnName sysname NOT NULL,
    ExprTemplate nvarchar(400) NOT NULL,
    CONSTRAINT PK_mig_column_rule PRIMARY KEY (TableName, ColumnName)
);

CREATE TABLE dbo._mig_setting_key
(
    TableName sysname NOT NULL,
    KeyColumn sysname NOT NULL,
    CONSTRAINT PK_mig_setting_key PRIMARY KEY (TableName, KeyColumn)
);

CREATE TABLE dbo._mig_retained_ref
(
    TableName sysname NOT NULL,
    ColumnName sysname NOT NULL,
    RefTable sysname NOT NULL,
    RefColumn sysname NOT NULL,
    CONSTRAINT PK_mig_retained_ref PRIMARY KEY (TableName, ColumnName)
);

CREATE TABLE dbo._mig_baseline
(
    TableName sysname NOT NULL PRIMARY KEY,
    SourceRows bigint NOT NULL
);

CREATE TABLE dbo._mig_settings_snapshot
(
    TableName sysname NOT NULL PRIMARY KEY,
    RowCnt bigint NOT NULL,
    Checksum bigint NOT NULL
);

CREATE TABLE dbo._mig_state
(
    Item sysname NOT NULL PRIMARY KEY,
    Value nvarchar(400) NOT NULL
);

/* ============================================================
   2. 重载表清单（34 张，父 -> 子）
   ============================================================ */
INSERT dbo._mig_table (TableName, LoadOrder, WipeOrder) VALUES
(N'Cust_Channel', 1, 34),
(N'Cust_Organization', 2, 33),
(N'Cust_ConnectionPerson', 3, 32),
(N'Contract_BaseInfo', 4, 31),
(N'Contract_Receiveable', 5, 30),
(N'Contract_Payable', 6, 29),
(N'Proj_BaseInfo', 7, 28),
(N'Proj_ReportInfo', 8, 27),
(N'Proj_SignReport', 9, 26),
(N'BankAccount', 10, 25),
(N'Fina_RealCollection', 11, 24),
(N'Fina_RealPayable', 12, 23),
(N'Fina_HasReceived', 13, 22),
(N'Fina_HasPayable', 14, 21),
(N'Fina_Invoice', 15, 20),
(N'Fina_InvoiceDetail', 16, 19),
(N'Fina_ContractAccountReceiveable', 17, 18),
(N'Flow_DealTransation', 18, 17),
(N'Flow_Opinion', 19, 16),
(N'Sys_Information', 20, 15),
(N'Sys_InformationDetail', 21, 14),
(N'Sys_MessageBoard', 22, 13),
(N'Sys_Message', 23, 12),
(N'File_Management', 24, 11),
(N'Pers_EmployInfo', 25, 10),
(N'Pers_PositionChange', 26, 9),
(N'Pers_DailyReport', 27, 8),
(N'Pers_FileDictionary', 28, 7),
(N'Proj_ModifyReportLog', 29, 6),
(N'Proj_TaskInfo', 30, 5),
(N'Proj_TaskRecord', 31, 4),
(N'Proj_TaskType', 32, 3),
(N'Proj_WorkPlan', 33, 2),
(N'tempPay', 34, 1);

/* ============================================================
   3. 新列转换规则（15 条）
   ============================================================ */
INSERT dbo._mig_column_rule (TableName, ColumnName, ExprTemplate) VALUES
(N'Contract_BaseInfo', N'ContractNumber', N'o.Name'),
(N'Contract_BaseInfo', N'IsAutoCreated', N'CAST(0 AS bit)'),
(N'Contract_Receiveable', N'ReceiveableNumber', N'NULL'),
(N'Contract_Payable', N'PayableNumber', N'NULL'),
(N'Fina_HasReceived', N'HasReceivedNumber', N'NULL'),
(N'Fina_HasReceived', N'BeginTime', N'NULL'),
(N'Fina_HasReceived', N'EndTime', N'NULL'),
(N'Fina_HasPayable', N'HasPayableNumber', N'NULL'),
(N'Proj_BaseInfo', N'SubServiceTypeID', N'NULL'),
(N'Proj_BaseInfo', N'IsPerformance', N'CAST(ISNULL(o.IsPerformance,0) AS bit)'),
(N'Proj_ReportInfo', N'ReportName', N'NULL'),
(N'Proj_ReportInfo', N'ReportNumber', N'NULL'),
(N'Proj_ReportInfo', N'ReportFolderName', N'NULL'),
(N'Proj_SignReport', N'ModifyNumber', N'NULL'),
(N'Proj_SignReport', N'ModifyFolderName', N'NULL');

/* ============================================================
   4. 设置表主键（老库这些键必须都已存在于目标库）
   ============================================================ */
INSERT dbo._mig_setting_key (TableName, KeyColumn) VALUES
(N'Sys_User', N'UserID'),
(N'Sys_Role', N'RoleID'),
(N'Sys_Module', N'ModuleID'),
(N'Sys_Organization', N'OrganizationID'),
(N'Sys_Institution', N'InstitutionID'),
(N'Sys_Position', N'PositionID'),
(N'Sys_ReferenceNumber', N'ReferenceID'),
(N'Sys_Dictionary', N'DictionaryID'),
(N'Sys_FileDictionary', N'FileDictionaryID'),
(N'Sys_ProjectDictionary', N'ProjectDictionaryID'),
(N'Flow_BaseInfo', N'FlowID'),
(N'Flow_Node', N'NodeID'),
(N'Flow_FormType', N'FormTypeID'),
(N'Proj_NumberRule', N'NumberRoleID'),
(N'Contract_NumberRule', N'NumberRoleID');

/* ============================================================
   5. 保留表引用（目标库保留行若引用老库不存在的 ID，即为孤儿）
   ============================================================ */
INSERT dbo._mig_retained_ref (TableName, ColumnName, RefTable, RefColumn) VALUES
(N'Proj_ChatMessage', N'GroupID', N'Proj_BaseInfo', N'ProjectID'),
(N'Proj_ChatMessage', N'SenderID', N'Sys_User', N'UserID'),
(N'Proj_ChatMessage', N'ReceiverID', N'Sys_User', N'UserID'),
(N'Proj_GroupMembers', N'ProjectID', N'Proj_BaseInfo', N'ProjectID'),
(N'Proj_GroupMembers', N'UserID', N'Sys_User', N'UserID'),
(N'Proj_MessageReadStatus', N'UserID', N'Sys_User', N'UserID'),
(N'Proj_UploadTask', N'ProjectID', N'Proj_BaseInfo', N'ProjectID'),
(N'Proj_UploadTask', N'SenderID', N'Sys_User', N'UserID'),
(N'Sys_UserLog', N'UserID', N'Sys_User', N'UserID'),
(N'Sys_UserLog', N'CreateUserID', N'Sys_User', N'UserID'),
(N'sys_user_dingtalk', N'UserID', N'Sys_User', N'UserID'),
(N'Sys_RealCollectionImportBatchDetail', N'RealCollectionID', N'Fina_RealCollection', N'RealCollectionID'),
(N'Sys_RealPayableImportBatchDetail', N'RealPayableID', N'Fina_RealPayable', N'RealPayableID'),
(N'Fina_InvoiceReversal', N'OriginalInvoiceID', N'Fina_Invoice', N'InvoiceID'),
(N'Fina_InvoiceReversal', N'ContractID', N'Contract_BaseInfo', N'ContractID'),
(N'Fina_InvoiceReversal', N'CreateUserID', N'Sys_User', N'UserID');

/* ============================================================
   6. 检查 1：重载表两边都存在
   ============================================================ */
DECLARE @missing nvarchar(max) = NULL;
SELECT @missing = STRING_AGG(t.TableName, N', ')
FROM dbo._mig_table t
WHERE OBJECT_ID(N'dbo.' + t.TableName) IS NULL
   OR OBJECT_ID(@SourceDb + N'.dbo.' + t.TableName) IS NULL;
IF @missing IS NOT NULL
    THROW 51002, @missing, 1;

/* ============================================================
   7. 检查 2：列覆盖与类型漂移
   ============================================================ */
CREATE TABLE #colcheck
(
    TableName sysname NOT NULL,
    ColumnName sysname NOT NULL,
    IsNew bit NOT NULL,
    IsNullable bit NOT NULL,
    HasDefault bit NOT NULL,
    HasRule bit NOT NULL,
    TypeDrift bit NOT NULL
);

-- 源库有、目标库没有的列：装载时会被静默丢弃，必须拦截
CREATE TABLE #srconly (TableName sysname NOT NULL, ColumnName sysname NOT NULL);

DECLARE @tbl sysname, @sql nvarchar(max);
DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName FROM dbo._mig_table ORDER BY LoadOrder;
OPEN cur;
FETCH NEXT FROM cur INTO @tbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'
INSERT #colcheck (TableName, ColumnName, IsNew, IsNullable, HasDefault, HasRule, TypeDrift)
SELECT @tb, c.name,
       CASE WHEN oc.name IS NULL THEN 1 ELSE 0 END,
       c.is_nullable,
       CASE WHEN c.default_object_id = 0 THEN 0 ELSE 1 END,
       CASE WHEN r.ColumnName IS NULL THEN 0 ELSE 1 END,
       CASE WHEN oc.name IS NOT NULL AND
                 (oc.system_type_id <> c.system_type_id
                  OR oc.max_length <> c.max_length
                  OR oc.is_nullable <> c.is_nullable) THEN 1 ELSE 0 END
FROM sys.columns c
LEFT JOIN ' + QUOTENAME(@SourceDb) + N'.sys.columns oc
       ON oc.object_id = OBJECT_ID(@src + N''.dbo.'' + @tb) AND oc.name = c.name
LEFT JOIN dbo._mig_column_rule r
       ON r.TableName = @tb AND r.ColumnName = c.name
WHERE c.object_id = OBJECT_ID(N''dbo.'' + @tb);

INSERT #srconly (TableName, ColumnName)
SELECT @tb, sc.name
FROM ' + QUOTENAME(@SourceDb) + N'.sys.columns sc
WHERE sc.object_id = OBJECT_ID(@src + N''.dbo.'' + @tb)
  AND NOT EXISTS (SELECT 1 FROM sys.columns c
                  WHERE c.object_id = OBJECT_ID(N''dbo.'' + @tb) AND c.name = sc.name);';
    EXEC sp_executesql @sql, N'@src sysname, @tb sysname', @src = @SourceDb, @tb = @tbl;
    FETCH NEXT FROM cur INTO @tbl;
END
CLOSE cur;
DEALLOCATE cur;

SELECT @missing = STRING_AGG(TableName + N'.' + ColumnName, N', ')
FROM #colcheck
WHERE IsNew = 1 AND IsNullable = 0 AND HasRule = 0;
IF @missing IS NOT NULL
    THROW 51010, @missing, 1;

SELECT @missing = STRING_AGG(TableName + N'.' + ColumnName, N', ')
FROM #colcheck
WHERE TypeDrift = 1;
IF @missing IS NOT NULL
    THROW 51011, @missing, 1;

SELECT @missing = STRING_AGG(TableName + N'.' + ColumnName, N', ')
FROM #srconly;
IF @missing IS NOT NULL
    THROW 51012, @missing, 1;

PRINT N'Column coverage OK (new columns requiring rules: 0; type drift: 0; source-only columns: 0)';

/* ============================================================
   8. 检查 3：设置表主键覆盖
   ============================================================ */
DECLARE @skTable sysname, @skKey sysname, @missCount bigint, @totalMiss bigint = 0;
DECLARE cur2 CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName, KeyColumn FROM dbo._mig_setting_key;
OPEN cur2;
FETCH NEXT FROM cur2 INTO @skTable, @skKey;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'
SELECT @n = COUNT_BIG(*)
FROM ' + QUOTENAME(@SourceDb) + N'.dbo.' + QUOTENAME(@skTable) + N' o
WHERE NOT EXISTS (SELECT 1 FROM dbo.' + QUOTENAME(@skTable) + N' n
                  WHERE n.' + QUOTENAME(@skKey) + N' = o.' + QUOTENAME(@skKey) + N');';
    EXEC sp_executesql @sql, N'@n bigint OUTPUT', @n = @missCount OUTPUT;
    IF @missCount > 0
    BEGIN
        PRINT N'SETTING MISSING: ' + @skTable + N' rows in source not in target = ' + CAST(@missCount AS nvarchar(20));
        SET @totalMiss += @missCount;
    END
    FETCH NEXT FROM cur2 INTO @skTable, @skKey;
END
CLOSE cur2;
DEALLOCATE cur2;
IF @totalMiss > 0
    THROW 51020, N'设置表主键覆盖失败，见上方 SETTING MISSING 行', 1;
PRINT N'Setting key coverage OK';

/* ============================================================
   9. 检查 4：Sys_UserRole 已知差异（报告，不致命）
   ============================================================ */
SET @sql = N'
SELECT @n = COUNT_BIG(*)
FROM ' + QUOTENAME(@SourceDb) + N'.dbo.Sys_UserRole o
WHERE NOT EXISTS (SELECT 1 FROM dbo.Sys_UserRole n
                  WHERE n.UserID = o.UserID AND n.RoleID = o.RoleID);';
EXEC sp_executesql @sql, N'@n bigint OUTPUT', @n = @missCount OUTPUT;
PRINT N'Sys_UserRole pairs in source not in target: ' + CAST(@missCount AS nvarchar(20));

/* ============================================================
   10. 检查 5：保留表引用孤儿
   ============================================================ */
DECLARE @rrTable sysname, @rrCol sysname, @rrRefTable sysname, @rrRefCol sysname;
DECLARE @orphanTotal bigint = 0, @orphanCount bigint;
DECLARE @refDb sysname;
DECLARE cur3 CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName, ColumnName, RefTable, RefColumn FROM dbo._mig_retained_ref;
OPEN cur3;
FETCH NEXT FROM cur3 INTO @rrTable, @rrCol, @rrRefTable, @rrRefCol;
WHILE @@FETCH_STATUS = 0
BEGIN
    -- 引用被重载的父表 -> 按源库判断；引用保留表（如 Sys_User）-> 按目标库判断
    SET @refDb = CASE WHEN EXISTS (SELECT 1 FROM dbo._mig_table WHERE TableName = @rrRefTable)
                      THEN @SourceDb ELSE DB_NAME() END;
    SET @sql = N'
SELECT @n = COUNT_BIG(*)
FROM dbo.' + QUOTENAME(@rrTable) + N' c
WHERE c.' + QUOTENAME(@rrCol) + N' IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM ' + QUOTENAME(@refDb) + N'.dbo.' + QUOTENAME(@rrRefTable) + N' p
                  WHERE p.' + QUOTENAME(@rrRefCol) + N' = c.' + QUOTENAME(@rrCol) + N');';
    EXEC sp_executesql @sql, N'@n bigint OUTPUT', @n = @orphanCount OUTPUT;
    IF @orphanCount > 0
    BEGIN
        PRINT N'RETAINED ORPHAN: ' + @rrTable + N'.' + @rrCol + N' -> ' + @rrRefTable + N' = ' + CAST(@orphanCount AS nvarchar(20));
        SET @orphanTotal += @orphanCount;
    END
    FETCH NEXT FROM cur3 INTO @rrTable, @rrCol, @rrRefTable, @rrRefCol;
END
CLOSE cur3;
DEALLOCATE cur3;

IF @orphanTotal > 0 AND @CleanOrphans = 0
    THROW 51030, N'保留表引用了老库不存在的业务 ID；确认后以 @CleanOrphans=1 重跑', 1;
PRINT N'Retained reference orphans: ' + CAST(@orphanTotal AS nvarchar(20)) +
      CASE WHEN @CleanOrphans = 1 THEN N' (will be cleaned by 20-wipe)' ELSE N'' END;

/* ============================================================
   11. 基线行数与设置快照
   ============================================================ */
DECLARE @baseCount bigint;
DECLARE cur4 CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName FROM dbo._mig_table ORDER BY LoadOrder;
OPEN cur4;
FETCH NEXT FROM cur4 INTO @tbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @n = COUNT_BIG(*) FROM ' + QUOTENAME(@SourceDb) + N'.dbo.' + QUOTENAME(@tbl) + N';';
    EXEC sp_executesql @sql, N'@n bigint OUTPUT', @n = @baseCount OUTPUT;
    INSERT dbo._mig_baseline (TableName, SourceRows) VALUES (@tbl, @baseCount);
    FETCH NEXT FROM cur4 INTO @tbl;
END
CLOSE cur4;
DEALLOCATE cur4;

-- 19 张保留表：18 张系统设置 + Sys_UserLog
DECLARE @keep TABLE (TableName sysname NOT NULL PRIMARY KEY);
INSERT @keep (TableName) VALUES
(N'Sys_User'), (N'Sys_UserRole'), (N'Sys_Role'), (N'Sys_RoleModule'), (N'Sys_Module'),
(N'Sys_Organization'), (N'Sys_Institution'), (N'Sys_Position'), (N'Sys_ReferenceNumber'),
(N'Sys_Dictionary'), (N'Sys_FileDictionary'), (N'Sys_ProjectDictionary'), (N'Sys_USBToken'),
(N'Proj_NumberRule'), (N'Contract_NumberRule'), (N'Flow_BaseInfo'), (N'Flow_Node'),
(N'Flow_FormType'), (N'Sys_UserLog');

DECLARE @keepTable sysname, @keepRows bigint, @keepSum bigint;
DECLARE cur5 CURSOR LOCAL FAST_FORWARD FOR SELECT TableName FROM @keep ORDER BY TableName;
OPEN cur5;
FETCH NEXT FROM cur5 INTO @keepTable;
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
        SET @sql = N'
SELECT @c = COUNT_BIG(*), @s = ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(*)), 0)
FROM dbo.' + QUOTENAME(@keepTable) + N';';
    END
    EXEC sp_executesql @sql, N'@c bigint OUTPUT, @s bigint OUTPUT', @c = @keepRows OUTPUT, @s = @keepSum OUTPUT;
    INSERT dbo._mig_settings_snapshot (TableName, RowCnt, Checksum) VALUES (@keepTable, @keepRows, @keepSum);
    FETCH NEXT FROM cur5 INTO @keepTable;
END
CLOSE cur5;
DEALLOCATE cur5;

/* ============================================================
   12. 状态快照
   ============================================================ */
DECLARE @trigEnabled int;
SELECT @trigEnabled = COUNT(*) FROM sys.triggers
WHERE name IN (N'InsertProjectName', N'UpadateProjectName', N'InsertRealCollection', N'InsertRealPayable')
  AND is_disabled = 0;
INSERT dbo._mig_state (Item, Value) VALUES
(N'SourceDb', @SourceDb),
(N'CleanOrphans', CASE WHEN @CleanOrphans = 1 THEN N'1' ELSE N'0' END),
(N'TriggersEnabled', CAST(@trigEnabled AS nvarchar(10))),
(N'FK_untrusted', N'FK_Cust_Organization_Cust_Channel,FK_Proj_ReportInfo_Proj_BaseInfo'),
(N'SnapshotTime', CONVERT(nvarchar(30), SYSDATETIME(), 126));

-- 记录每张有 identity 列的重载表当前种子
DECLARE cur6 CURSOR LOCAL FAST_FORWARD FOR
    SELECT t.TableName
    FROM dbo._mig_table t
    WHERE EXISTS (SELECT 1 FROM sys.columns c
                  WHERE c.object_id = OBJECT_ID(N'dbo.' + t.TableName) AND c.is_identity = 1);
OPEN cur6;
FETCH NEXT FROM cur6 INTO @tbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @v = CAST(IDENT_CURRENT(N''dbo.' + REPLACE(@tbl, '''', '''''') + N''') AS nvarchar(40));';
    DECLARE @ident nvarchar(40);
    EXEC sp_executesql @sql, N'@v nvarchar(40) OUTPUT', @v = @ident OUTPUT;
    INSERT dbo._mig_state (Item, Value) VALUES (N'TargetIdent_' + @tbl, ISNULL(@ident, N'NULL'));
    FETCH NEXT FROM cur6 INTO @tbl;
END
CLOSE cur6;
DEALLOCATE cur6;

/* ============================================================
   13. 汇总
   ============================================================ */
PRINT N'----- PREFLIGHT SUMMARY -----';
SELECT TableName, LoadOrder, WipeOrder FROM dbo._mig_table ORDER BY LoadOrder;
SELECT TableName, SourceRows FROM dbo._mig_baseline ORDER BY TableName;
SELECT TableName, RowCnt, Checksum FROM dbo._mig_settings_snapshot ORDER BY TableName;
PRINT N'PREFLIGHT OK';

DROP TABLE #colcheck;
DROP TABLE #srconly;
