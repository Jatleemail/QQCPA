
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
    public partial class FlowDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Flow_BaseInfo”查询添加顺序。
        public IQueryable<Flow_BaseInfo> GetFlow_BaseInfo()
        {
            return this.ObjectContext.Flow_BaseInfo;
        }

        public void InsertFlow_BaseInfo(Flow_BaseInfo flow_BaseInfo)
        {
            if ((flow_BaseInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_BaseInfo, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Flow_BaseInfo.AddObject(flow_BaseInfo);
            }
        }

        public void UpdateFlow_BaseInfo(Flow_BaseInfo currentFlow_BaseInfo)
        {
            this.ObjectContext.Flow_BaseInfo.AttachAsModified(currentFlow_BaseInfo, this.ChangeSet.GetOriginal(currentFlow_BaseInfo));
        }

        public void DeleteFlow_BaseInfo(Flow_BaseInfo flow_BaseInfo)
        {
            if ((flow_BaseInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_BaseInfo, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Flow_BaseInfo.Attach(flow_BaseInfo);
                this.ObjectContext.Flow_BaseInfo.DeleteObject(flow_BaseInfo);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Flow_DealTransation”查询添加顺序。
        public IQueryable<Flow_DealTransation> GetFlow_DealTransation()
        {
            return this.ObjectContext.Flow_DealTransation;
        }

        public void InsertFlow_DealTransation(Flow_DealTransation flow_DealTransation)
        {
            if ((flow_DealTransation.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_DealTransation, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Flow_DealTransation.AddObject(flow_DealTransation);
            }
        }

        public void UpdateFlow_DealTransation(Flow_DealTransation currentFlow_DealTransation)
        {
            this.ObjectContext.Flow_DealTransation.AttachAsModified(currentFlow_DealTransation, this.ChangeSet.GetOriginal(currentFlow_DealTransation));
        }

        public void DeleteFlow_DealTransation(Flow_DealTransation flow_DealTransation)
        {
            if ((flow_DealTransation.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_DealTransation, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Flow_DealTransation.Attach(flow_DealTransation);
                this.ObjectContext.Flow_DealTransation.DeleteObject(flow_DealTransation);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Flow_FormType”查询添加顺序。
        public IQueryable<Flow_FormType> GetFlow_FormType()
        {
            return this.ObjectContext.Flow_FormType;
        }

        public void InsertFlow_FormType(Flow_FormType flow_FormType)
        {
            if ((flow_FormType.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_FormType, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Flow_FormType.AddObject(flow_FormType);
            }
        }

        public void UpdateFlow_FormType(Flow_FormType currentFlow_FormType)
        {
            this.ObjectContext.Flow_FormType.AttachAsModified(currentFlow_FormType, this.ChangeSet.GetOriginal(currentFlow_FormType));
        }

        public void DeleteFlow_FormType(Flow_FormType flow_FormType)
        {
            if ((flow_FormType.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_FormType, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Flow_FormType.Attach(flow_FormType);
                this.ObjectContext.Flow_FormType.DeleteObject(flow_FormType);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Flow_Node”查询添加顺序。
        public IQueryable<Flow_Node> GetFlow_Node()
        {
            return this.ObjectContext.Flow_Node;
        }

        public void InsertFlow_Node(Flow_Node flow_Node)
        {
            if ((flow_Node.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_Node, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Flow_Node.AddObject(flow_Node);
            }
        }

        public void UpdateFlow_Node(Flow_Node currentFlow_Node)
        {
            this.ObjectContext.Flow_Node.AttachAsModified(currentFlow_Node, this.ChangeSet.GetOriginal(currentFlow_Node));
        }

        public void DeleteFlow_Node(Flow_Node flow_Node)
        {
            if ((flow_Node.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_Node, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Flow_Node.Attach(flow_Node);
                this.ObjectContext.Flow_Node.DeleteObject(flow_Node);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Flow_Opinion”查询添加顺序。
        public IQueryable<Flow_Opinion> GetFlow_Opinion()
        {
            return this.ObjectContext.Flow_Opinion;
        }

        public void InsertFlow_Opinion(Flow_Opinion flow_Opinion)
        {
            if ((flow_Opinion.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_Opinion, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Flow_Opinion.AddObject(flow_Opinion);
            }
        }

        public void UpdateFlow_Opinion(Flow_Opinion currentFlow_Opinion)
        {
            this.ObjectContext.Flow_Opinion.AttachAsModified(currentFlow_Opinion, this.ChangeSet.GetOriginal(currentFlow_Opinion));
        }

        public void DeleteFlow_Opinion(Flow_Opinion flow_Opinion)
        {
            if ((flow_Opinion.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(flow_Opinion, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Flow_Opinion.Attach(flow_Opinion);
                this.ObjectContext.Flow_Opinion.DeleteObject(flow_Opinion);
            }
        }
    }
}


