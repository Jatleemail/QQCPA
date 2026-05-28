
namespace SageLightApplication.Web.Services.Generate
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
    public class PersonalDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {

        // TODO:
        // 考虑约束查询方法的结果。如果需要其他输入，
        //可向此方法添加参数或创建具有不同名称的其他查询方法。
        // 为支持分页，需要向“Pers_FileDictionary”查询添加顺序。
        [Query(IsDefault = true)]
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
    }
}


