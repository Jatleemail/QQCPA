SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Proj_ReportInfo', 'ReportName') IS NULL
    ALTER TABLE dbo.Proj_ReportInfo ADD ReportName nvarchar(200) NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Proj_ReportInfo_ProjectID'
                 AND object_id = OBJECT_ID('dbo.Proj_ReportInfo'))
    CREATE NONCLUSTERED INDEX IX_Proj_ReportInfo_ProjectID
        ON dbo.Proj_ReportInfo(ProjectID);
GO
-- UPDATE 必须单独成批：同一批次在编译期就要解析 ReportName，此时新列尚未创建会报 207。
-- 事务跨 GO 仍由同一连接持有，最终一起提交（同 contract-project-relation.sql 的写法）。

UPDATE r
SET ReportName =
    CASE
        WHEN LTRIM(RTRIM(ISNULL(p.Name, ''))) = ''
            THEN LTRIM(RTRIM(ISNULL(sub.Name, '')))
        WHEN LTRIM(RTRIM(ISNULL(sub.Name, ''))) = ''
            THEN LTRIM(RTRIM(p.Name))
        ELSE LTRIM(RTRIM(p.Name)) + '-' + LTRIM(RTRIM(sub.Name))
    END
FROM dbo.Proj_ReportInfo r
LEFT JOIN dbo.Proj_BaseInfo p ON p.ProjectID = r.ProjectID
LEFT JOIN dbo.Sys_FileDictionary sub
       ON sub.FileDictionaryID = COALESCE(r.SunServiceTypeID, p.SubServiceTypeID);

COMMIT TRANSACTION;
