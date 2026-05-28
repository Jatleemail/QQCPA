
namespace SageLightApplication.Web.Services
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.ComponentModel.DataAnnotations;
    using System.Data;
    using System.Data.Objects;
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
    public class ProcedureDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {

        /// <summary>
        /// 执行删除的存储过程，返回操作结果，
        /// 其中几项删除时判断是否能够通过，
        /// 其他的执行直接删除
        /// </summary>
        /// <param name="CustID"></param>
        /// <returns></returns>
        public bool DeleteProcedure(string TableName, int ID,string Filter)
        {
            var outputParameter = new ObjectParameter("Result", typeof(bool));
            this.ObjectContext.spDeleteMetadata(TableName, ID, Filter,outputParameter);
            return (bool)outputParameter.Value;
        }
    }
}


