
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


    // Implements application logic using the SageLightDBEntities context.
    // TODO: Add your application logic to these methods or in additional methods.
    // TODO: Wire up authentication (Windows/ASP.NET Forms) and uncomment the following to disable anonymous access
    // Also consider adding roles to restrict access as appropriate.
    // [RequiresAuthentication]
    [EnableClientAccess()]
    public class ProjectViewDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'viewProjectInfoes' query.
        public IQueryable<viewProjectInfo> GetViewProjectInfoes()
        {
            return this.ObjectContext.viewProjectInfoes;
        }

        public void InsertViewProjectInfo(viewProjectInfo viewProjectInfo)
        {
            if ((viewProjectInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(viewProjectInfo, EntityState.Added);
            }
            else
            {
                this.ObjectContext.viewProjectInfoes.AddObject(viewProjectInfo);
            }
        }

        public void UpdateViewProjectInfo(viewProjectInfo currentviewProjectInfo)
        {
            this.ObjectContext.viewProjectInfoes.AttachAsModified(currentviewProjectInfo, this.ChangeSet.GetOriginal(currentviewProjectInfo));
        }

        public void DeleteViewProjectInfo(viewProjectInfo viewProjectInfo)
        {
            if ((viewProjectInfo.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(viewProjectInfo, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.viewProjectInfoes.Attach(viewProjectInfo);
                this.ObjectContext.viewProjectInfoes.DeleteObject(viewProjectInfo);
            } 
        }
    }
}


