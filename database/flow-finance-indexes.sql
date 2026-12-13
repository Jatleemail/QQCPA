-- 流程进度与财务台账列表的支撑索引。
-- 项目列表按 TransationGUID 取当前节点；收款/付款/发票/冲销列表按日期、关键字分页。
-- 幂等：索引已存在则跳过。执行：
--   sqlcmd -S localhost -U sa -P ... -d sagelightdb -i database/flow-finance-indexes.sql
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Flow_DealTransation_TransationGuid'
                 AND object_id = OBJECT_ID('dbo.Flow_DealTransation'))
    CREATE NONCLUSTERED INDEX IX_Flow_DealTransation_TransationGuid
        ON dbo.Flow_DealTransation (TransationGUID) INCLUDE (NodeID, IsCurrentDeal);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Fina_RealCollection_RealCollectionTime'
                 AND object_id = OBJECT_ID('dbo.Fina_RealCollection'))
    CREATE NONCLUSTERED INDEX IX_Fina_RealCollection_RealCollectionTime
        ON dbo.Fina_RealCollection (RealCollectionTime) INCLUDE (Title, Amount, SerialNumber);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Fina_RealPayable_PayableTime'
                 AND object_id = OBJECT_ID('dbo.Fina_RealPayable'))
    CREATE NONCLUSTERED INDEX IX_Fina_RealPayable_PayableTime
        ON dbo.Fina_RealPayable (PayableTime) INCLUDE (Title, Amount, SerialNumber);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Fina_HasReceived_RealCollectionID'
                 AND object_id = OBJECT_ID('dbo.Fina_HasReceived'))
    CREATE NONCLUSTERED INDEX IX_Fina_HasReceived_RealCollectionID
        ON dbo.Fina_HasReceived (RealCollectionID) INCLUDE (ProjectID, Amount, BalanceAmount);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Fina_HasPayable_RealPayableID'
                 AND object_id = OBJECT_ID('dbo.Fina_HasPayable'))
    CREATE NONCLUSTERED INDEX IX_Fina_HasPayable_RealPayableID
        ON dbo.Fina_HasPayable (RealPayableID) INCLUDE (ProjectID, Amount, BalanceAmount);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Fina_Invoice_CreateTime'
                 AND object_id = OBJECT_ID('dbo.Fina_Invoice'))
    CREATE NONCLUSTERED INDEX IX_Fina_Invoice_CreateTime
        ON dbo.Fina_Invoice (CreateTime) INCLUDE (Status, ContractID, CustomerID, InvoiceDate);

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'IX_Fina_InvoiceReversal_CreateTime'
                 AND object_id = OBJECT_ID('dbo.Fina_InvoiceReversal'))
    CREATE NONCLUSTERED INDEX IX_Fina_InvoiceReversal_CreateTime
        ON dbo.Fina_InvoiceReversal (CreateTime) INCLUDE (Status, OriginalInvoiceID);

COMMIT TRANSACTION;
GO
