SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = '003007')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('003007', N'项目报告', '003', 'ProjectManagement/ProjectReportListPage.xaml',
         1, 0, 310, NULL, NULL, 0, GETDATE(), 211);

INSERT INTO dbo.Sys_RoleModule
    (RoleID, ModuleID, CanLook, CanCreate, CanModify, CanDelete, CanManage, CreateTime, CreateUserID)
SELECT rm.RoleID, '003007', rm.CanLook, rm.CanCreate, rm.CanModify, rm.CanDelete, rm.CanManage,
       GETDATE(), 211
FROM dbo.Sys_RoleModule rm
WHERE rm.ModuleID = '003002002'
  AND NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule x
                  WHERE x.RoleID = rm.RoleID AND x.ModuleID = '003007');

COMMIT TRANSACTION;
