SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Contract_BaseInfo', 'ContractNumber') IS NULL
    ALTER TABLE dbo.Contract_BaseInfo ADD ContractNumber nvarchar(200) NULL;

IF COL_LENGTH('dbo.Contract_BaseInfo', 'IsAutoCreated') IS NULL
    ALTER TABLE dbo.Contract_BaseInfo ADD IsAutoCreated bit NOT NULL
        CONSTRAINT DF_Contract_BaseInfo_IsAutoCreated DEFAULT(0);
GO

;WITH calc AS (
    SELECT c.ContractID,
           CASE WHEN nr.Expression IS NULL THEN NULL
                ELSE REPLACE(REPLACE(REPLACE(nr.Expression,
                    '{CustomerName}', ISNULL(cust.Name, '')),
                    '{Annual}', ISNULL(c.Annual, '')),
                    '{SequenceNumber}', ISNULL(NULLIF(c.SequenceNumber, ''), ''))
           END AS NewNumber
    FROM dbo.Contract_BaseInfo c
    OUTER APPLY (
        SELECT TOP 1 pn.Expression
        FROM dbo.Contract_NumberRule pn
        INNER JOIN dbo.Sys_Institution si ON pn.InstitutionID = si.InstitutionID
        WHERE pn.Annual = c.Annual
          AND CHARINDEX(',' + CAST(pn.InstitutionID AS nvarchar(20)) + ',',
                        ',' + ISNULL(c.InstitutionID, '') + ',') > 0
    ) nr
    OUTER APPLY (
        SELECT TOP 1 co.Name
        FROM dbo.Cust_Organization co
        WHERE co.CustID IN (
            SELECT TRY_CAST(s.value AS int)
            FROM STRING_SPLIT(ISNULL(c.Customers, ''), ',') s)
    ) cust
    -- 自动创建合同在编号流程生成前本就允许为 NULL；重跑脚本不能把它冻住。
    WHERE c.ContractNumber IS NULL
      AND c.IsAutoCreated = 0
)
UPDATE c
SET ContractNumber = calc.NewNumber
FROM dbo.Contract_BaseInfo c
INNER JOIN calc ON calc.ContractID = c.ContractID;

COMMIT TRANSACTION;
