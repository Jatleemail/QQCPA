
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
    using System.Data.Objects;


    // Implements application logic using the SageLightDBEntities context.
    // TODO: Add your application logic to these methods or in additional methods.
    // TODO: Wire up authentication (Windows/ASP.NET Forms) and uncomment the following to disable anonymous access
    // Also consider adding roles to restrict access as appropriate.
    // [RequiresAuthentication]
    [EnableClientAccess()]
    public partial class ProjectDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Proj_BaseInfo' query.
        public IQueryable<Proj_BaseInfo> GetProj_BaseInfo()
        {
            return this.ObjectContext.Proj_BaseInfo.OrderByDescending(c=>c.ProjectID);
        }

        public void InsertProj_BaseInfo(Proj_BaseInfo proj_BaseInfo)
        {
            if ((proj_BaseInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_BaseInfo, EntityState.Added);
            }
            else
            {
                try
                {
                    //BBS还不完善，暂停使用
                    proj_BaseInfo.BBSFormID = 0;
                    //proj_BaseInfo.BBSFormID = 
                    //    (int)ForumsService.Instance.CreateNewForum(proj_BaseInfo.Name, proj_BaseInfo.Name);
                    string usrStr = string.Empty;
                    Contract_BaseInfo CB =  this.ObjectContext.Contract_BaseInfo.Where(c => c.ContractID == proj_BaseInfo.ContractID).FirstOrDefault();
                    List<string> readers = new List<string>();
                    if (CB.ReaderID != null)
                    {
                        readers = CB.ReaderID.Split(',').ToList();
                    }
                    List<string> joiner = new List<string>();
                    //项目参与者
                    if (proj_BaseInfo.PMUserID != null)
                    {
                        joiner.Add(proj_BaseInfo.PMUserID.ToString());
                        if (!readers.Contains(proj_BaseInfo.PMUserID.GetValueOrDefault().ToString()))
                        {
                            readers.Add(proj_BaseInfo.PMUserID.ToString());
                        }
                    }
                    if (proj_BaseInfo.AssistantUserIDs != null)
                    {
                        foreach(string str in proj_BaseInfo.AssistantUserIDs.Split(','))
                        {
                            if (!readers.Contains(str))
                            {
                                readers.Add(str);
                            }
                        }
                    }
                    int index = 0;
                    foreach (string str in readers)
                    {
                        if (index == 0)
                            usrStr = str + ",";
                        else if (index == readers.Count - 1)
                            usrStr = usrStr + str;
                        else
                            usrStr = usrStr + str + ",";
                        index++;
                    }
                    CB.ReaderID = usrStr;
                    this.ObjectContext.SaveChanges();

                }
                catch (Exception e)
                {
                    //todo:需要添加异常处理 
                    //throw;
                }
                this.ObjectContext.Proj_BaseInfo.AddObject(proj_BaseInfo);
            }
        }

        public void UpdateProj_BaseInfo(Proj_BaseInfo currentProj_BaseInfo)
        {
            this.ObjectContext.Proj_BaseInfo.AttachAsModified(currentProj_BaseInfo, this.ChangeSet.GetOriginal(currentProj_BaseInfo));
            try
            {
                string usrStr = string.Empty;
                Contract_BaseInfo CB = this.ObjectContext.Contract_BaseInfo.Where(c => c.ContractID == currentProj_BaseInfo.ContractID).FirstOrDefault();
                List<string> readers = new List<string>();
                if (CB.ReaderID != null)
                {
                    readers = CB.ReaderID.Split(',').ToList();
                }
                List<string> joiner = new List<string>();
                //项目参与者
                if (currentProj_BaseInfo.PMUserID != null)
                {
                    joiner.Add(currentProj_BaseInfo.PMUserID.ToString());
                    if (!readers.Contains(currentProj_BaseInfo.PMUserID.GetValueOrDefault().ToString()))
                    {
                        readers.Add(currentProj_BaseInfo.PMUserID.ToString());
                    }
                }
                if (currentProj_BaseInfo.AssistantUserIDs != null)
                {
                    foreach (string str in currentProj_BaseInfo.AssistantUserIDs.Split(','))
                    {
                        if (!readers.Contains(str))
                        {
                            readers.Add(str);
                        }
                    }
                }
                //项目流程参与者
                var dealuser = (from a in ObjectContext.Flow_DealTransation
                                where a.TransationGUID == currentProj_BaseInfo.TransationGUID
                                select
                                new
                                {
                                    a.DealUser,
                                    a.ToDoUser,
                                    a.isCurrentDeal
                                });
                foreach (var v in dealuser)
                {
                    if (v.isCurrentDeal && v.ToDoUser != null)
                    {
                        foreach (string str in v.ToDoUser.Split(','))
                        {
                            if (!readers.Contains(str))
                            {
                                readers.Add(str);
                            }
                        }
                    }
                    else if (v.DealUser != null)
                    {
                        foreach (string str in v.DealUser.Split(','))
                        {
                            if (!readers.Contains(str))
                            {
                                readers.Add(str);
                            }
                        }
                    }
                }
                int index = 0;
                foreach (string str in readers)
                {
                    if (index == 0)
                        usrStr = str + ",";
                    else if (index == readers.Count - 1)
                        usrStr = usrStr + str;
                    else
                        usrStr = usrStr + str + ",";
                    index++;
                }
                CB.ReaderID = usrStr;
                this.ObjectContext.SaveChanges();

            }
            catch (Exception e)
            {
                //todo:需要添加异常处理 
                //throw;
            }
        }

        public void DeleteProj_BaseInfo(Proj_BaseInfo proj_BaseInfo)
        {
            if ((proj_BaseInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_BaseInfo, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Proj_BaseInfo.Attach(proj_BaseInfo);
                this.ObjectContext.Proj_BaseInfo.DeleteObject(proj_BaseInfo);
            }
        }

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Proj_ModifyReportLog' query.
        public IQueryable<Proj_ModifyReportLog> GetProj_ModifyReportLog()
        {
            return this.ObjectContext.Proj_ModifyReportLog;
        }

        public void InsertProj_ModifyReportLog(Proj_ModifyReportLog proj_ModifyReportLog)
        {
            if ((proj_ModifyReportLog.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_ModifyReportLog, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Proj_ModifyReportLog.AddObject(proj_ModifyReportLog);
            }
        }

        public void UpdateProj_ModifyReportLog(Proj_ModifyReportLog currentProj_ModifyReportLog)
        {
            this.ObjectContext.Proj_ModifyReportLog.AttachAsModified(currentProj_ModifyReportLog, this.ChangeSet.GetOriginal(currentProj_ModifyReportLog));
        }

        public void DeleteProj_ModifyReportLog(Proj_ModifyReportLog proj_ModifyReportLog)
        {
            if ((proj_ModifyReportLog.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_ModifyReportLog, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Proj_ModifyReportLog.Attach(proj_ModifyReportLog);
                this.ObjectContext.Proj_ModifyReportLog.DeleteObject(proj_ModifyReportLog);
            }
        }

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Proj_NumberRole' query.
        public IQueryable<Proj_NumberRule> GetProj_NumberRule()
        {
            return this.ObjectContext.Proj_NumberRule;
        }

        public void InsertProj_NumberRule(Proj_NumberRule proj_NumberRule)
        {
            if ((proj_NumberRule.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_NumberRule, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Proj_NumberRule.AddObject(proj_NumberRule);
            }
        }

        public void UpdateProj_NumberRule(Proj_NumberRule currentProj_NumberRule)
        {
            this.ObjectContext.Proj_NumberRule.AttachAsModified(currentProj_NumberRule, this.ChangeSet.GetOriginal(currentProj_NumberRule));
        }

        public void DeleteProj_NumberRule(Proj_NumberRule proj_NumberRule)
        {
            if ((proj_NumberRule.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_NumberRule, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Proj_NumberRule.Attach(proj_NumberRule);
                this.ObjectContext.Proj_NumberRule.DeleteObject(proj_NumberRule);
            }
        }

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Proj_ReportInfo' query.
        public IQueryable<Proj_ReportInfo> GetProj_ReportInfo()
        {
            return this.ObjectContext.Proj_ReportInfo;
        }

        /// <summary>
        /// 根据项目ID查找相关的报告信息
        /// </summary>
        /// <param name="projectID">项目ID</param>
        /// <returns></returns>
        public IQueryable<Proj_ReportInfo> GetProj_ReportInfoByProjectID(int projectID)
        {
            return this.ObjectContext.Proj_ReportInfo.Where(c=> c.ProjectID == projectID);
        }

        public void InsertProj_ReportInfo(Proj_ReportInfo proj_ReportInfo)
        {
            if ((proj_ReportInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_ReportInfo, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Proj_ReportInfo.AddObject(proj_ReportInfo);
            }
        }

        public void UpdateProj_ReportInfo(Proj_ReportInfo currentProj_ReportInfo)
        {
            this.ObjectContext.Proj_ReportInfo.AttachAsModified(currentProj_ReportInfo, this.ChangeSet.GetOriginal(currentProj_ReportInfo));
        }

        public void DeleteProj_ReportInfo(Proj_ReportInfo proj_ReportInfo)
        {
            if ((proj_ReportInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_ReportInfo, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Proj_ReportInfo.Attach(proj_ReportInfo);
                this.ObjectContext.Proj_ReportInfo.DeleteObject(proj_ReportInfo);
            }
        }

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Proj_SignReport' query.
        public IQueryable<Proj_SignReport> GetProj_SignReport()
        {
            return this.ObjectContext.Proj_SignReport;
        }

        public void InsertProj_SignReport(Proj_SignReport proj_SignReport)
        {
            if ((proj_SignReport.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_SignReport, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Proj_SignReport.AddObject(proj_SignReport);
            }
        }

        public void UpdateProj_SignReport(Proj_SignReport currentProj_SignReport)
        {
            this.ObjectContext.Proj_SignReport.AttachAsModified(currentProj_SignReport, this.ChangeSet.GetOriginal(currentProj_SignReport));
        }

        public void DeleteProj_SignReport(Proj_SignReport proj_SignReport)
        {
            if ((proj_SignReport.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_SignReport, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Proj_SignReport.Attach(proj_SignReport);
                this.ObjectContext.Proj_SignReport.DeleteObject(proj_SignReport);
            }
        }

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Proj_WorkPlan' query.
        public IQueryable<Proj_WorkPlan> GetProj_WorkPlan()
        {
            return this.ObjectContext.Proj_WorkPlan;
        }

        public void InsertProj_WorkPlan(Proj_WorkPlan proj_WorkPlan)
        {
            if ((proj_WorkPlan.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_WorkPlan, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Proj_WorkPlan.AddObject(proj_WorkPlan);
            }
        }

        public void UpdateProj_WorkPlan(Proj_WorkPlan currentProj_WorkPlan)
        {
            this.ObjectContext.Proj_WorkPlan.AttachAsModified(currentProj_WorkPlan, this.ChangeSet.GetOriginal(currentProj_WorkPlan));
        }

        public void DeleteProj_WorkPlan(Proj_WorkPlan proj_WorkPlan)
        {
            if ((proj_WorkPlan.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(proj_WorkPlan, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Proj_WorkPlan.Attach(proj_WorkPlan);
                this.ObjectContext.Proj_WorkPlan.DeleteObject(proj_WorkPlan);
            }
        }

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Sys_ProjectDictionary' query.
        public IQueryable<Sys_ProjectDictionary> GetSys_ProjectDictionary()
        {
            return this.ObjectContext.Sys_ProjectDictionary;
        }

        public void spUpdateProj_BaseInfoRoleUser(int projectID, string readerID, string editorID)
        {
            this.ObjectContext.spMenuSaveRoleUser(projectID, readerID, editorID, "Proj_BaseInfo", "ProjectID");
        }

        #region 项目相关视图
        public IQueryable<viewProjectInfo> GetViewProjectInfoes()
        {
            return this.ObjectContext.viewProjectInfoes;
        }
        #endregion
    }
}


