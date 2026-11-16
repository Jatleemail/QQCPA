SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = '008013')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('008013', N'服务类型管理', '008', 'SystemManagement/ServiceTypePage.xaml',
         1, 0, 1012, NULL, NULL, 0, GETDATE(), 211);

INSERT INTO dbo.Sys_RoleModule
    (RoleID, ModuleID, CanLook, CanCreate, CanModify, CanDelete, CanManage, CreateTime, CreateUserID)
SELECT rm.RoleID, '008013', rm.CanLook, rm.CanCreate, rm.CanModify, rm.CanDelete, rm.CanManage,
       GETDATE(), 211
FROM dbo.Sys_RoleModule rm
WHERE rm.ModuleID = '008012'
  AND NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule x
                  WHERE x.RoleID = rm.RoleID AND x.ModuleID = '008013');

COMMIT TRANSACTION;
