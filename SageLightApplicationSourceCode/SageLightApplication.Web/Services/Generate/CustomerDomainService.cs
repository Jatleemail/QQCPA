
namespace SageLightApplication.Web.Services
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.ComponentModel.DataAnnotations;
    using System.Data;
    using System.Linq;
    using System.ServiceModel.DomainServices.EntityFramework;
    using System.ServiceModel.DomainServices.Hosting;
    using System.ServiceModel.DomainServices.Server;
    using SageLightApplication.Web.Models;
    using SageLightApplication.Web.Resources;
    using SageLightApplication.Lib.Definitions;
    using System.Configuration;
    using SageLightApplication.Web.MessageSystem;


    // Implements application logic using the SageLightDBEntities context.
    // TODO: Add your application logic to these methods or in additional methods.
    // TODO: Wire up authentication (Windows/ASP.NET Forms) and uncomment the following to disable anonymous access
    // Also consider adding roles to restrict access as appropriate.
    // [RequiresAuthentication]
    [EnableClientAccess()]
    public partial class CustomerDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {
        private Lib.DataHelpers.CombinationFilterStr c_Filter = new Lib.DataHelpers.CombinationFilterStr();

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Cust_Channel' query.
        public IQueryable<Cust_Channel> GetCust_Channel()
        {
            return this.ObjectContext.Cust_Channel;
        }
        public IQueryable<Cust_Channel> GetCust_ChannelByChannelID(int channelID)
        {
            return this.ObjectContext.Cust_Channel.Where(it => it.ChannelID == channelID).AsQueryable();
        }
        public IQueryable<Cust_Organization> GetCust_OrganizationByCustID(int cusTID)
        {
            return this.ObjectContext.Cust_Organization.Where(it => it.CustID == cusTID).AsQueryable();
        }
        public void InsertCust_Channel(Cust_Channel cust_Channel)
        {
            if ((cust_Channel.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(cust_Channel, EntityState.Added);
                
            }
            else
            {
                this.ObjectContext.Cust_Channel.AddObject(cust_Channel);
            }
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_AddChannel, cust_Channel.CreateUserID), Constants.OperationType.Create, cust_Channel.CreateUserID);
        }

        public void UpdateCust_Channel(Cust_Channel currentCust_Channel)
        {
            this.ObjectContext.Cust_Channel.AttachAsModified(currentCust_Channel, this.ChangeSet.GetOriginal(currentCust_Channel));
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_ModifyChannel, currentCust_Channel.CreateUserID), Constants.OperationType.Modify, currentCust_Channel.CreateUserID);
        }

        public void DeleteCust_Channel(Cust_Channel cust_Channel)
        {
            if ((cust_Channel.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(cust_Channel, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Cust_Channel.Attach(cust_Channel);
                this.ObjectContext.Cust_Channel.DeleteObject(cust_Channel);
            }
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_ModifyChannel, cust_Channel.CreateUserID), Constants.OperationType.Delete, cust_Channel.CreateUserID);
        }

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Cust_ConnectionPerson' query.
        public IQueryable<Cust_ConnectionPerson> GetCust_ConnectionPerson()
        {
            return this.ObjectContext.Cust_ConnectionPerson;
        }

        public void InsertCust_ConnectionPerson(Cust_ConnectionPerson cust_ConnectionPerson)
        {
            if ((cust_ConnectionPerson.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(cust_ConnectionPerson, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Cust_ConnectionPerson.AddObject(cust_ConnectionPerson);
            }
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_CreateCust_ConnectionPerson, cust_ConnectionPerson.CreateUserID), Constants.OperationType.Create, cust_ConnectionPerson.CreateUserID);
        }

        public void UpdateCust_ConnectionPerson(Cust_ConnectionPerson currentCust_ConnectionPerson)
        {
            this.ObjectContext.Cust_ConnectionPerson.AttachAsModified(currentCust_ConnectionPerson, this.ChangeSet.GetOriginal(currentCust_ConnectionPerson));
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_ModifyCust_ConnectionPerson, currentCust_ConnectionPerson.CreateUserID), Constants.OperationType.Modify, currentCust_ConnectionPerson.CreateUserID);
        }

        public void DeleteCust_ConnectionPerson(Cust_ConnectionPerson cust_ConnectionPerson)
        {
            if ((cust_ConnectionPerson.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(cust_ConnectionPerson, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Cust_ConnectionPerson.Attach(cust_ConnectionPerson);
                this.ObjectContext.Cust_ConnectionPerson.DeleteObject(cust_ConnectionPerson);
            }
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_DeleteCust_ConnectionPerson, cust_ConnectionPerson.CreateUserID), Constants.OperationType.Modify, cust_ConnectionPerson.CreateUserID);
        }

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Cust_ContractBaseInfo' query.
        public IQueryable<Contract_BaseInfo> GetContract_BaseInfo()
        {
            return this.ObjectContext.Contract_BaseInfo;
        }

        public void InsertContract_BaseInfo(Contract_BaseInfo contract_BaseInfo)
        {
            if ((contract_BaseInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(contract_BaseInfo, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Contract_BaseInfo.AddObject(contract_BaseInfo);
            }
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_CreateCust_ContractBaseInfo, contract_BaseInfo.CreateUserID), Constants.OperationType.Modify, contract_BaseInfo.CreateUserID);
        }

        public void UpdateContract_BaseInfo(Contract_BaseInfo currentCust_ContractBaseInfo)
        {
            this.ObjectContext.Contract_BaseInfo.AttachAsModified(currentCust_ContractBaseInfo, this.ChangeSet.GetOriginal(currentCust_ContractBaseInfo));
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_UpdateCust_ContractBaseInfo, currentCust_ContractBaseInfo.CreateUserID), Constants.OperationType.Modify, currentCust_ContractBaseInfo.CreateUserID);
        }

        public void DeleteContract_BaseInfo(Contract_BaseInfo cust_ContractBaseInfo)
        {
            if ((cust_ContractBaseInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(cust_ContractBaseInfo, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Contract_BaseInfo.Attach(cust_ContractBaseInfo);
                this.ObjectContext.Contract_BaseInfo.DeleteObject(cust_ContractBaseInfo);
            }
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_DeleteCust_ContractBaseInfo, cust_ContractBaseInfo.CreateUserID), Constants.OperationType.Modify, cust_ContractBaseInfo.CreateUserID);
        }
        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Fina_Payable”查询添加顺序。
        public IQueryable<Contract_Payable> GetContract_Payable()
        {
            return this.ObjectContext.Contract_Payable;
        }

        public void InsertContract_Payable(Contract_Payable fina_Payable)
        {
            if ((fina_Payable.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_Payable, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Contract_Payable.AddObject(fina_Payable);
            }
        }

        public void UpdateContract_Payable(Contract_Payable currentFina_Payable)
        {
            this.ObjectContext.Contract_Payable.AttachAsModified(currentFina_Payable, this.ChangeSet.GetOriginal(currentFina_Payable));
        }

        public void DeleteContract_Payable(Contract_Payable fina_Payable)
        {
            if ((fina_Payable.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_Payable, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Contract_Payable.Attach(fina_Payable);
                this.ObjectContext.Contract_Payable.DeleteObject(fina_Payable);
            }
        }
        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Cust_ContractDetailInfo' query.
        public IQueryable<Contract_Receiveable> GetContract_Receiveable()
        {
            return this.ObjectContext.Contract_Receiveable;
        }
        public void InsertContract_Receiveable(Contract_Receiveable cust_ContractDetailInfo)
        {
            if ((cust_ContractDetailInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(cust_ContractDetailInfo, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Contract_Receiveable.AddObject(cust_ContractDetailInfo);
            }
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_CreateCust_ContractDetailInfo, cust_ContractDetailInfo.CreateUserID), Constants.OperationType.Create, cust_ContractDetailInfo.CreateUserID);
        }

        public void UpdateContract_Receiveable(Contract_Receiveable currentCust_ContractDetailInfo)
        {
            this.ObjectContext.Contract_Receiveable.AttachAsModified(currentCust_ContractDetailInfo, this.ChangeSet.GetOriginal(currentCust_ContractDetailInfo));
            try
            {
                Contract_Receiveable cr = this.ObjectContext.Contract_Receiveable.Where(c => c.ContractID == currentCust_ContractDetailInfo.ContractID).FirstOrDefault();
                if (cr != null && cr.Amount != currentCust_ContractDetailInfo.Amount)
                {
                    var tempUser = from a in ObjectContext.Sys_UserRole
                                   join b in ObjectContext.Sys_User
                                   on a.UserID equals b.UserID
                                   where a.RoleID == 34 || a.RoleID == 35
                                   select new
                                   {
                                       b.UserID,
                                       b.Name,
                                       b.CellPhone,
                                   };
                    if (tempUser.Count() > 0)
                    {
                        string changeName = ObjectContext.Sys_User.Where(c => c.UserID == currentCust_ContractDetailInfo.ChangeUserID).FirstOrDefault().Name;
                        string[] mobiles = new string[tempUser.Count()];
                        int index = 0;
                        foreach (var user in tempUser)
                        {
                            mobiles[index] = user.CellPhone;
                            index++;
                        }
                        Sys_SendRecieveSMS(changeName, currentCust_ContractDetailInfo.Title, mobiles);
                    }
                }
            }
            catch
            {
            }
            
            //this.ObjectContext.Contract_Receiveable.AttachAsModified(currentCust_ContractDetailInfo, this.ChangeSet.GetOriginal(currentCust_ContractDetailInfo));
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_UpdateCust_ContractDetailInfo, currentCust_ContractDetailInfo.CreateUserID), Constants.OperationType.Create, currentCust_ContractDetailInfo.CreateUserID);
        }

        //给财务人员发送消息
        [Invoke]
        public void Sys_SendRecieveSMS(string userName, string title, string[] mobiles)
        {
            string strFormat = ConfigurationManager.AppSettings["ChangeRecieveMessage"].ToString();
            title = string.Format(strFormat, userName, title);
            SMSSystem.Instance.SMSSendMessage(title, mobiles);
        }

        public void DeleteContract_Receiveable(Contract_Receiveable cust_ContractDetailInfo)
        {
            if ((cust_ContractDetailInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(cust_ContractDetailInfo, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Contract_Receiveable.Attach(cust_ContractDetailInfo);
                this.ObjectContext.Contract_Receiveable.DeleteObject(cust_ContractDetailInfo);
            }
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_DeleteCust_ContractDetailInfo, cust_ContractDetailInfo.CreateUserID), Constants.OperationType.Create, cust_ContractDetailInfo.CreateUserID);
        }

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Cust_Organization' query.
        public IQueryable<Cust_Organization> GetCust_Organization()
        {
            return this.ObjectContext.Cust_Organization;
        }

        public void InsertCust_Organization(Cust_Organization cust_Organization)
        {
            if ((cust_Organization.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(cust_Organization, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Cust_Organization.AddObject(cust_Organization);
            }
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_DeleteCust_ContractDetailInfo, cust_Organization.CreateUserID), Constants.OperationType.Create, cust_Organization.CreateUserID);
        }

        public void UpdateCust_Organization(Cust_Organization currentCust_Organization)
        {
            this.ObjectContext.Cust_Organization.AttachAsModified(currentCust_Organization, this.ChangeSet.GetOriginal(currentCust_Organization));
            LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_DeleteCust_ContractDetailInfo, currentCust_Organization.CreateUserID), Constants.OperationType.Create, currentCust_Organization.CreateUserID);
        }

        public void DeleteCust_Organization(Cust_Organization cust_Organization)
        {
            if ((cust_Organization.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(cust_Organization, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Cust_Organization.Attach(cust_Organization);
                this.ObjectContext.Cust_Organization.DeleteObject(cust_Organization);
            }
        }
        /// <summary>
        /// 共享管理执行方法
        /// </summary>
        /// <param name="key">主键-值</param>
        /// <param name="readerID">阅读者</param>
        /// <param name="editorID">编辑者</param>
        /// <param name="tableName">表名</param>
        /// <param name="keyName">主键-键</param>
        public void spMenuSaveRoleUser(int key, string readerID, string editorID, string tableName, string keyName)
        {
            this.ObjectContext.spMenuSaveRoleUser(key, readerID, editorID,tableName,keyName);
        }
        [Invoke]
        public int GetPagerItemsCountByFilter(bool isSupperUser, int userID, List<string> filter,string TableName,string keyName)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            return this.ObjectContext.spGetSearchResultItemsCount(TableName, keyName, filterStr, userID, isSupperUser).SingleOrDefault().Total ?? 0;
        }
        [Invoke]
        public List<spGetCust_OrganizationByCondition_Result> spGetCust_OrganizationByCondition(int userID, bool isSupperUser, int PageSize, int PageCurrent, bool isPager, List<string> filter)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            var result = this.ObjectContext.spGetCust_OrganizationByCondition(PageSize, PageCurrent, isPager, userID, isSupperUser, filterStr).ToList();
            return result;
        }

        [Invoke]
        public List<spGetContract_BaseInfoByCondition_Result> GetContract_BaseInfoByCondition(int userID, bool isSupperUser, int PageSize, int PageCurrent, bool isPager, List<string> filter)
        {
            string filterStr = GetFilterStr(filter);
            var result = this.ObjectContext.spGetContract_BaseInfoByCondition(PageSize, PageCurrent, isPager, userID, isSupperUser, filterStr).ToList();
            return result;
        }

        /// <summary>
        /// 条件拼接
        /// </summary>
        /// <param name="filter"></param>
        /// <returns></returns>
        private string GetFilterStr(List<string> filter)
        {
            string filterStr = string.Empty;
            if (filter != null)
            {
                for (int i = 0; i < filter.Count; i++)
                {
                    if (!string.IsNullOrWhiteSpace(filter[i]))
                    {
                        string[] colfilter = filter[i].Split(':');
                        string[] valueArray = colfilter[1].Split(',');
                        if (colfilter[0].Equals("Name"))
                        {
                            filterStr = filterStr + " AND " + colfilter[0] + " like '%" + colfilter[1] + "%'";
                        }
                        else if (colfilter[0].IndexOf("|or") > 0)
                        {
                            string orfilter = colfilter[0].Substring(0, colfilter[0].IndexOf("|or"));
                            string[] farray = orfilter.Split('|');

                            if (valueArray.Length > 1)
                            {
                                for (int l = 0; l < valueArray.Length; l++)
                                {
                                    for (int j = 0; j < farray.Length; j++)
                                    {
                                        if (j < farray.Length - 1)
                                        {
                                            if (j == 0)
                                            {
                                                filterStr = filterStr + " AND ";
                                            }
                                            filterStr = filterStr + " (charindex('," + valueArray[l] + ",',','+cast(" + farray[j] + " as nvarchar)+',')>0 or";
                                        }
                                        else
                                        {
                                            filterStr = filterStr + " charindex('," + valueArray[l] + ",',','+cast(" + farray[j] + " as nvarchar)+',')>0)";
                                        }
                                    }
                                }
                            }
                            else
                            {
                                for (int j = 0; j < farray.Length; j++)
                                {
                                    if (j < farray.Length - 1)
                                    {
                                        if (j == 0)
                                        {
                                            filterStr = filterStr + " AND ";
                                        }
                                        filterStr = filterStr + " (charindex('," + valueArray[0] + ",',','+cast(" + farray[j] + " as nvarchar)+',')>0 or";
                                    }
                                    else
                                    {
                                        filterStr = filterStr + " charindex('," +  valueArray[0] + ",',','+cast(" + farray[j] + " as nvarchar)+',')>0)";
                                    }
                                }
                            }
                        }
                        else
                        {
                            if (valueArray.Length > 1)
                            {
                                for (int k = 0; k < valueArray.Length; k++)
                                {
                                    string stri = colfilter[1];
                                    if (k < valueArray.Length - 1)
                                    {
                                        if (k == 0)
                                        {
                                            filterStr = filterStr + " AND ";
                                        }
                                        filterStr = filterStr + "(charindex('," + valueArray[k] + ",',','+cast(" + colfilter[0] + " as nvarchar)+',')>0 or";
                                    }
                                    else
                                    {
                                        filterStr = filterStr + " charindex('," + valueArray[k] + ",',','+cast(" + colfilter[0] + " as nvarchar)+',')>0)";
                                    }
                                }
                            }
                            else
                            {
                                filterStr = filterStr + " AND charindex('," + valueArray[0] + ",',','+cast(" + colfilter[0] + " as nvarchar)+',')>0";
                            }
                        }
                    }
                }
            }
            return filterStr;
        }
    }
}


