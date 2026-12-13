-- 项目财务总表（ProFinanceDataSummaryPage）性能支撑索引。
-- 四个明细表原先只有各自的聚集主键，按 ProjectID 聚合/关联只能全表扫描；
-- 数据量增大或优化器无法改写相关子查询时会退化为逐行扫描。
-- 这里按 ProjectID 建非聚集索引并 INCLUDE(Amount)，聚合与 LEFT JOIN 均可走索引。
-- 幂等：索引已存在则跳过。执行：sqlcmd -S localhost -U sa -P ... -d sagelightdb -i database/pro-finance-indexes.sql
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Contract_Receiveable_ProjectID'
                 AND object_id = OBJECT_ID('dbo.Contract_Receiveable'))
    CREATE NONCLUSTERED INDEX IX_Contract_Receiveable_ProjectID
        ON dbo.Contract_Receiveable (ProjectID) INCLUDE (Amount);

-- 旧版索引只 INCLUDE(Amount)；项目财务总表还要汇总 BalanceAmount，缺列时重建。
IF EXISTS (SELECT 1 FROM sys.indexes i
           WHERE i.name = 'IX_Fina_HasReceived_ProjectID'
             AND i.object_id = OBJECT_ID('dbo.Fina_HasReceived')
             AND NOT EXISTS (SELECT 1 FROM sys.index_columns ic
                             WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                               AND ic.column_id = COLUMNPROPERTY(i.object_id, 'BalanceAmount', 'ColumnId')))
    DROP INDEX IX_Fina_HasReceived_ProjectID ON dbo.Fina_HasReceived;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Fina_HasReceived_ProjectID'
                 AND object_id = OBJECT_ID('dbo.Fina_HasReceived'))
    CREATE NONCLUSTERED INDEX IX_Fina_HasReceived_ProjectID
        ON dbo.Fina_HasReceived (ProjectID) INCLUDE (Amount, BalanceAmount);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Contract_Payable_ProjectID'
                 AND object_id = OBJECT_ID('dbo.Contract_Payable'))
    CREATE NONCLUSTERED INDEX IX_Contract_Payable_ProjectID
        ON dbo.Contract_Payable (ProjectID) INCLUDE (Amount);

IF EXISTS (SELECT 1 FROM sys.indexes i
           WHERE i.name = 'IX_Fina_HasPayable_ProjectID'
             AND i.object_id = OBJECT_ID('dbo.Fina_HasPayable')
             AND NOT EXISTS (SELECT 1 FROM sys.index_columns ic
                             WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id
                               AND ic.column_id = COLUMNPROPERTY(i.object_id, 'BalanceAmount', 'ColumnId')))
    DROP INDEX IX_Fina_HasPayable_ProjectID ON dbo.Fina_HasPayable;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Fina_HasPayable_ProjectID'
                 AND object_id = OBJECT_ID('dbo.Fina_HasPayable'))
    CREATE NONCLUSTERED INDEX IX_Fina_HasPayable_ProjectID
        ON dbo.Fina_HasPayable (ProjectID) INCLUDE (Amount, BalanceAmount);

COMMIT TRANSACTION;
GO
