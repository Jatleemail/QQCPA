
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
    public class SystemStatusDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {

        // TODO:
        // Consider constraining the results of your query method.  If you need additional input you can
        // add parameters to this method or create additional query methods with different names.
        // To support paging you will need to add ordering to the 'Sys_Status' query.
        public IQueryable<Sys_Status> GetSys_Status()
        {
            return this.ObjectContext.Sys_Status;
        }

        public void InsertSys_Status(Sys_Status sys_Status)
        {
            if ((sys_Status.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Status, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_Status.AddObject(sys_Status);
            }
        }

        public void UpdateSys_Status(Sys_Status currentSys_Status)
        {
            this.ObjectContext.Sys_Status.AttachAsModified(currentSys_Status, this.ChangeSet.GetOriginal(currentSys_Status));
        }

        public void DeleteSys_Status(Sys_Status sys_Status)
        {
            if ((sys_Status.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_Status, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_Status.Attach(sys_Status);
                this.ObjectContext.Sys_Status.DeleteObject(sys_Status);
            }
        }
    }
}


