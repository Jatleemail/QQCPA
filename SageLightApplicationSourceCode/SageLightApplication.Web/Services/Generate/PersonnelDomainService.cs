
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


    // 使用 SageLightDBEntities 上下文实现应用程序逻辑。
    // TODO: 将应用程序逻辑添加到这些方法中或其他方法中。
    // TODO: 连接身份验证(Windows/ASP.NET Forms)并取消注释以下内容，以禁用匿名访问
    //还可考虑添加角色，以根据需要限制访问。
    // [RequiresAuthentication]
    [EnableClientAccess()]
    public partial class PersonnelDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Pers_DailyReport”查询添加顺序。
        [Query(IsDefault = true)]
        public IQueryable<Pers_DailyReport> GetPers_DailyReport()
        {
            return this.ObjectContext.Pers_DailyReport;
        }

        public void InsertPers_DailyReport(Pers_DailyReport pers_DailyReport)
        {
            if ((pers_DailyReport.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(pers_DailyReport, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Pers_DailyReport.AddObject(pers_DailyReport);
            }
        }

        public void UpdatePers_DailyReport(Pers_DailyReport currentPers_DailyReport)
        {
            this.ObjectContext.Pers_DailyReport.AttachAsModified(currentPers_DailyReport, this.ChangeSet.GetOriginal(currentPers_DailyReport));
        }

        public void DeletePers_DailyReport(Pers_DailyReport pers_DailyReport)
        {
            if ((pers_DailyReport.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(pers_DailyReport, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Pers_DailyReport.Attach(pers_DailyReport);
                this.ObjectContext.Pers_DailyReport.DeleteObject(pers_DailyReport);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Pers_FileDictionary”查询添加顺序。
        public IQueryable<Pers_FileDictionary> GetPers_FileDictionary()
        {
            return this.ObjectContext.Pers_FileDictionary;
        }

        public void InsertPers_FileDictionary(Pers_FileDictionary pers_FileDictionary)
        {
            if ((pers_FileDictionary.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(pers_FileDictionary, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Pers_FileDictionary.AddObject(pers_FileDictionary);
            }
        }

        public void UpdatePers_FileDictionary(Pers_FileDictionary currentPers_FileDictionary)
        {
            this.ObjectContext.Pers_FileDictionary.AttachAsModified(currentPers_FileDictionary, this.ChangeSet.GetOriginal(currentPers_FileDictionary));
        }

        public void DeletePers_FileDictionary(Pers_FileDictionary pers_FileDictionary)
        {
            if ((pers_FileDictionary.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(pers_FileDictionary, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Pers_FileDictionary.Attach(pers_FileDictionary);
                this.ObjectContext.Pers_FileDictionary.DeleteObject(pers_FileDictionary);
            }
        }


        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Pers_EmployInfo”查询添加顺序。
        [Query(IsDefault = true)]
        public IQueryable<Pers_EmployInfo> GetPers_EmployInfo()
        {
            return this.ObjectContext.Pers_EmployInfo;
        }

        public void InsertPers_EmployInfo(Pers_EmployInfo pers_EmployInfo)
        {
            if ((pers_EmployInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(pers_EmployInfo, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Pers_EmployInfo.AddObject(pers_EmployInfo);
            }
        }

        public void UpdatePers_EmployInfo(Pers_EmployInfo currentPers_EmployInfo)
        {
            this.ObjectContext.Pers_EmployInfo.AttachAsModified(currentPers_EmployInfo, this.ChangeSet.GetOriginal(currentPers_EmployInfo));
        }

        public void DeletePers_EmployInfo(Pers_EmployInfo pers_EmployInfo)
        {
            if ((pers_EmployInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(pers_EmployInfo, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Pers_EmployInfo.Attach(pers_EmployInfo);
                this.ObjectContext.Pers_EmployInfo.DeleteObject(pers_EmployInfo);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Pers_PositionChange”查询添加顺序。
        [Query(IsDefault = true)]
        public IQueryable<Pers_PositionChange> GetPers_PositionChange()
        {
            return this.ObjectContext.Pers_PositionChange;
        }

        public void InsertPers_PositionChange(Pers_PositionChange pers_PositionChange)
        {
            if ((pers_PositionChange.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(pers_PositionChange, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Pers_PositionChange.AddObject(pers_PositionChange);
            }
        }

        public void UpdatePers_PositionChange(Pers_PositionChange currentPers_PositionChange)
        {
            this.ObjectContext.Pers_PositionChange.AttachAsModified(currentPers_PositionChange, this.ChangeSet.GetOriginal(currentPers_PositionChange));
        }

        public void DeletePers_PositionChange(Pers_PositionChange pers_PositionChange)
        {
            if ((pers_PositionChange.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(pers_PositionChange, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Pers_PositionChange.Attach(pers_PositionChange);
                this.ObjectContext.Pers_PositionChange.DeleteObject(pers_PositionChange);
            }
        }
    }
}


