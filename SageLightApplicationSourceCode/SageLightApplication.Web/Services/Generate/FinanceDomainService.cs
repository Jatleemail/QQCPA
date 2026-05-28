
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
    public partial class FinanceDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Fina_HasPayable”查询添加顺序。
        public IQueryable<Fina_HasPayable> GetFina_HasPayable()
        {
            return this.ObjectContext.Fina_HasPayable;
        }

        public void InsertFina_HasPayable(Fina_HasPayable fina_HasPayable)
        {
            if ((fina_HasPayable.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_HasPayable, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Fina_HasPayable.AddObject(fina_HasPayable);
            }
        }

        public void UpdateFina_HasPayable(Fina_HasPayable currentFina_HasPayable)
        {
            this.ObjectContext.Fina_HasPayable.AttachAsModified(currentFina_HasPayable, this.ChangeSet.GetOriginal(currentFina_HasPayable));
        }

        public void DeleteFina_HasPayable(Fina_HasPayable fina_HasPayable)
        {
            if ((fina_HasPayable.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_HasPayable, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Fina_HasPayable.Attach(fina_HasPayable);
                this.ObjectContext.Fina_HasPayable.DeleteObject(fina_HasPayable);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Fina_HasReceived”查询添加顺序。
        public IQueryable<Fina_HasReceived> GetFina_HasReceived()
        {
            return this.ObjectContext.Fina_HasReceived;
        }

        public void InsertFina_HasReceived(Fina_HasReceived fina_HasReceived)
        {
            if ((fina_HasReceived.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_HasReceived, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Fina_HasReceived.AddObject(fina_HasReceived);
            }
        }

        public void UpdateFina_HasReceived(Fina_HasReceived currentFina_HasReceived)
        {
            this.ObjectContext.Fina_HasReceived.AttachAsModified(currentFina_HasReceived, this.ChangeSet.GetOriginal(currentFina_HasReceived));
        }

        public void DeleteFina_HasReceived(Fina_HasReceived fina_HasReceived)
        {
            if ((fina_HasReceived.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_HasReceived, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Fina_HasReceived.Attach(fina_HasReceived);
                this.ObjectContext.Fina_HasReceived.DeleteObject(fina_HasReceived);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Fina_Invoice”查询添加顺序。
        public IQueryable<Fina_Invoice> GetFina_Invoice()
        {
            return this.ObjectContext.Fina_Invoice;
        }

        public void InsertFina_Invoice(Fina_Invoice fina_Invoice)
        {
            if ((fina_Invoice.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_Invoice, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Fina_Invoice.AddObject(fina_Invoice);
            }
        }

        public void UpdateFina_Invoice(Fina_Invoice currentFina_Invoice)
        {
            this.ObjectContext.Fina_Invoice.AttachAsModified(currentFina_Invoice, this.ChangeSet.GetOriginal(currentFina_Invoice));
        }

        public void DeleteFina_Invoice(Fina_Invoice fina_Invoice)
        {
            if ((fina_Invoice.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_Invoice, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Fina_Invoice.Attach(fina_Invoice);
                this.ObjectContext.Fina_Invoice.DeleteObject(fina_Invoice);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Fina_InvoiceDetail”查询添加顺序。
        public IQueryable<Fina_InvoiceDetail> GetFina_InvoiceDetail()
        {
            return this.ObjectContext.Fina_InvoiceDetail;
        }

        public void InsertFina_InvoiceDetail(Fina_InvoiceDetail fina_InvoiceDetail)
        {
            if ((fina_InvoiceDetail.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_InvoiceDetail, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Fina_InvoiceDetail.AddObject(fina_InvoiceDetail);
            }
        }

        public void UpdateFina_InvoiceDetail(Fina_InvoiceDetail currentFina_InvoiceDetail)
        {
            this.ObjectContext.Fina_InvoiceDetail.AttachAsModified(currentFina_InvoiceDetail, this.ChangeSet.GetOriginal(currentFina_InvoiceDetail));
        }

        public void DeleteFina_InvoiceDetail(Fina_InvoiceDetail fina_InvoiceDetail)
        {
            if ((fina_InvoiceDetail.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_InvoiceDetail, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Fina_InvoiceDetail.Attach(fina_InvoiceDetail);
                this.ObjectContext.Fina_InvoiceDetail.DeleteObject(fina_InvoiceDetail);
            }
        }
        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Fina_RealCollection”查询添加顺序。
        public IQueryable<Fina_RealCollection> GetFina_RealCollection()
        {
            return this.ObjectContext.Fina_RealCollection;
        }

        public void InsertFina_RealCollection(Fina_RealCollection fina_RealCollection)
        {
            if ((fina_RealCollection.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_RealCollection, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Fina_RealCollection.AddObject(fina_RealCollection);
            }
        }

        public void UpdateFina_RealCollection(Fina_RealCollection currentFina_RealCollection)
        {
            this.ObjectContext.Fina_RealCollection.AttachAsModified(currentFina_RealCollection, this.ChangeSet.GetOriginal(currentFina_RealCollection));
        }

        public void DeleteFina_RealCollection(Fina_RealCollection fina_RealCollection)
        {
            if ((fina_RealCollection.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_RealCollection, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Fina_RealCollection.Attach(fina_RealCollection);
                this.ObjectContext.Fina_RealCollection.DeleteObject(fina_RealCollection);
            }
        }

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Fina_RealPayable”查询添加顺序。
        public IQueryable<Fina_RealPayable> GetFina_RealPayable()
        {
            return this.ObjectContext.Fina_RealPayable;
        }

        public void InsertFina_RealPayable(Fina_RealPayable fina_RealPayable)
        {
            if ((fina_RealPayable.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_RealPayable, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Fina_RealPayable.AddObject(fina_RealPayable);
            }
        }

        public void UpdateFina_RealPayable(Fina_RealPayable currentFina_RealPayable)
        {
            this.ObjectContext.Fina_RealPayable.AttachAsModified(currentFina_RealPayable, this.ChangeSet.GetOriginal(currentFina_RealPayable));
        }

        public void DeleteFina_RealPayable(Fina_RealPayable fina_RealPayable)
        {
            if ((fina_RealPayable.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(fina_RealPayable, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Fina_RealPayable.Attach(fina_RealPayable);
                this.ObjectContext.Fina_RealPayable.DeleteObject(fina_RealPayable);
            }
        }

    }
}


