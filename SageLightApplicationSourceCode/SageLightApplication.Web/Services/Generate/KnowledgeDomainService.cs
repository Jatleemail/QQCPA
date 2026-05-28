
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
    public partial class KnowledgeDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“File_Management”查询添加顺序。
        [Query(IsDefault = true)]
        public IQueryable<File_Management> GetFile_Management()
        {
            return this.ObjectContext.File_Management;
        }

        public void InsertFile_Management(File_Management file_Management)
        {
            if ((file_Management.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(file_Management, EntityState.Added);
            }
            else
            {
                this.ObjectContext.File_Management.AddObject(file_Management);
            }
        }

        public void UpdateFile_Management(File_Management currentFile_Management)
        {
            this.ObjectContext.File_Management.AttachAsModified(currentFile_Management, this.ChangeSet.GetOriginal(currentFile_Management));
        }

        public void DeleteFile_Management(File_Management file_Management)
        {
            if ((file_Management.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(file_Management, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.File_Management.Attach(file_Management);
                this.ObjectContext.File_Management.DeleteObject(file_Management);
            }
        }
    }
}


