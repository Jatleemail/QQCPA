using System;
using System.Collections;
using System.Collections.Generic;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Models;
using System.Linq;
using SageLightApplication.Web.Models;
using System.Security.Cryptography;

namespace SageLightApplication.Helpers
{
    public class GetUserPermission
    {
        /// <summary>
        /// 判断指定角色是否存在
        /// </summary>
        /// <param name="roleID"></param>
        /// <returns></returns>
        public static bool IsInRole(Int16 roleID)
        {
            bool result = false;
            if (WebContext.Current.User.IsAuthenticated)
            {
                IEnumerator enumerator = WebContext.Current.User.UserRoles.GetEnumerator();
                while (enumerator.MoveNext())
                { 
                    result = (Int16)enumerator.Current == roleID ? true : false;
                    if (result) break;
                }
            }
            return result;
        }

        /// <summary>
        /// 获得用户模块的权限
        /// </summary>
        /// <param name="moduleID"></param>
        /// <returns></returns>
        public static bool[] GetModulePermission(string moduleID)
        {
            bool[] result = new bool[] {};
            if (WebContext.Current.User.IsAuthenticated)
            {
                IEnumerator enumerator = WebContext.Current.User.UserModules.GetEnumerator();
                while (enumerator.MoveNext())
                {
                    string[] strArray= enumerator.Current.ToString().Split(new char[] {':'});
                    if(strArray[0] == moduleID)
                    { 
                        result =StringToBools(strArray[1]); 
                        break;
                    }
                }
            }

            return result;
        }

        private static bool[] StringToBools(string boolString)
        {
            if (string.IsNullOrEmpty(boolString))            
               return null;
               
            bool[] result = new bool[5];
            char[] target = boolString.ToCharArray();
            for (int i = 0; i < target.Length; i++)
            {                
                result[i] = target[i].Equals('1');
            }
            return result;
        }

        /// <summary>
        /// 判断模块指定权限
        /// </summary>
        /// <param name="moduleID"></param>
        /// <param name="userPermission"></param>
        /// <returns></returns>
        public static bool IsModulePermission(string moduleID, Constants.UserPermission userPermission)
        {
            bool result = false;
            if (WebContext.Current.User.IsAuthenticated)
            {
                IEnumerator enumerator = WebContext.Current.User.UserModules.GetEnumerator();
                while (enumerator.MoveNext())
                {
                    string[] strArray = enumerator.Current.ToString().Split(new char[] { ':' });
                    if (strArray[0] == moduleID)
                    {                        
                        result = strArray[1][(int)userPermission].Equals('1');
                        break;
                    }
                }
            }

            return result;            
        }
    }
}
