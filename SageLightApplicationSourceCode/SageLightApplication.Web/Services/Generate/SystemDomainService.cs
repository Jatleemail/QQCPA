
namespace SageLightApplication.Web.Services
{
    using System.Data;
    using System.Linq;
    using System.ServiceModel.DomainServices.EntityFramework;
    using System.ServiceModel.DomainServices.Hosting;
    using SageLightApplication.Web.Models;
    using System.ServiceModel.DomainServices.Server;
    using SageLightApplication.Lib.Definitions;
    using SageLightApplication.Web.Helper;
using System.Collections.Generic;
    using System;


    // 使用 SageLightDBEntities 上下文实现应用程序逻辑。
    // TODO: 将应用程序逻辑添加到这些方法中或其他方法中。
    // TODO: 连接身份验证(Windows/ASP.NET Forms)并取消注释以下内容，以禁用匿名访问
    //还可考虑添加角色，以根据需要限制访问。
    // [RequiresAuthentication]
    [EnableClientAccess()]
    public partial class SystemDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {
        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_USBToken”查询添加顺序。
        [Query(IsDefault = true)]
        private IQueryable<Sys_USBToken> GetSys_USBToken()
        {
            return this.ObjectContext.Sys_USBToken;
        }

        private void InsertSys_USBToken(Sys_USBToken sys_USBToken)
        {
            if ((sys_USBToken.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_USBToken, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_USBToken.AddObject(sys_USBToken);
            }
        }

        private void UpdateSys_USBToken(Sys_USBToken currentSys_USBToken)
        {
            this.ObjectContext.Sys_USBToken.AttachAsModified(currentSys_USBToken, this.ChangeSet.GetOriginal(currentSys_USBToken));
        }

        private void DeleteSys_USBToken(Sys_USBToken sys_USBToken)
        {
            if ((sys_USBToken.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_USBToken, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_USBToken.Attach(sys_USBToken);
                this.ObjectContext.Sys_USBToken.DeleteObject(sys_USBToken);
            }
        }

         // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_FileDictionary”查询添加顺序。
        public IQueryable<Sys_FileDictionary> GetSys_FileDictionary()
        {
            return this.ObjectContext.Sys_FileDictionary;
        }

        public void InsertSys_FileDictionary(Sys_FileDictionary sys_FileDictionary)
        {
            if ((sys_FileDictionary.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_FileDictionary, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_FileDictionary.AddObject(sys_FileDictionary);
            }
        }

        public void UpdateSys_FileDictionary(Sys_FileDictionary currentSys_FileDictionary)
        {
            this.ObjectContext.Sys_FileDictionary.AttachAsModified(currentSys_FileDictionary, this.ChangeSet.GetOriginal(currentSys_FileDictionary));
        }

        public void DeleteSys_FileDictionary(Sys_FileDictionary sys_FileDictionary)
        {
            if ((sys_FileDictionary.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_FileDictionary, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_FileDictionary.Attach(sys_FileDictionary);
                this.ObjectContext.Sys_FileDictionary.DeleteObject(sys_FileDictionary);
            }
        }
    
        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_Dictionary”查询添加顺序。
        public IQueryable<Sys_Dictionary> GetSys_Dictionary()
        {
            return this.ObjectContext.Sys_Dictionary;
        }

        public void InsertSys_Dictionary(Sys_Dictionary sys_Institution)
        {
            if ((sys_Institution.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Institution, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_Dictionary.AddObject(sys_Institution);
            }
        }

        public void UpdateSys_Institution(Sys_Dictionary currentSys_Institution)
        {
            this.ObjectContext.Sys_Dictionary.AttachAsModified(currentSys_Institution, this.ChangeSet.GetOriginal(currentSys_Institution));
        }

        public void DeleteSys_Institution(Sys_Dictionary sys_Institution)
        {
            if ((sys_Institution.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Institution, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_Dictionary.Attach(sys_Institution);
                this.ObjectContext.Sys_Dictionary.DeleteObject(sys_Institution);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_Institution”查询添加顺序。
        public IQueryable<Sys_Institution> GetSys_Institution()
        {
            return this.ObjectContext.Sys_Institution;
        }
   
        public void InsertSys_Institution(Sys_Institution sys_Institution)
        {
            if ((sys_Institution.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Institution, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_Institution.AddObject(sys_Institution);
            }
        }

        public void UpdateSys_Institution(Sys_Institution currentSys_Institution)
        {
            this.ObjectContext.Sys_Institution.AttachAsModified(currentSys_Institution, this.ChangeSet.GetOriginal(currentSys_Institution));
        }

        public void DeleteSys_Institution(Sys_Institution sys_Institution)
        {
            if ((sys_Institution.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Institution, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_Institution.Attach(sys_Institution);
                this.ObjectContext.Sys_Institution.DeleteObject(sys_Institution);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_Module”查询添加顺序。
        public IQueryable<Sys_Module> GetSys_Module()
        {
            return this.ObjectContext.Sys_Module;
        }

        public void InsertSys_Module(Sys_Module sys_Module)
        {
            if ((sys_Module.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Module, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_Module.AddObject(sys_Module);
            }
        }

        public void UpdateSys_Module(Sys_Module currentSys_Module)
        {
            this.ObjectContext.Sys_Module.AttachAsModified(currentSys_Module, this.ChangeSet.GetOriginal(currentSys_Module));
        }

        public void DeleteSys_Module(Sys_Module sys_Module)
        {
            if ((sys_Module.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Module, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_Module.Attach(sys_Module);
                this.ObjectContext.Sys_Module.DeleteObject(sys_Module);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_Organization”查询添加顺序。
        public IQueryable<Sys_Organization> GetSys_Organization()
        {
            return this.ObjectContext.Sys_Organization;
        }

        public void InsertSys_Organization(Sys_Organization sys_Organization)
        {
            if ((sys_Organization.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Organization, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_Organization.AddObject(sys_Organization);
            }
        }

        public void UpdateSys_Organization(Sys_Organization currentSys_Organization)
        {
            this.ObjectContext.Sys_Organization.AttachAsModified(currentSys_Organization, this.ChangeSet.GetOriginal(currentSys_Organization));
        }

        public void DeleteSys_Organization(Sys_Organization sys_Organization)
        {
            if ((sys_Organization.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Organization, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_Organization.Attach(sys_Organization);
                this.ObjectContext.Sys_Organization.DeleteObject(sys_Organization);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_Role”查询添加顺序。
        public IQueryable<Sys_Role> GetSys_Role()
        {
            return this.ObjectContext.Sys_Role;
        }

        public void InsertSys_Role(Sys_Role sys_Role)
        {
            if ((sys_Role.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Role, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_Role.AddObject(sys_Role);
            }
        }

        public void UpdateSys_Role(Sys_Role currentSys_Role)
        {
            this.ObjectContext.Sys_Role.AttachAsModified(currentSys_Role, this.ChangeSet.GetOriginal(currentSys_Role));
        }

        public void DeleteSys_Role(Sys_Role sys_Role)
        {
            if ((sys_Role.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Role, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_Role.Attach(sys_Role);
                this.ObjectContext.Sys_Role.DeleteObject(sys_Role);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_RoleModule”查询添加顺序。
        public IQueryable<Sys_RoleModule> GetSys_RoleModule()
        {
            return this.ObjectContext.Sys_RoleModule;
        }

        public void InsertSys_RoleModule(Sys_RoleModule sys_RoleModule)
        {
            if ((sys_RoleModule.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_RoleModule, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_RoleModule.AddObject(sys_RoleModule);
            }
        }

        public void UpdateSys_RoleModule(Sys_RoleModule currentSys_RoleModule)
        {
            this.ObjectContext.Sys_RoleModule.AttachAsModified(currentSys_RoleModule, this.ChangeSet.GetOriginal(currentSys_RoleModule));
        }

        public void DeleteSys_RoleModule(Sys_RoleModule sys_RoleModule)
        {
            if ((sys_RoleModule.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_RoleModule, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_RoleModule.Attach(sys_RoleModule);
                this.ObjectContext.Sys_RoleModule.DeleteObject(sys_RoleModule);
            }
        }        

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_User”查询添加顺序。
        public IQueryable<Sys_User> GetSys_User()
        {
            return this.ObjectContext.Sys_User;
        }

        public void InsertSys_User(Sys_User sys_User)
        {
            //使用加密锁加密
            //RY3_RockeyModel_X86 tempRY3 = new RY3_RockeyModel_X86();
            //RY3_Result tempresult;
            //string MDD5Paddword = string.Empty;
            ////经过加密狗计算密码密文
            //tempresult = tempRY3.MakeMD5Password(sys_User.EncryptPassword);

            //if (tempresult.ErrorID != null)
            //{
            //    MDD5Paddword = RY3_DEFINE.Instance.GetErrorName((uint)tempresult.ErrorID);
            //}
            //else
            //{
            //    MDD5Paddword = (string)tempresult.Result;
            //}
            //sys_User.EncryptPassword = MDD5Paddword;

            //系统自动生成
            if ((sys_User.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_User, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_User.AddObject(sys_User);
                try
                {
                     ForumsService.Instance.RegisteNewUser(sys_User.Name,"123465",sys_User.Email);
                }
                catch (Exception e)
                {
                    //todo:需要添加异常处理 
                    LogSystem.LogSystem.WriteErrorLog(e.Message, Constants.LogSystemType.ErrorLog, 0);
                }

            }
        }

        public void UpdateSys_User(Sys_User currentSys_User)
        {
            //读取原用户信息以判断密码是否改变
            string rEncryptPassword = this.ObjectContext.spGetEncryptPasswordByUserID(currentSys_User.UserID).SingleOrDefault();

            if (rEncryptPassword != null)
            {
                if (rEncryptPassword != currentSys_User.EncryptPassword)
                {
                    //经过加密狗计算密码密文
                    //RY3_RockeyModel_X86 tempRY3 = new RY3_RockeyModel_X86();
                    //RY3_Result tempresult;
                    //string MDD5Paddword = string.Empty;
                    //tempresult = tempRY3.MakeMD5Password(currentSys_User.EncryptPassword);

                    //if (tempresult.ErrorID != null)
                    //{
                    //    MDD5Paddword = RY3_DEFINE.Instance.GetErrorName((uint)tempresult.ErrorID);
                    //}
                    //else
                    //{
                    //    MDD5Paddword = (string)tempresult.Result;
                    //}
                    //currentSys_User.EncryptPassword = MDD5Paddword;
                }
            }
            //系统自动生成
            this.ObjectContext.Sys_User.AttachAsModified(currentSys_User, this.ChangeSet.GetOriginal(currentSys_User));
        }

        public void DeleteSys_User(Sys_User sys_User)
        {
            if ((sys_User.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_User, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_User.Attach(sys_User);
                this.ObjectContext.Sys_User.DeleteObject(sys_User);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_UserLog”查询添加顺序。
        public IQueryable<Sys_UserLog> GetSys_UserLog()
        {
            return this.ObjectContext.Sys_UserLog;
        }

        public void InsertSys_UserLog(Sys_UserLog sys_UserLog)
        {
            if ((sys_UserLog.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_UserLog, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_UserLog.AddObject(sys_UserLog);
            }
        }

        public void UpdateSys_UserLog(Sys_UserLog currentSys_UserLog)
        {
            this.ObjectContext.Sys_UserLog.AttachAsModified(currentSys_UserLog, this.ChangeSet.GetOriginal(currentSys_UserLog));
        }

        public void DeleteSys_UserLog(Sys_UserLog sys_UserLog)
        {
            if ((sys_UserLog.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_UserLog, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_UserLog.Attach(sys_UserLog);
                this.ObjectContext.Sys_UserLog.DeleteObject(sys_UserLog);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_UserRole”查询添加顺序。
        public IQueryable<Sys_UserRole> GetSys_UserRole()
        {
            return this.ObjectContext.Sys_UserRole;
        }

        public void InsertSys_UserRole(Sys_UserRole sys_UserRole)
        {
            if ((sys_UserRole.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_UserRole, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_UserRole.AddObject(sys_UserRole);
            }
        }

        public void UpdateSys_UserRole(Sys_UserRole currentSys_UserRole)
        {
            this.ObjectContext.Sys_UserRole.AttachAsModified(currentSys_UserRole, this.ChangeSet.GetOriginal(currentSys_UserRole));
        }

        public void DeleteSys_UserRole(Sys_UserRole sys_UserRole)
        {
            if ((sys_UserRole.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_UserRole, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_UserRole.Attach(sys_UserRole);
                this.ObjectContext.Sys_UserRole.DeleteObject(sys_UserRole);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_UserRole”查询添加顺序。
        public IQueryable<Sys_Information> GetSys_Information()
        {
            return this.ObjectContext.Sys_Information;
        }
        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_InformationDetail”查询添加顺序。
        public IQueryable<Sys_InformationDetail> GetSys_InformationDetail()
        {
            return this.ObjectContext.Sys_InformationDetail;
        }

        public void InsertSys_InformationDetail(Sys_InformationDetail sys_InformationDetail)
        {
            if ((sys_InformationDetail.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_InformationDetail, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_InformationDetail.AddObject(sys_InformationDetail);
            }
        }
        public void SaveSys_InformationDetail(Sys_InformationDetail currentSys_InformationDetail)
        {
            this.ObjectContext.Sys_InformationDetail.AttachAsModified(currentSys_InformationDetail, this.ChangeSet.GetOriginal(currentSys_InformationDetail));
        }
        public void UpdateSys_InformationDetail(Sys_InformationDetail currentSys_InformationDetail)
        {
            this.ObjectContext.Sys_InformationDetail.AttachAsModified(currentSys_InformationDetail, this.ChangeSet.GetOriginal(currentSys_InformationDetail));
        }

        public void DeleteSys_InformationDetail(Sys_InformationDetail sys_InformationDetail)
        {
            if ((sys_InformationDetail.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_InformationDetail, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_InformationDetail.Attach(sys_InformationDetail);
                this.ObjectContext.Sys_InformationDetail.DeleteObject(sys_InformationDetail);
            }
        }
        public void spSys_InformationDetailHandleProcedure(int status, int detailID,string commandname)
        {
            ObjectContext.spSys_InformationDetailHandle(commandname, status, detailID);
        }
        
        public void InsertSys_UserRole(Sys_Information sys_Information)
        {
            if ((sys_Information.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Information, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_Information.AddObject(sys_Information);
            }
        }

        public void UpdateSys_UserRole(Sys_Information currentSys_Information)
        {
            this.ObjectContext.Sys_Information.AttachAsModified(currentSys_Information, this.ChangeSet.GetOriginal(currentSys_Information));
        }

        public void DeleteSys_UserRole(Sys_Information sys_Information)
        {
            if ((sys_Information.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Information, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_Information.Attach(sys_Information);
                this.ObjectContext.Sys_Information.DeleteObject(sys_Information);
            }
        }

        /// <summary>
        /// 更新存储过程spGetModuleByRoleID返回的结果
        /// </summary>
        /// <param name="currentspGetModuleByRoleID_Result"></param>
        public void UpdatespGetModuleByRoleID_Result(spGetModuleByRoleID_Result currentspGetModuleByRoleID_Result)
        {
            this.ObjectContext.spSaveRoleModel(currentspGetModuleByRoleID_Result.RoleID,
                currentspGetModuleByRoleID_Result.ModuleID,
                currentspGetModuleByRoleID_Result.CanLook,
                currentspGetModuleByRoleID_Result.CanCreate,
                currentspGetModuleByRoleID_Result.CanModify,
                currentspGetModuleByRoleID_Result.CanDelete,
                currentspGetModuleByRoleID_Result.CanManage);
        }

        #region 地域信息
        public IQueryable<Sys_ReferenceNumber> GetSys_ReferenceNumber()
        {
            return this.ObjectContext.Sys_ReferenceNumber;
        }

        public void InsertSys_ReferenceNumber(Sys_ReferenceNumber sys_ReferenceNumber)
        {
            if ((sys_ReferenceNumber.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_ReferenceNumber, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_ReferenceNumber.AddObject(sys_ReferenceNumber);
            }
        }

        public void UpdateSys_ReferenceNumber(Sys_ReferenceNumber currentSys_ReferenceNumber)
        {
            this.ObjectContext.Sys_ReferenceNumber.AttachAsModified(currentSys_ReferenceNumber, this.ChangeSet.GetOriginal(currentSys_ReferenceNumber));
        }

        public void DeleteSys_ReferenceNumber(Sys_ReferenceNumber sys_ReferenceNumber)
        {
            if ((sys_ReferenceNumber.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_ReferenceNumber, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_ReferenceNumber.Attach(sys_ReferenceNumber);
                this.ObjectContext.Sys_ReferenceNumber.DeleteObject(sys_ReferenceNumber);
            }
        }
        #endregion

        #region 职位

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Sys_Position”查询添加顺序。
        [Query(IsDefault = true)]
        public IQueryable<Sys_Position> GetSys_Position()
        {
            return this.ObjectContext.Sys_Position;
        }

        public void InsertSys_Position(Sys_Position sys_Position)
        {
            if ((sys_Position.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Position, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_Position.AddObject(sys_Position);
            }
        }

        public void UpdateSys_Position(Sys_Position currentSys_Position)
        {
            this.ObjectContext.Sys_Position.AttachAsModified(currentSys_Position, this.ChangeSet.GetOriginal(currentSys_Position));
        }

        public void DeleteSys_Position(Sys_Position sys_Position)
        {
            if ((sys_Position.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Position, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_Position.Attach(sys_Position);
                this.ObjectContext.Sys_Position.DeleteObject(sys_Position);
            }
        }
        #endregion

        public void RecordOperationLog(string logMessage, int operationType, int? userID)
        {
            LogSystem.LogSystem.WriteOperationLog(logMessage, (Constants.OperationType)operationType, userID);
        }

        #region 银行账户信息
        public IQueryable<BankAccount> GetBankAccounts()
        {
            return this.ObjectContext.BankAccounts;
        }
        [Invoke]
        public List<BankAccount> GetBankAccountsByOrgID(int OrgID)
        {
            return this.ObjectContext.BankAccounts.Where(it => it.InstitutionID == OrgID).ToList();
        }
        public void InsertBankAccount(BankAccount bankAccount)
        {
            if ((bankAccount.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(bankAccount, EntityState.Added);
            }
            else
            {
                this.ObjectContext.BankAccounts.AddObject(bankAccount);
            }
        }
        [Invoke]
        public void UpdateBankAccount(BankAccount currentBankAccount)
        {
            this.ObjectContext.BankAccounts.AttachAsModified(currentBankAccount, this.ChangeSet.GetOriginal(currentBankAccount));
        }
        [Invoke]
        public int CustomerUpdateBankAccount(BankAccount currentBankAccount)
        {
            this.ObjectContext.BankAccounts.AttachAsModified(currentBankAccount);
            int result = this.ObjectContext.SaveChanges();
            return result;
        }
        public void DeleteBankAccount(BankAccount bankAccount)
        {
            if ((bankAccount.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(bankAccount, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.BankAccounts.Attach(bankAccount);
                this.ObjectContext.BankAccounts.DeleteObject(bankAccount);
            }
        }
        [Invoke]
        public List<spGetAccountByOrgID_Result> GetAccountByOrgID(int orgID)
        {
            return ObjectContext.spGetAccountByOrgID(orgID).ToList();
        }
        #endregion
    }
}