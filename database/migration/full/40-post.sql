SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

-- 目标库 = 当前连接库
DECLARE @SourceDb sysname = N'OldSageLightDB';

IF OBJECT_ID(N'dbo._mig_table') IS NULL
    THROW 51410, N'请先运行 00-preflight.sql', 1;
IF DB_ID(@SourceDb) = DB_ID()
    THROW 51413, N'源库与目标库不能相同', 1;
IF OBJECT_ID(N'dbo._mig_report_number') IS NULL
    THROW 51411, N'缺少编号快照表，请先运行 10-backup.sql', 1;

-- 编号快照必须早于清空（空目标库清空 0 行时豁免）
DECLARE @reportsBefore bigint = TRY_CONVERT(bigint,
        (SELECT Value FROM dbo._mig_state WHERE Item = N'ReportsBeforeWipe'));
DECLARE @snapTime datetime2 = TRY_CONVERT(datetime2,
        (SELECT Value FROM dbo._mig_state WHERE Item = N'NumberSnapshotTime'), 126);
DECLARE @wipeTime datetime2 = TRY_CONVERT(datetime2,
        (SELECT Value FROM dbo._mig_state WHERE Item = N'WipeTime'), 126);
IF ISNULL(@reportsBefore, 0) > 0
   AND (@snapTime IS NULL OR @wipeTime IS NULL OR @snapTime > @wipeTime)
    THROW 51412, N'编号快照缺失或晚于清空；请从 10-backup.sql 重跑，再依次执行 20/30/40', 1;

BEGIN TRAN;

/* ============================================================
   1. 报告名：项目名 + "-" + 子服务类名（派生值重算）
   ============================================================ */
UPDATE r
SET ReportName = LEFT(
        CASE
            WHEN LTRIM(RTRIM(p.Name)) IS NULL OR LTRIM(RTRIM(p.Name)) = ''
                THEN ISNULL(LTRIM(RTRIM(d.Name)), N'')
            WHEN LTRIM(RTRIM(d.Name)) IS NULL OR LTRIM(RTRIM(d.Name)) = ''
                THEN LTRIM(RTRIM(p.Name))
            ELSE LTRIM(RTRIM(p.Name)) + N'-' + LTRIM(RTRIM(d.Name))
        END, 200)
FROM dbo.Proj_ReportInfo r
LEFT JOIN dbo.Proj_BaseInfo p ON p.ProjectID = r.ProjectID
LEFT JOIN dbo.Sys_FileDictionary d
       ON d.FileDictionaryID = ISNULL(r.SunServiceTypeID, p.SubServiceTypeID);

/* ============================================================
   2. 回填清空前保留的报告号 / 修改号
   ============================================================ */
UPDATE r
SET ReportNumber = m.ReportNumber
FROM dbo.Proj_ReportInfo r
JOIN dbo._mig_report_number m ON m.ReportID = r.ReportID;

UPDATE s
SET ModifyNumber = m.ModifyNumber
FROM dbo.Proj_SignReport s
JOIN dbo._mig_sign_number m ON m.SignReportID = s.SignReportID;

/* ============================================================
   3. 缺失报告号：前缀 + max(尾号)+1，按 ReportID 顺序
   ============================================================ */
;WITH pre AS (
    SELECT r.ReportID,
           CASE WHEN p.ProjectID IS NULL
                THEN ISNULL(LTRIM(RTRIM(r.ReportName)), N'') + ISNULL(LTRIM(RTRIM(d.Name)), N'')
                ELSE ISNULL(LTRIM(RTRIM(p.Name)), N'') + ISNULL(LTRIM(RTRIM(d.Name)), N'')
           END AS Prefix
    FROM dbo.Proj_ReportInfo r
    LEFT JOIN dbo.Proj_BaseInfo p ON p.ProjectID = r.ProjectID
    LEFT JOIN dbo.Sys_FileDictionary d
           ON d.FileDictionaryID = ISNULL(r.SunServiceTypeID, p.SubServiceTypeID)
), used AS (
    SELECT pre.Prefix,
           TRY_CONVERT(int, SUBSTRING(r.ReportNumber, LEN(pre.Prefix) + 1, 20)) AS Seq
    FROM dbo.Proj_ReportInfo r
    JOIN pre ON pre.ReportID = r.ReportID
    WHERE r.ReportNumber IS NOT NULL
      AND LEFT(r.ReportNumber, LEN(pre.Prefix)) = pre.Prefix
), mx AS (
    SELECT Prefix, MAX(Seq) AS MaxSeq FROM used GROUP BY Prefix
), miss AS (
    SELECT pre.ReportID, pre.Prefix,
           ROW_NUMBER() OVER (PARTITION BY pre.Prefix ORDER BY pre.ReportID) AS rn
    FROM dbo.Proj_ReportInfo r
    JOIN pre ON pre.ReportID = r.ReportID
    WHERE r.ReportNumber IS NULL
)
UPDATE r
SET ReportNumber = miss.Prefix +
    CASE WHEN LEN(CAST(ISNULL(mx.MaxSeq, 0) + miss.rn AS nvarchar(10))) >= 4
         THEN CAST(ISNULL(mx.MaxSeq, 0) + miss.rn AS nvarchar(10))
         ELSE RIGHT(N'0000' + CAST(ISNULL(mx.MaxSeq, 0) + miss.rn AS nvarchar(10)), 4)
    END
FROM dbo.Proj_ReportInfo r
JOIN miss ON miss.ReportID = r.ReportID
LEFT JOIN mx ON mx.Prefix = miss.Prefix;

