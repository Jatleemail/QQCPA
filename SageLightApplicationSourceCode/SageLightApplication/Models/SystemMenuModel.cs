using System.Linq;
using System.Collections.Generic;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Collections.ObjectModel;
using SageLightApplication.Lib.Converters;

namespace SageLightApplication.Models
{
    /// <summary>
    /// 系统菜单数据模型，用于列表菜单的显示
    /// </summary>
    public class SystemMenuModel
    {
        public string ModuleID {get;set;}
        public string ModuleName {get;set;}
        public string ParentModuleID {get;set;}
        public string IconUri { get; set; }
        public string NavigateUri {get;set;}
        public string FilePath { get; set; }
        public bool RemoteOpen { get; set; }
        public Collection<SystemMenuModel> SubMenus { get; set; }

        public static Collection<SystemMenuModel> InitSystemMenuData(List<Sys_Module> MenuList)
        {
            List<Sys_Module> roots = (from item in MenuList
                                      where item.ParentModuleID == null
                                      orderby item.Sort
                                      select item).ToList<Sys_Module>();
            if (roots.Count >= 1)
            {//树的根目录
                Collection<SystemMenuModel> collection = new Collection<SystemMenuModel>();
                foreach (Sys_Module root in roots)
                {
                    SystemMenuModel smm = new SystemMenuModel();
                    smm.ModuleID = root.ModuleID;
                    smm.ModuleName = root.ModuleName;
                    smm.ParentModuleID = root.ParentModuleID;
                    smm.IconUri = IconPathConverter.GetMenuIconSource(root.IconUri);
                    smm.NavigateUri = root.NavigateUri;
                    smm.FilePath = root.FilePath;
                    smm.RemoteOpen = (bool)root.isRemoteOpen;
                    smm.SubMenus = AddSubMenu(smm, MenuList);
                    collection.Add(smm);
                }
                return collection;
            }
            else
                return null;
        }

        private static Collection<SystemMenuModel> AddSubMenu(SystemMenuModel parentData, IList<Sys_Module> menuList)
        {//添加子节点数据
            List<Sys_Module> childs = (from item in menuList
                                    where item.ParentModuleID == parentData.ModuleID
                                    orderby item.Sort
                                    select item).ToList<Sys_Module>();
            if (childs.Count >= 1)
            {
                Collection<SystemMenuModel> collection = new Collection<SystemMenuModel>();
                foreach (Sys_Module child in childs)
                {
                    SystemMenuModel smm = new SystemMenuModel();
                    smm.ModuleID = child.ModuleID;
                    smm.ModuleName = child.ModuleName;
                    smm.ParentModuleID = child.ParentModuleID;
                    smm.IconUri = IconPathConverter.GetMenuIconSource(child.IconUri);
                    smm.NavigateUri = child.NavigateUri;
                    smm.FilePath = child.FilePath;
                    smm.RemoteOpen = (bool)child.isRemoteOpen;
                    smm.SubMenus = AddSubMenu(smm, menuList);
                    collection.Add(smm);
                }
                return collection;
            }
            else
                return null;
        }
    }
}
