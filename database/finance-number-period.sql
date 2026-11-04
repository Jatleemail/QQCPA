/* ============================================================
   财务编号与已收起止时间
   ------------------------------------------------------------
   1. 四张财务表新增编号列（创建时自动生成：YS/SK/YF/FK + 三位序号）
   2. 已收明细新增开始/结束时间（财务服务项目必填）
   3. 新增发号表 Fin_NumberSequence，每类一个全局计数器
   幂等：可重复执行。
   ============================================================ */
SET XACT_ABORT ON;
BEGIN TRANSACTION;

-- 1. 编号列 ---------------------------------------------------
IF COL_LENGTH('dbo.Contract_Receiveable', 'ReceiveableNumber') IS NULL
    ALTER TABLE dbo.Contract_Receiveable ADD ReceiveableNumber nvarchar(20) NULL;

IF COL_LENGTH('dbo.Contract_Payable', 'PayableNumber') IS NULL
    ALTER TABLE dbo.Contract_Payable ADD PayableNumber nvarchar(20) NULL;

IF COL_LENGTH('dbo.Fina_HasReceived', 'HasReceivedNumber') IS NULL
    ALTER TABLE dbo.Fina_HasReceived ADD HasReceivedNumber nvarchar(20) NULL;

IF COL_LENGTH('dbo.Fina_HasPayable', 'HasPayableNumber') IS NULL
    ALTER TABLE dbo.Fina_HasPayable ADD HasPayableNumber nvarchar(20) NULL;

-- 2. 已收起止时间 ---------------------------------------------
IF COL_LENGTH('dbo.Fina_HasReceived', 'BeginTime') IS NULL
    ALTER TABLE dbo.Fina_HasReceived ADD BeginTime smalldatetime NULL;

IF COL_LENGTH('dbo.Fina_HasReceived', 'EndTime') IS NULL
    ALTER TABLE dbo.Fina_HasReceived ADD EndTime smalldatetime NULL;

-- 3. 发号表 ---------------------------------------------------
IF OBJECT_ID(N'dbo.Fin_NumberSequence', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Fin_NumberSequence
    (
        SeqType   char(2) NOT NULL CONSTRAINT PK_Fin_NumberSequence PRIMARY KEY,
        LastValue int     NOT NULL
    );

    INSERT INTO dbo.Fin_NumberSequence (SeqType, LastValue)
    VALUES ('YS', 0), ('SK', 0), ('YF', 0), ('FK', 0);
END
ELSE
BEGIN
    -- 兼容表已存在但缺少某类计数器的场景
    INSERT INTO dbo.Fin_NumberSequence (SeqType, LastValue)
    SELECT v.SeqType, 0
    FROM (VALUES ('YS'), ('SK'), ('YF'), ('FK')) AS v(SeqType)
    WHERE NOT EXISTS (SELECT 1 FROM dbo.Fin_NumberSequence s WHERE s.SeqType = v.SeqType);
END

-- 新列在同一批次内不可引用（编译期解析），索引放到下一批
GO
-- 过滤索引要求这两个 SET 选项为 ON（sqlcmd 默认可能为 OFF）
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;

-- 4. 编号唯一（过滤 NULL：历史记录不补号）--------------------
IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'UX_Contract_Receiveable_ReceiveableNumber')
    CREATE UNIQUE INDEX UX_Contract_Receiveable_ReceiveableNumber
        ON dbo.Contract_Receiveable (ReceiveableNumber)
        WHERE ReceiveableNumber IS NOT NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'UX_Contract_Payable_PayableNumber')
    CREATE UNIQUE INDEX UX_Contract_Payable_PayableNumber
        ON dbo.Contract_Payable (PayableNumber)
        WHERE PayableNumber IS NOT NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'UX_Fina_HasReceived_HasReceivedNumber')
    CREATE UNIQUE INDEX UX_Fina_HasReceived_HasReceivedNumber
        ON dbo.Fina_HasReceived (HasReceivedNumber)
        WHERE HasReceivedNumber IS NOT NULL;

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE name = 'UX_Fina_HasPayable_HasPayableNumber')
    CREATE UNIQUE INDEX UX_Fina_HasPayable_HasPayableNumber
        ON dbo.Fina_HasPayable (HasPayableNumber)
        WHERE HasPayableNumber IS NOT NULL;

COMMIT TRANSACTION;
GO