/* ============================================================
   4. 缺失修改号：报告号 + "-修" + max(尾号)+1，按 SignReportID 顺序
   ============================================================ */
;WITH used AS (
    SELECT s.ReportID,
           TRY_CONVERT(int, SUBSTRING(s.ModifyNumber, LEN(r.ReportNumber) + 3, 20)) AS Seq
    FROM dbo.Proj_SignReport s
    JOIN dbo.Proj_ReportInfo r ON r.ReportID = s.ReportID
    WHERE s.ModifyNumber IS NOT NULL
      AND LEFT(s.ModifyNumber, LEN(r.ReportNumber) + 2) = r.ReportNumber + N'-修'
), mx AS (
    SELECT ReportID, MAX(Seq) AS MaxSeq FROM used GROUP BY ReportID
), miss AS (
    SELECT s.SignReportID, s.ReportID, r.ReportNumber,
           ROW_NUMBER() OVER (PARTITION BY s.ReportID ORDER BY s.SignReportID) AS rn
    FROM dbo.Proj_SignReport s
    JOIN dbo.Proj_ReportInfo r ON r.ReportID = s.ReportID
    WHERE s.ModifyNumber IS NULL
)
UPDATE s
SET ModifyNumber = miss.ReportNumber + N'-修' +
    CASE WHEN LEN(CAST(ISNULL(mx.MaxSeq, 0) + miss.rn AS nvarchar(10))) >= 2
         THEN CAST(ISNULL(mx.MaxSeq, 0) + miss.rn AS nvarchar(10))
         ELSE RIGHT(N'00' + CAST(ISNULL(mx.MaxSeq, 0) + miss.rn AS nvarchar(10)), 2)
    END
FROM dbo.Proj_SignReport s
JOIN miss ON miss.SignReportID = s.SignReportID
LEFT JOIN mx ON mx.ReportID = miss.ReportID;

/* ============================================================
   5. 文件夹名与项目编号计数器
   ============================================================ */
UPDATE dbo.Proj_ReportInfo
SET ReportFolderName = N'报告信息 # ' + CAST(ReportID AS nvarchar(20));

UPDATE dbo.Proj_SignReport
SET ModifyFolderName = N'报告修改 # ' + CAST(SignReportID AS nvarchar(20));

;WITH u AS (
    SELECT r.NumberRoleID, MAX(TRY_CONVERT(int, p.SequenceNumber)) AS UsedMax
    FROM dbo.Proj_NumberRule r
    JOIN dbo.Proj_BaseInfo p
      ON p.ReferenceID = r.ReferenceID
     AND p.InstitutionID = r.InstitutionID
     AND p.Annual = r.Annual
     AND p.ServiceTypeID = r.ServiceTypeID
    GROUP BY r.NumberRoleID
)
UPDATE r
SET SequenceNumber = CASE WHEN u.UsedMax > ISNULL(r.SequenceNumber, 0) THEN u.UsedMax ELSE r.SequenceNumber END
FROM dbo.Proj_NumberRule r
JOIN u ON u.NumberRoleID = r.NumberRoleID;

/* ============================================================
   6. 断言
   ============================================================ */
IF EXISTS (SELECT 1 FROM dbo.Proj_ReportInfo
           WHERE ReportNumber IS NULL OR ReportName IS NULL OR ReportFolderName IS NULL)
    THROW 51400, N'报告存在空的名称/编号/文件夹名', 1;

IF EXISTS (SELECT 1 FROM dbo.Proj_ReportInfo
           GROUP BY ReportNumber HAVING COUNT(*) > 1)
    THROW 51401, N'ReportNumber 重复', 1;

IF EXISTS (SELECT 1 FROM dbo.Proj_SignReport
           WHERE ModifyNumber IS NULL OR ModifyFolderName IS NULL)
    THROW 51402, N'签署报告存在空的修改号/文件夹名', 1;

IF EXISTS (SELECT 1 FROM dbo.Proj_SignReport
           GROUP BY ModifyNumber HAVING COUNT(*) > 1)
    THROW 51403, N'ModifyNumber 重复', 1;

IF EXISTS (SELECT 1 FROM dbo._mig_report_number m
           JOIN dbo.Proj_ReportInfo r ON r.ReportID = m.ReportID
           WHERE r.ReportNumber <> m.ReportNumber)
    THROW 51404, N'已有报告号被改写', 1;

IF EXISTS (
    SELECT 1 FROM dbo.Proj_NumberRule r
    WHERE ISNULL(r.SequenceNumber, 0) <
          ISNULL((SELECT MAX(TRY_CONVERT(int, p.SequenceNumber))
                  FROM dbo.Proj_BaseInfo p
                  WHERE p.ReferenceID = r.ReferenceID
                    AND p.InstitutionID = r.InstitutionID
                    AND p.Annual = r.Annual
                    AND p.ServiceTypeID = r.ServiceTypeID), 0))
    THROW 51405, N'项目编号计数器仍落后于已用编号', 1;

COMMIT;

SELECT (SELECT COUNT(*) FROM dbo.Proj_ReportInfo) reports,
       (SELECT COUNT(*) FROM dbo.Proj_SignReport) signs,
       (SELECT COUNT(*) FROM dbo._mig_report_number m
        JOIN dbo.Proj_ReportInfo r ON r.ReportID = m.ReportID) preserved_reports_used,
       (SELECT COUNT(*) FROM dbo._mig_sign_number m
        JOIN dbo.Proj_SignReport s ON s.SignReportID = m.SignReportID) preserved_signs_used;
PRINT N'POST OK';
