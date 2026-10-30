SET NOCOUNT ON;
SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Proj_ReportInfo', 'ReportNumber') IS NULL
    ALTER TABLE dbo.Proj_ReportInfo ADD ReportNumber nvarchar(300) NULL;
IF COL_LENGTH('dbo.Proj_ReportInfo', 'ReportFolderName') IS NULL
    ALTER TABLE dbo.Proj_ReportInfo ADD ReportFolderName nvarchar(300) NULL;
IF COL_LENGTH('dbo.Proj_SignReport', 'ModifyNumber') IS NULL
    ALTER TABLE dbo.Proj_SignReport ADD ModifyNumber nvarchar(300) NULL;
IF COL_LENGTH('dbo.Proj_SignReport', 'ModifyFolderName') IS NULL
    ALTER TABLE dbo.Proj_SignReport ADD ModifyFolderName nvarchar(300) NULL;

COMMIT TRANSACTION;
GO

-- 历史报告编号回填：前缀 = 项目名称 + 服务子类名称；同前缀共用序号（同名项目跨库也不能撞号）。
-- 组内按 ReportID 升序，序号接在已有序号之后。
BEGIN TRANSACTION;

;WITH base AS (
    SELECT LEFT(ReportNumber, LEN(ReportNumber) - 4) AS Prefix,
           MAX(TRY_CAST(RIGHT(ReportNumber, 4) AS int)) AS MaxSeq
    FROM dbo.Proj_ReportInfo
    WHERE ReportNumber IS NOT NULL AND LEN(ReportNumber) > 4
    GROUP BY LEFT(ReportNumber, LEN(ReportNumber) - 4)
), todo AS (
    SELECT r.ReportID,
           LTRIM(RTRIM(ISNULL(p.Name, ISNULL(r.ReportName, ''))))
             + LTRIM(RTRIM(ISNULL(sub.Name, ''))) AS Prefix,
           ROW_NUMBER() OVER (
               PARTITION BY LTRIM(RTRIM(ISNULL(p.Name, ISNULL(r.ReportName, ''))))
                          + LTRIM(RTRIM(ISNULL(sub.Name, '')))
               ORDER BY r.ReportID) AS Rn
    FROM dbo.Proj_ReportInfo r
    LEFT JOIN dbo.Proj_BaseInfo p ON p.ProjectID = r.ProjectID
    LEFT JOIN dbo.Sys_FileDictionary sub
           ON sub.FileDictionaryID = ISNULL(r.SunServiceTypeID, p.SubServiceTypeID)
    WHERE r.ReportNumber IS NULL
)
UPDATE r
SET ReportNumber = t.Prefix + RIGHT('0000' + CAST(ISNULL(b.MaxSeq, 0) + t.Rn AS varchar(10)), 4),
    ReportFolderName = N'报告信息 # ' + CAST(r.ReportID AS nvarchar(20))
FROM dbo.Proj_ReportInfo r
JOIN todo t ON t.ReportID = r.ReportID
LEFT JOIN base b ON b.Prefix = t.Prefix;

COMMIT TRANSACTION;
GO

-- 历史修改编号回填：报告编号 + -修NN，按 SignReportID 升序；文件夹名钉成旧名。
BEGIN TRANSACTION;

;WITH base AS (
    SELECT s.ReportID,
           MAX(TRY_CAST(RIGHT(s.ModifyNumber, 2) AS int)) AS MaxSeq
    FROM dbo.Proj_SignReport s
    WHERE s.ModifyNumber IS NOT NULL
    GROUP BY s.ReportID
), todo AS (
    SELECT s.SignReportID,
           s.ReportID,
           ROW_NUMBER() OVER (PARTITION BY s.ReportID ORDER BY s.SignReportID) AS Rn
    FROM dbo.Proj_SignReport s
    WHERE s.ModifyNumber IS NULL
)
UPDATE s
SET ModifyNumber = r.ReportNumber + N'-修'
        + RIGHT('00' + CAST(ISNULL(b.MaxSeq, 0) + t.Rn AS varchar(10)), 2),
    ModifyFolderName = N'报告修改 # ' + CAST(s.SignReportID AS nvarchar(20))
FROM dbo.Proj_SignReport s
JOIN todo t ON t.SignReportID = s.SignReportID
JOIN dbo.Proj_ReportInfo r ON r.ReportID = s.ReportID
LEFT JOIN base b ON b.ReportID = t.ReportID
WHERE r.ReportNumber IS NOT NULL;

COMMIT TRANSACTION;
GO

-- 修复旧版本脚本（按项目分组）留下的同前缀重号：仅在检测到重复时重排一次。
-- 唯一索引建好后不会再出现重复，本块后续迁移自然跳过。
IF EXISTS (SELECT 1 FROM dbo.Proj_ReportInfo
           WHERE ReportNumber IS NOT NULL
           GROUP BY ReportNumber HAVING COUNT(*) > 1)
BEGIN
    BEGIN TRANSACTION;

    ;WITH numbered AS (
        SELECT ReportID,
               LEFT(ReportNumber, LEN(ReportNumber) - 4) AS Prefix,
               ROW_NUMBER() OVER (
                   PARTITION BY LEFT(ReportNumber, LEN(ReportNumber) - 4)
                   ORDER BY ReportID) AS Rn
        FROM dbo.Proj_ReportInfo
        WHERE ReportNumber IS NOT NULL
    )
    UPDATE r
    SET ReportNumber = n.Prefix + RIGHT('0000' + CAST(n.Rn AS varchar(10)), 4)
    FROM dbo.Proj_ReportInfo r
    JOIN numbered n ON n.ReportID = r.ReportID;

    ;WITH numbered AS (
        SELECT SignReportID, ReportID,
               ROW_NUMBER() OVER (PARTITION BY ReportID ORDER BY SignReportID) AS Rn
        FROM dbo.Proj_SignReport
    )
    UPDATE s
    SET ModifyNumber = r.ReportNumber + N'-修' + RIGHT('00' + CAST(n.Rn AS varchar(10)), 2)
    FROM dbo.Proj_SignReport s
    JOIN numbered n ON n.SignReportID = s.SignReportID
    JOIN dbo.Proj_ReportInfo r ON r.ReportID = s.ReportID
    WHERE r.ReportNumber IS NOT NULL;

    COMMIT TRANSACTION;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'UX_Proj_ReportInfo_ReportNumber'
                 AND object_id = OBJECT_ID('dbo.Proj_ReportInfo'))
    CREATE UNIQUE NONCLUSTERED INDEX UX_Proj_ReportInfo_ReportNumber
        ON dbo.Proj_ReportInfo(ReportNumber)
        WHERE ReportNumber IS NOT NULL;
GO
