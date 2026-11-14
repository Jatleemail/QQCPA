SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

-- 1. 发票冲销台账表
IF OBJECT_ID(N'dbo.Fina_InvoiceReversal', N'U') IS NULL
    CREATE TABLE dbo.Fina_InvoiceReversal
    (
        ReversalID       INT IDENTITY(1,1) PRIMARY KEY,
        Title            NVARCHAR(200) NOT NULL,
        OriginalInvoiceID INT NOT NULL,
        ContractID       INT NULL,
        Amount           DECIMAL(18,2) NOT NULL,
        Reason           NVARCHAR(500) NOT NULL,
        RedInvoiceNumber NVARCHAR(50) NULL,
        RedInvoiceDate   DATE NULL,
        TransationGUID   VARCHAR(50) NULL,
        Status           SMALLINT NOT NULL,
        CreateUserID     INT NULL,
        CreateTime       SMALLDATETIME NULL
    );

-- 2. 发票状态字典：已冲销 = 276
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Dictionary
               WHERE DictionaryID = 276
                 AND TableName = 'Fina_InvoiceState'
                 AND Type = 'Fina_Invoice'
                 AND Name = N'已冲销')
BEGIN
    SET IDENTITY_INSERT dbo.Sys_Dictionary ON;

    INSERT INTO dbo.Sys_Dictionary
        (DictionaryID, TableName, Type, Name, Sort, CreateTime, CreateUserID)
    VALUES
        (276, 'Fina_InvoiceState', 'Fina_Invoice', N'已冲销', 6, GETDATE(), 211);

    SET IDENTITY_INSERT dbo.Sys_Dictionary OFF;
END;

-- 3. 菜单：财务管理 / 发票冲销
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = '004005')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('004005', N'发票冲销', '004', 'FinanceManagement/InvoiceReversalListPage.xaml',
         1, 0, 405, NULL, NULL, 0, GETDATE(), 211);

INSERT INTO dbo.Sys_RoleModule
    (RoleID, ModuleID, CanLook, CanCreate, CanModify, CanDelete, CanManage, CreateTime, CreateUserID)
SELECT rm.RoleID, '004005', rm.CanLook, rm.CanCreate, rm.CanModify, rm.CanDelete, rm.CanManage,
       GETDATE(), 211
FROM dbo.Sys_RoleModule rm
WHERE rm.ModuleID = '004003'
  AND NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule x
                  WHERE x.RoleID = rm.RoleID AND x.ModuleID = '004005');

-- 3b. 表单类型级模块行：WorkflowPage 模块名映射用（不在导航菜单显示）
IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = '004005001')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('004005001', N'发票冲销', '004005', NULL, 0, 0,
         NULL, NULL, NULL, 0, GETDATE(), 211);

INSERT INTO dbo.Sys_RoleModule
    (RoleID, ModuleID, CanLook, CanCreate, CanModify, CanDelete, CanManage, CreateTime, CreateUserID)
SELECT rm.RoleID, '004005001', rm.CanLook, rm.CanCreate, rm.CanModify, rm.CanDelete, rm.CanManage,
       GETDATE(), 211
FROM dbo.Sys_RoleModule rm
WHERE rm.ModuleID = '004005'
  AND NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule x
                  WHERE x.RoleID = rm.RoleID AND x.ModuleID = '004005001');

-- 4. 流程种子：表单类型 → 流程 → 三个节点
DECLARE @FormTypeID INT, @FlowID INT, @Node1ID INT, @Node2ID INT, @Node3ID INT;

IF NOT EXISTS (SELECT 1 FROM dbo.Flow_FormType WHERE ModuleID = '004005001')
BEGIN
    INSERT INTO dbo.Flow_FormType
        (FormTypeName, ModuleID, ServiceTypeID, Description, CreateTime, CreateUserID)
    VALUES
        (N'发票冲销', '004005001', NULL, NULL, GETDATE(), 211);

    SET @FormTypeID = SCOPE_IDENTITY();
END
ELSE
    SELECT TOP 1 @FormTypeID = FormTypeID
    FROM dbo.Flow_FormType
    WHERE ModuleID = '004005001'
    ORDER BY FormTypeID;

IF NOT EXISTS (SELECT 1 FROM dbo.Flow_BaseInfo
               WHERE FormTypeID = @FormTypeID AND FlowName = N'发票冲销流程')
BEGIN
    INSERT INTO dbo.Flow_BaseInfo
        (FormTypeID, FlowName, Version, Flag, Description, CreateTime, CreateUserID)
    VALUES
        (@FormTypeID, N'发票冲销流程', 1, 1, NULL, GETDATE(), 211);

    SET @FlowID = SCOPE_IDENTITY();
END
ELSE
    SELECT TOP 1 @FlowID = FlowID
    FROM dbo.Flow_BaseInfo
    WHERE FormTypeID = @FormTypeID AND FlowName = N'发票冲销流程'
    ORDER BY FlowID;

IF NOT EXISTS (SELECT 1 FROM dbo.Flow_Node WHERE FlowID = @FlowID)
BEGIN
    INSERT INTO dbo.Flow_Node
        (NodeName, FlowID, isStartNode, CirculationMethod, CirculationRule, Roles, Users,
         isCreateNumber, Status, NextNode, SendSMS, SendEmail, Sort, Description, CreateTime, CreateUserID)
    VALUES
        (N'发起冲销申请', @FlowID, 1, 215, 211, NULL, NULL, 0, 249, NULL, NULL, NULL, 1, NULL, GETDATE(), 211);

    SET @Node1ID = SCOPE_IDENTITY();

    INSERT INTO dbo.Flow_Node
        (NodeName, FlowID, isStartNode, CirculationMethod, CirculationRule, Roles, Users,
         isCreateNumber, Status, NextNode, SendSMS, SendEmail, Sort, Description, CreateTime, CreateUserID)
    VALUES
        (N'财务审核', @FlowID, 0, 215, 211, NULL, NULL, 0, 250, NULL, NULL, NULL, 2, NULL, GETDATE(), 211);

    SET @Node2ID = SCOPE_IDENTITY();

    INSERT INTO dbo.Flow_Node
        (NodeName, FlowID, isStartNode, CirculationMethod, CirculationRule, Roles, Users,
         isCreateNumber, Status, NextNode, SendSMS, SendEmail, Sort, Description, CreateTime, CreateUserID)
    VALUES
        (N'总经理审批', @FlowID, 0, 215, 211, NULL, NULL, 0, 251, NULL, NULL, NULL, 3, NULL, GETDATE(), 211);

    SET @Node3ID = SCOPE_IDENTITY();

    UPDATE dbo.Flow_Node SET NextNode = CAST(@Node2ID AS NVARCHAR(50)) WHERE NodeID = @Node1ID;
    UPDATE dbo.Flow_Node SET NextNode = CAST(@Node3ID AS NVARCHAR(50)) WHERE NodeID = @Node2ID;
END;

COMMIT TRANSACTION;
