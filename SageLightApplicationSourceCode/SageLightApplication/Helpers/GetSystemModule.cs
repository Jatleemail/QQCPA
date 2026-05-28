using System;
using System.Linq;
using SageLightApplication.Web.Models;
using System.Collections.Generic;
using SageLightApplication.Models;

namespace SageLightApplication.Helpers
{
    public class GetSystemModule
    {
        /// <summary>
        /// 根据模块编号获取模块信息
        /// </summary>
        /// <param name="moduleId"></param>
        /// <returns></returns>
        public static Sys_Module GetModuleByModuleID(string moduleID)
        {
            return DictionaryModel.Instance.SystemModule.Where<Sys_Module>(c => c.ModuleID == moduleID).FirstOrDefault();
        }

        /// <summary>
        /// 根据模块编号获取文件路径
        /// </summary>
        /// <param name="moduleID"></param>
        /// <returns></returns>
        public static string GetFilePathByModuleID(string moduleID)
        {
            return DictionaryModel.Instance.SystemModule.Where(c => c.ModuleID == moduleID).Select(c => c.FilePath).FirstOrDefault();
        }

        /// <summary>
        /// 根据模块编号获取其下级模块
        /// </summary>
        /// <param name="moduleID"></param>
        /// <returns></returns>
        public static List<Sys_Module> GetSunModuleByModuleId(string moduleID)
        { 
            return DictionaryModel.Instance.SystemModule.Where<Sys_Module>(c => c.ParentModuleID == moduleID).ToList();
        }        
    }
}
