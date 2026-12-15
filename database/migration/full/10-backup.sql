SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

-- 目标库 = 当前连接库。正式执行时把 @BackupPath 换成带日期的文件名。
DECLARE @BackupPath nvarchar(400) = N'C:\Work\Project\QQCPA\artifacts\migration-full\target-before-migration.bak';

DECLARE @sql nvarchar(max) =
    N'BACKUP DATABASE ' + QUOTENAME(DB_NAME()) +
    N' TO DISK = N''' + REPLACE(@BackupPath, '''', '''''') + N''' WITH COPY_ONLY, INIT, CHECKSUM;';
EXEC sp_executesql @sql;

IF OBJECT_ID(N'dbo.Proj_ReportInfo') IS NULL OR OBJECT_ID(N'dbo.Proj_SignReport') IS NULL
    THROW 51300, N'目标库缺少 Proj_ReportInfo / Proj_SignReport，确认目标库是否正确', 1;

DROP TABLE IF EXISTS dbo._mig_report_number, dbo._mig_sign_number;

SELECT ReportID, ReportNumber
INTO dbo._mig_report_number
FROM dbo.Proj_ReportInfo
WHERE ReportNumber IS NOT NULL;

SELECT SignReportID, ModifyNumber
INTO dbo._mig_sign_number
FROM dbo.Proj_SignReport
WHERE ModifyNumber IS NOT NULL;

ALTER TABLE dbo._mig_report_number ADD PRIMARY KEY (ReportID);
ALTER TABLE dbo._mig_sign_number ADD PRIMARY KEY (SignReportID);

-- 记录快照时间与行数，供 20/40/90 校验执行顺序
IF OBJECT_ID(N'dbo._mig_state') IS NULL
    THROW 51301, N'请先运行 00-preflight.sql', 1;

MERGE dbo._mig_state AS t
USING (VALUES
    (N'NumberSnapshotTime', CONVERT(nvarchar(30), SYSDATETIME(), 126)),
    (N'NumberSnapshotRows', CAST((SELECT COUNT(*) FROM dbo._mig_report_number) AS nvarchar(20)))
) AS s(Item, Value)
ON t.Item = s.Item
WHEN MATCHED THEN UPDATE SET Value = s.Value
WHEN NOT MATCHED THEN INSERT (Item, Value) VALUES (s.Item, s.Value);

SELECT (SELECT COUNT(*) FROM dbo._mig_report_number) report_map,
       (SELECT COUNT(*) FROM dbo._mig_sign_number) sign_map;
