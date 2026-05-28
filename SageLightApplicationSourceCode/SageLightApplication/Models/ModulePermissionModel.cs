
namespace SageLightApplication.Models
{
    /// <summary>
    /// 模块权限模型
    /// </summary>
    public class ModulePermissionModel
    {
        public string ModuleID { get; set;}
        public string ModuleName { get; set; }
        public string Catetory { get; set; }        
        public bool CanLook { get; set; }
        public bool CanCreate { get; set; }
        public bool CanModify { get; set; }
        public bool CanDelete { get; set; }
        public bool CanManage { get; set; }

        public ModulePermissionModel(string moduleId,string moduleName,string category,bool canLook,bool canCreate,bool canModify,bool canDelete,bool canManage)
        {
            this.ModuleID = moduleId;
            this.ModuleName = moduleName;
            this.Catetory = category;
            this.CanLook = canLook;
            this.CanCreate = canCreate;
            this.CanModify = canModify;
            this.CanDelete = canDelete;
            this.CanManage = canManage;
        }
    }    
}
