SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF COL_LENGTH('dbo.Sys_UserLog', 'ModuleName') IS NULL
    ALTER TABLE dbo.Sys_UserLog ADD ModuleName NVARCHAR(50) NULL;

IF EXISTS (SELECT 1 FROM sys.columns
           WHERE object_id = OBJECT_ID('dbo.Sys_UserLog')
             AND name = 'WorkContent'
             AND max_length BETWEEN 1 AND 999)
    ALTER TABLE dbo.Sys_UserLog ALTER COLUMN WorkContent NVARCHAR(500) NULL;

GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes
               WHERE object_id = OBJECT_ID('dbo.Sys_UserLog')
                 AND name = 'IX_Sys_UserLog_CreateTime')
    CREATE NONCLUSTERED INDEX IX_Sys_UserLog_CreateTime
        ON dbo.Sys_UserLog(CreateTime DESC)
        INCLUDE (UserID, WorkType, ModuleName);

IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = '008014')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('008014', N'用户日志', '008', 'SystemManagement/LogPage.xaml',
         1, 0, 1014, N'Documents.png', NULL, 0, GETDATE(), 211);

UPDATE dbo.Sys_UserLog SET WorkType = N'登录' WHERE WorkType = 'Login';
UPDATE dbo.Sys_UserLog SET WorkType = N'退出' WHERE WorkType = 'Logout';
UPDATE dbo.Sys_UserLog
   SET ModuleName = N'系统登录'
 WHERE ModuleName IS NULL AND WorkType IN (N'登录', N'退出');

COMMIT TRANSACTION;
