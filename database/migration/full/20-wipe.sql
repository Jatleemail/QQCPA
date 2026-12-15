SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

-- 目标库 = 当前连接库
DECLARE @SourceDb sysname = N'OldSageLightDB';
DECLARE @CleanOrphans bit = 0;

IF OBJECT_ID(N'dbo._mig_table') IS NULL
    THROW 51100, N'请先运行 00-preflight.sql', 1;
IF DB_ID(@SourceDb) = DB_ID()
    THROW 51103, N'源库与目标库不能相同', 1;

DECLARE @tbl sysname, @sql nvarchar(max), @n int, @total bigint = 0;
DECLARE @reportsBefore bigint, @signsBefore bigint;

BEGIN TRAN;

-- 记录清空前的报告/签署数量，供 40/90 判断编号快照是否早于清空
SELECT @reportsBefore = COUNT_BIG(*) FROM dbo.Proj_ReportInfo;
SELECT @signsBefore = COUNT_BIG(*) FROM dbo.Proj_SignReport;

/* ---------- 1. 按 WipeOrder 倒序清空 34 张业务表 ---------- */
DECLARE cur CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName FROM dbo._mig_table ORDER BY WipeOrder;
OPEN cur;
FETCH NEXT FROM cur INTO @tbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'DELETE FROM dbo.' + QUOTENAME(@tbl) + N'; SET @c = @@ROWCOUNT;';
    EXEC sp_executesql @sql, N'@c int OUTPUT', @c = @n OUTPUT;
    SET @total += @n;
    PRINT CONCAT(N'wiped ', @tbl, N' rows=', @n);
    FETCH NEXT FROM cur INTO @tbl;
END
CLOSE cur;
DEALLOCATE cur;

/* ---------- 2. 可选：清理保留表中引用不到业务数据的行 ---------- */
IF @CleanOrphans = 1
BEGIN
    DECLARE @rrTable sysname, @rrCol sysname, @rrRefTable sysname, @rrRefCol sysname;
    DECLARE @refDb sysname, @del int;
    DECLARE @affected TABLE (TableName sysname NOT NULL PRIMARY KEY);
    DECLARE cur2 CURSOR LOCAL FAST_FORWARD FOR
        SELECT TableName, ColumnName, RefTable, RefColumn FROM dbo._mig_retained_ref;
    OPEN cur2;
    FETCH NEXT FROM cur2 INTO @rrTable, @rrCol, @rrRefTable, @rrRefCol;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @refDb = CASE WHEN EXISTS (SELECT 1 FROM dbo._mig_table WHERE TableName = @rrRefTable)
                          THEN @SourceDb ELSE DB_NAME() END;
        SET @sql = N'
DELETE c FROM dbo.' + QUOTENAME(@rrTable) + N' c
WHERE c.' + QUOTENAME(@rrCol) + N' IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM ' + QUOTENAME(@refDb) + N'.dbo.' + QUOTENAME(@rrRefTable) + N' p
                  WHERE p.' + QUOTENAME(@rrRefCol) + N' = c.' + QUOTENAME(@rrCol) + N');
SET @c = @@ROWCOUNT;';
        EXEC sp_executesql @sql, N'@c int OUTPUT', @c = @del OUTPUT;
        IF @del > 0
        BEGIN
            PRINT CONCAT(N'orphan-cleaned ', @rrTable, N'.', @rrCol, N' rows=', @del);
            IF NOT EXISTS (SELECT 1 FROM @affected WHERE TableName = @rrTable)
                INSERT @affected (TableName) VALUES (@rrTable);
        END
        FETCH NEXT FROM cur2 INTO @rrTable, @rrCol, @rrRefTable, @rrRefCol;
    END
    CLOSE cur2;
    DEALLOCATE cur2;

    -- 清理是显式操作：同步更新这些保留表的快照，避免后面的“设置未变”断言误报
    DECLARE @aff sysname, @affRows bigint, @affSum bigint;
    DECLARE cur2b CURSOR LOCAL FAST_FORWARD FOR SELECT TableName FROM @affected;
    OPEN cur2b;
    FETCH NEXT FROM cur2b INTO @aff;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @sql = N'SELECT @c = COUNT_BIG(*), @s = ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(*)), 0) FROM dbo.' + QUOTENAME(@aff) + N';';
        EXEC sp_executesql @sql, N'@c bigint OUTPUT, @s bigint OUTPUT', @c = @affRows OUTPUT, @s = @affSum OUTPUT;
        UPDATE dbo._mig_settings_snapshot
        SET RowCnt = @affRows, Checksum = @affSum
        WHERE TableName = @aff;
        FETCH NEXT FROM cur2b INTO @aff;
    END
    CLOSE cur2b;
    DEALLOCATE cur2b;
END

/* ---------- 3. 断言：业务表全部为 0 ---------- */
DECLARE @notEmpty nvarchar(max) = NULL, @cnt bigint;
DECLARE curX CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName FROM dbo._mig_table ORDER BY LoadOrder;
OPEN curX;
FETCH NEXT FROM curX INTO @tbl;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @c = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@tbl) + N';';
    EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @cnt OUTPUT;
    IF @cnt > 0
        SET @notEmpty = CONCAT(ISNULL(@notEmpty + N', ', N''), @tbl, N'=', @cnt);
    FETCH NEXT FROM curX INTO @tbl;
END
CLOSE curX;
DEALLOCATE curX;
IF @notEmpty IS NOT NULL
    THROW 51101, @notEmpty, 1;

COMMIT;

MERGE dbo._mig_state AS t
USING (VALUES
    (N'WipeTime', CONVERT(nvarchar(30), SYSDATETIME(), 126)),
    (N'ReportsBeforeWipe', CAST(@reportsBefore AS nvarchar(20))),
    (N'SignsBeforeWipe', CAST(@signsBefore AS nvarchar(20))),
    (N'CleanOrphansApplied', CASE WHEN @CleanOrphans = 1 THEN N'1' ELSE N'0' END)
) AS s(Item, Value)
ON t.Item = s.Item
WHEN MATCHED THEN UPDATE SET Value = s.Value
WHEN NOT MATCHED THEN INSERT (Item, Value) VALUES (s.Item, s.Value);

PRINT N'Business tables wiped, total rows deleted: ' + CAST(@total AS nvarchar(20));

/* ---------- 4. 断言：保留表行数与迁移前快照一致 ---------- */
DECLARE @keepTable sysname, @keepRows bigint, @snapRows bigint;
DECLARE cur3 CURSOR LOCAL FAST_FORWARD FOR
    SELECT TableName, RowCnt FROM dbo._mig_settings_snapshot ORDER BY TableName;
OPEN cur3;
FETCH NEXT FROM cur3 INTO @keepTable, @snapRows;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @sql = N'SELECT @c = COUNT_BIG(*) FROM dbo.' + QUOTENAME(@keepTable) + N';';
    EXEC sp_executesql @sql, N'@c bigint OUTPUT', @c = @keepRows OUTPUT;
    IF @keepRows <> @snapRows
        THROW 51102, @keepTable, 1;
    FETCH NEXT FROM cur3 INTO @keepTable, @snapRows;
END
CLOSE cur3;
DEALLOCATE cur3;
PRINT N'Retained tables unchanged';
