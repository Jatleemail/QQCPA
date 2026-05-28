using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Security;

namespace SageLightApplication.Web.Services
{
    public class ForumsService
    {        
        private static readonly ForumsService _forumsServiceSingleton = new ForumsService();
        public static ForumsService Instance
        {
            get { return _forumsServiceSingleton; }
        }

        private ForumsService()
        {
        }

        #region User Login
        public bool Login(string UserName, string Password)
        {
            try
            {
                SageLightBBSForums.AuthHeader AuthHeader = new SageLightBBSForums.AuthHeader();
                AuthHeader.SecretKey = FormsAuthentication.HashPasswordForStoringInConfigFile(UserName, "md5");
                SageLightBBSForums.YafMembershipSoapClient forums = new SageLightBBSForums.YafMembershipSoapClient();
                return forums.Login(AuthHeader, UserName, Password);
            }
            catch (Exception ex)
            {
                return false;
            }
        }
        #endregion

        #region Registe New User
        public bool RegisteNewUser(string userName, string password, string email)
        {
            try
            {                
                SageLightBBSForums.AuthHeader AuthHeader = new SageLightBBSForums.AuthHeader();
                AuthHeader.SecretKey = FormsAuthentication.HashPasswordForStoringInConfigFile(userName, "md5");
                SageLightBBSForums.YafMembershipSoapClient forums = new SageLightBBSForums.YafMembershipSoapClient();
                SageLightBBSForums.MembershipCreateStatus Status = forums.CreateUser(AuthHeader, userName, password, email);
                if (Status == SageLightBBSForums.MembershipCreateStatus.Success)
                {
                    return true;
                }
                else
                {
                    return false;
                }
            }
            catch (Exception ex)
            {
                return false;                
            }
        }
        #endregion

        #region
        public long CreateNewForum(string userName, string des)
        {
            long forumID = 0;
            try
            {
                SageLightBBSForums.AuthHeader AuthHeader = new SageLightBBSForums.AuthHeader();
                AuthHeader.SecretKey = FormsAuthentication.HashPasswordForStoringInConfigFile(userName, "md5");
                SageLightBBSForums.YafMembershipSoapClient forums = new SageLightBBSForums.YafMembershipSoapClient();
                forumID = forums.CreateNewForum(AuthHeader, userName, des);
            }
            catch (Exception ex)
            {
                //todo: 需要记录日志
                forumID = 0;
            }
            return forumID;
        }
        #endregion

        #region 更改密码 
        public bool ChangePassword(string userName, string newPassword, string email)
        {
            bool isSuccess = false;
            try
            {
                SageLightBBSForums.AuthHeader AuthHeader = new SageLightBBSForums.AuthHeader();
                AuthHeader.SecretKey = FormsAuthentication.HashPasswordForStoringInConfigFile(userName, "md5");
                SageLightBBSForums.YafMembershipSoapClient forums = new SageLightBBSForums.YafMembershipSoapClient();
                SageLightBBSForums.MembershipCreateStatus Status = forums.ChangePassword(AuthHeader, userName, newPassword, email);
                if (Status == SageLightBBSForums.MembershipCreateStatus.Success)
                {
                    isSuccess = true;
                }
                else
                {
                    isSuccess = false;
                }
            }
            catch (Exception ex)
            {
                isSuccess = false;
            }
            return isSuccess;
        }
        #endregion
    }
}