using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Security.Principal;
using System.ServiceModel.DomainServices.Hosting;
using System.ServiceModel.DomainServices.Server.ApplicationServices;
using SageLightApplication.Web.Models;
using System.Web.Security;
using System.Web;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Web.Resources;
using SageLightApplication.Web.Helper;


namespace SageLightApplication.Web.Services
{


    // TODO: 在部署应用程序时切换为安全终结点。
    //       只应使用 https 传递用户名和密码。
    //       为此，请将 EnableClientAccessAttribute 的 RequiresSecureEndpoint 属性设置为 true。
    //   
    //       [EnableClientAccess(RequiresSecureEndpoint = true)]
    //
    //       有关对域服务使用 https 的更多信息可在 MSDN 上找到。

    /// <summary>
    /// 负责在用户登录应用程序时对用户进行身份验证的域服务。
    ///
    /// AuthenticationBase 类已提供了大部分功能。
    /// </summary>
    [EnableClientAccess]
    public class AuthenticationService : AuthenticationBase<User>
    {
        SystemDomainService sds = new SystemDomainService();
        Sys_User loginUser = null;

        protected override bool ValidateUser(string userName, string password) 
        {
            bool result = false;
            RY3_RockeyModel_X86 tempRY3 = new RY3_RockeyModel_X86();
            RY3_Result tempresult = new RY3_Result(); 
            //验证身份
            IList<Sys_User> userList = sds.GetUserByLoginName(userName).ToList<Sys_User>();
            if (userList.Count == 1)
            {
                LogSystem.LogSystem.WriteOperationLog(string.Format(LogInformation.LogInfo_Login, userList[0].Name), Constants.OperationType.Login, userList[0].UserID);
                loginUser = userList[0];
                //经过加密狗计算密码密文
                //tempresult = tempRY3.MakeMD5Password(password);

                //发布时删除
                tempresult.ErrorID = null;
                tempresult.Result = password;

                if (tempresult.ErrorID != null)
                {
                    string tempstr = RY3_DEFINE.Instance.GetErrorName((uint)tempresult.ErrorID);
                    result = false;
                }
                else
                { 
                    //验证密码
                    if (loginUser.EncryptPassword.Equals(tempresult.Result) &&
                        SageLightApplication.Lib.Helper.DataXMLConfigModel.DataSingleton.UserStatus["Abort"] != loginUser.Status)
                    {
                        //暂停使用BBS系统
                        //if (ForumsService.Instance.Login(userName, password))
                        //{
                        //    //Todo: 登录成功
                        //    result = true;
                        //}
                        //else
                        //{
                        //    //Todo：登录失败,统一密码，更改BBS数据库用户密码
                        //    ForumsService.Instance.ChangePassword(userName, password, userList[0].Email);
                        //    result = true;
                        //}
                        result = true;
                    }
                    else
                    {
                        result = false;
                    }
                }
            }
            else
            {
                result = false;
            }

            return result;
        }

        /// <summary>
        /// 获得验证后的用户信息
        /// </summary>
        /// <param name="pricipal"></param>
        /// <returns></returns>
        protected override User GetAuthenticatedUser(IPrincipal pricipal)
        {            
            User currentUser = new User();
            if (pricipal.Identity.Name != null)
            {
                //设置常用基本信息
                currentUser.Name = pricipal.Identity.Name;
                currentUser.UserID = loginUser.UserID;
                currentUser.UserGUID = loginUser.UserGUID;
                currentUser.UserName = loginUser.Name;
                currentUser.CellPhone = loginUser.CellPhone;
                currentUser.Email = loginUser.Email;
                currentUser.MSN = loginUser.MSN;
                currentUser.QQ = loginUser.QQ;
                currentUser.RealName = loginUser.Name;

                //设置权限相关信息
                currentUser.UserRoles = sds.GetUserRoleByUserID(currentUser.UserID).ToList();
                currentUser.UserModules = sds.GetModuleByRoleID(currentUser.UserRoles);
               
                //判断是否超级用户
                currentUser.isSupperUser = IsSupperUser(currentUser.UserRoles);
                //判断是否结算用户
                currentUser.isBalanceUser = IsBalanceUser(currentUser.UserRoles);
                //判断是否项目修改用户
                currentUser.isProjectChangeUser = IsProjectChangeUser(currentUser.UserRoles);
            }
            return currentUser;
        }

        private bool IsSupperUser(List<Int16> userRoles)
        {
            bool isSupper = false;
            //SageLightApplication.Lib.Helper.DataXMLConfigModel model = new SageLightApplication.Lib.Helper.DataXMLConfigModel(System.Web.HttpContext.Current.Server.MapPath("~/" + "DataConfig.xml"));
            foreach (KeyValuePair<string, Int16> kv in SageLightApplication.Lib.Helper.DataXMLConfigModel.DataSingleton.SupperRole)
            {
                if (userRoles.Contains(kv.Value))
                {
                    isSupper = true;
                    break;
                }
            }
            return isSupper;
        }
        private bool IsBalanceUser(List<Int16> userBalance)
        {
            bool isBalance = false;
            //SageLightApplication.Lib.Helper.DataXMLConfigModel model = new SageLightApplication.Lib.Helper.DataXMLConfigModel(System.Web.HttpContext.Current.Server.MapPath("~/" + "DataConfig.xml"));
            foreach (KeyValuePair<string, Int16> kv in SageLightApplication.Lib.Helper.DataXMLConfigModel.DataSingleton.BalanceRole)
            {
                if (userBalance.Contains(kv.Value))
                {
                    isBalance = true;
                    break;
                }
            }
            return isBalance;
        }

        private bool IsProjectChangeUser(List<Int16> userBalance)
        {
            bool isBalance = false;
            //SageLightApplication.Lib.Helper.DataXMLConfigModel model = new SageLightApplication.Lib.Helper.DataXMLConfigModel(System.Web.HttpContext.Current.Server.MapPath("~/" + "DataConfig.xml"));
            foreach (KeyValuePair<string, Int16> kv in SageLightApplication.Lib.Helper.DataXMLConfigModel.DataSingleton.ProjectChangeRoles)
            {
                if (userBalance.Contains(kv.Value))
                {
                    isBalance = true;
                    break;
                }
            }
            return isBalance;
        }
        
    }

    /// <summary>
    /// 用户基础信息
    /// </summary>
    public class User : UserBase
    {
        public int UserID { get; set; }
        public string UserGUID { get; set; }
        public string UserName { get; set; }
        public string CellPhone { get; set; }
        public string Email { get; set; }
        public string MSN { get; set; }
        public string QQ { get; set; }
        public bool isSupperUser { get; set; }
        public bool isBalanceUser { get; set; }
        public bool isProjectChangeUser { get; set; }
        public List<Int16> UserRoles { get; set; }
        public List<string> UserModules { get; set; }
        public string RealName { get; set; }
    }   
}
