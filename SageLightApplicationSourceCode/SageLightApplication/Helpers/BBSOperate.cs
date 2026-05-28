using System;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Navigation;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Helpers
{
    public class BBSOperate
    {
        #region 定义
        //操作完成
        public delegate void BBSOperateCompleteHandler(object sender, BBSOperateCompleteEventArgs e);
        public event BBSOperateCompleteHandler AddUserComplete;

        private WebClient _webClient = new WebClient();
        private string _bbsServerUrl = "http://localhost:4799/SageLightBBS/bbs/";

        //添加用户后的回调函数
        private BBSOperateCompleteHandler _BBSOperateCallBack;

        private BBSOperateCompleteHandler _insideCallBack;
        #endregion

        private void PutEvent(bool isComplete, int error = -1, int newPostNO = -1)
        {
            if (_BBSOperateCallBack != null)
            {
                _BBSOperateCallBack(null, new BBSOperateCompleteEventArgs(isComplete, error, newPostNO));
            }
            if (AddUserComplete != null)
            {
                AddUserComplete(null, new BBSOperateCompleteEventArgs(isComplete, error, newPostNO));
            }
        }

        #region 登录
        private void BBSLogin(string userID, string pass, string retureUrl, BBSOperateCompleteHandler callBack = null)
        {
            _insideCallBack = callBack;

            string uristr = string.Empty;

            uristr = _bbsServerUrl + "Default.aspx?autouser=" + userID + "&x=" + pass + "&rurl=" + retureUrl;
            Uri nu = new Uri(uristr);
            _webClient.DownloadStringCompleted += new DownloadStringCompletedEventHandler(LoginCompleted);
            _webClient.DownloadStringAsync(nu);
        }

        private void LoginCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            if (e.Error == null)
            {
                string rurl = e.Result;
                int tempint = -1;
                string tempstr;
                tempstr = @"url=default.aspx?loginok=";
                tempint = rurl.ToLower().IndexOf(tempstr);

                if (tempint != -1)
                {
                    _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(LoginCompleted);
                    rurl = rurl.Substring(tempint + tempstr.Length);
                    rurl = rurl.Substring(0, rurl.IndexOf("'"));
                  
                    //触发事件
                    if (_insideCallBack != null)
                    {
                        BBSOperateCompleteEventArgs tempea = new BBSOperateCompleteEventArgs(true, -1);
                        tempea.SetInf = rurl;
                        _insideCallBack(null, tempea);
                    }
                }
                else
                {
                    tempstr = @"url=default.aspx?error=login";
                    int errorno = -1;
                    tempint = rurl.ToLower().IndexOf(tempstr);

                    if (tempint != -1)
                    {
                        _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(LoginCompleted);
                        rurl = rurl.Substring(tempint + tempstr.Length);
                        rurl = rurl.Substring(0, rurl.IndexOf("'"));
                        int.TryParse(rurl, out errorno);
                        //触发事件
                        PutEvent(false, errorno);
                    }
                }
            }
        }
        #endregion

        #region 登录到管理
        private void BBSAdminLogin(string retureUrl, BBSOperateCompleteHandler callBack = null)
        {
            string userID = "admin";
            string pass = "admin";
            _insideCallBack = callBack;

            string uristr = string.Empty;

            uristr = _bbsServerUrl + "Admin/Login.aspx?autouser=" + userID + "&x=" + pass + "&rurl=" + retureUrl;
            Uri nu = new Uri(uristr);
            _webClient.DownloadStringCompleted += new DownloadStringCompletedEventHandler(AdminLoginCompleted);
            _webClient.DownloadStringAsync(nu);
        }

        private void AdminLoginCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            if (e.Error == null)
            {
                string rurl = e.Result;
                int tempint = -1;
                string tempstr;
                tempstr = @"url=admin/login.aspx?adminloginok=";
                tempint = rurl.ToLower().IndexOf(tempstr);

                if (tempint != -1)
                {
                    _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(AdminLoginCompleted);
                    rurl = rurl.Substring(tempint + tempstr.Length);
                    rurl = rurl.Substring(0, rurl.IndexOf("'"));

                    //触发事件
                    if (_insideCallBack != null)
                    {
                        BBSOperateCompleteEventArgs tempea = new BBSOperateCompleteEventArgs(true, -1);
                        tempea.SetInf = rurl;
                        _insideCallBack(null, tempea);
                    }
                }
                else
                {
                    tempstr = @"url=admin/login.aspx?error=adminlogin";
                    int errorno = -1;
                    tempint = rurl.ToLower().IndexOf(tempstr);

                    if (tempint != -1)
                    {
                        _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(AdminLoginCompleted);
                        rurl = rurl.Substring(tempint + tempstr.Length);
                        rurl = rurl.Substring(0, rurl.IndexOf("'"));
                        int.TryParse(rurl, out errorno);
                        //触发事件
                        PutEvent(false, errorno);
                    }
                }
            }
        }
        #endregion

        #region 获取分类ID
        public void GetSmallClassID(string smallClassName , BBSOperateCompleteHandler callBack = null)
        {
            _BBSOperateCallBack = callBack;

            string uristr = string.Empty;

            uristr = _bbsServerUrl + "Default.aspx?getsmallclassid=" + smallClassName;
            Uri nu = new Uri(uristr);
            _webClient.DownloadStringCompleted += new DownloadStringCompletedEventHandler(GetSmallClassIDCompleted);
            _webClient.DownloadStringAsync(nu);
        }

        private void GetSmallClassIDCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            if (e.Error == null)
            {
                string rurl = e.Result;
                int tempint = -1;
                tempint = rurl.ToLower().IndexOf(@"url=board-");

                if (tempint != -1)
                {
                    int newono = -1;
                    _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(GetSmallClassIDCompleted);
                    rurl = rurl.Substring(tempint + 10);
                    rurl = rurl.Substring(0, rurl.IndexOf("."));
                    int.TryParse(rurl, out newono);
                    //触发事件
                    PutEvent(true, -1, newono);
                }
                else
                {
                    string tempstr = @"url=default.aspx?error=getsid";
                    int errorno = -1;
                    tempint = rurl.ToLower().IndexOf(tempstr);

                    if (tempint != -1)
                    {
                        _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(GetSmallClassIDCompleted);
                        rurl = rurl.Substring(tempint + tempstr.Length);
                        rurl = rurl.Substring(0, rurl.IndexOf("'"));
                        int.TryParse(rurl, out errorno);
                        //触发事件
                        PutEvent(false, errorno);
                    }
                }
            }
        }
        #endregion

        #region 获取大分类ID
        public void GetBigClassID(string bigClassName, BBSOperateCompleteHandler callBack = null)
        {
            _BBSOperateCallBack = callBack;

            string uristr = string.Empty;

            uristr = _bbsServerUrl + "Default.aspx?getbigclassid=" + bigClassName;
            Uri nu = new Uri(uristr);
            _webClient.DownloadStringCompleted += new DownloadStringCompletedEventHandler(GetBigClassIDCompleted);
            _webClient.DownloadStringAsync(nu);
        }

        private void GetBigClassIDCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            string tempstr=string.Empty;
            if (e.Error == null)
            {
                tempstr = @"url=boardlist-";
                string rurl = e.Result;
                int tempint = -1;
                tempint = rurl.ToLower().IndexOf(tempstr);

                if (tempint != -1)
                {
                    int newono = -1;
                    _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(GetBigClassIDCompleted);
                    rurl = rurl.Substring(tempint + tempstr.Length);
                    rurl = rurl.Substring(0, rurl.IndexOf("."));
                    int.TryParse(rurl, out newono);
                    //触发事件
                    PutEvent(true, -1, newono);
                }
                else
                {
                    tempstr = @"url=default.aspx?error=getbid";
                    int errorno = -1;
                    tempint = rurl.ToLower().IndexOf(tempstr);

                    if (tempint != -1)
                    {
                        _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(GetBigClassIDCompleted);
                        rurl = rurl.Substring(tempint + tempstr.Length);
                        rurl = rurl.Substring(0, rurl.IndexOf("'"));
                        int.TryParse(rurl, out errorno);
                        //触发事件
                        PutEvent(false, errorno);
                    }
                }
            }
        }
        #endregion

        #region 添加用户
        /// <summary>
        /// 添加新用户
        /// </summary>
        /// <param name="userID"></param>
        /// <param name="pass"></param>
        /// <param name="eMail"></param>
        /// <param name="callBack"></param>
        public void AddBBSUser(string userID,string pass,string eMail, BBSOperateCompleteHandler callBack = null)
        {
            _BBSOperateCallBack = callBack;
            
            string uristr = string.Empty;

            if (userID == null || pass == null)
            {
                //触发事件
                PutEvent(false, 0);
            }
            else if (userID == "" || pass == "")
            {
                //触发事件
                PutEvent(false, 0);
            }
            else
            {
                uristr = _bbsServerUrl + "Register.aspx?autoregister=" + userID + "&x=" + pass + "&email=" + eMail;
                Uri nu = new Uri(uristr);

                _webClient.DownloadStringCompleted += new DownloadStringCompletedEventHandler(AddUserCompleted);
                _webClient.DownloadStringAsync(nu);
                
            }
        }

        private void AddUserCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            string rurl = e.Result;
            int tempint = -1;
            tempint = rurl.ToLower().IndexOf(@"url=usertools.aspx");
            
            if (tempint != -1)
            {
                _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(AddUserCompleted);
                //触发事件
                PutEvent(true, -1);
            }
            else
            {
                string tempstr = @"url=default.aspx?error=adduser";
                int errorno = -1;
                tempint = rurl.ToLower().IndexOf(tempstr);
       
                if (tempint != -1)
                {
                    _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(AddUserCompleted);
                    rurl = rurl.Substring(tempint + tempstr.Length);
                    rurl = rurl.Substring(0, rurl.IndexOf("'"));
                    int.TryParse(rurl,out errorno);
                    //触发事件
                    PutEvent(false, errorno);
                }
            }
        }
        #endregion

        #region 添加分类
        /// <summary>
        /// 添加新分类
        /// </summary>
        /// <param name="userID"></param>
        /// <param name="pass"></param>
        /// <param name="projectID"></param>
        /// <param name="callBack"></param>
        public void AddBBSSClass(string userID, int bbsBID = -1, int projectID = -1, BBSOperateCompleteHandler callBack = null)
        {
            _BBSOperateCallBack = callBack;

            string uristr = string.Empty;

            if (userID == null)
            {
                //触发事件
                PutEvent(false, 0);
            }
            else if (userID == "" || projectID == -1 || bbsBID == -1)
            {
                //触发事件
                PutEvent(false, 0);
            }
            else
            {
                //先登录后创建
                BBSAdminLogin("admin/login.aspx?adminloginok=" + bbsBID.ToString() + "," + projectID.ToString() + "," + userID, CanAddSClass);
            }
        }

        public void CanAddSClass(object sender, BBSOperateCompleteEventArgs e)
        {
            string uristr;
            int temppid = -1;
            int tempbbssid = -1;
            string tempuserid = string.Empty;
            string[] tempstrl;
            tempstrl = e.SetInf.Split(',');
            int.TryParse(tempstrl[0], out tempbbssid);
            int.TryParse(tempstrl[1], out temppid);
            tempuserid = tempstrl[2];

            uristr = _bbsServerUrl + "Admin/SmallClassAdd.aspx?BigClassID=" + tempbbssid.ToString() + "&autoaddsclass=pid=" + temppid.ToString() + "&user=" + tempuserid + "&content=Project" + temppid.ToString();

            _webClient.DownloadStringCompleted += new DownloadStringCompletedEventHandler(AddSClassCompleted);
            Uri nu = new Uri(uristr);
            _webClient.DownloadStringAsync(nu);
        }

        private void AddSClassCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            if (e.Error == null)
            {
                string tempstr = string.Empty;
                string rurl = e.Result;
                int tempint = -1;
                tempstr = @"url=boardset.aspx?sclassname=";
                tempint = rurl.ToLower().IndexOf(tempstr);

                if (tempint != -1)
                {
                    
                    _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(AddSClassCompleted);
                    rurl = rurl.Substring(tempint + tempstr.Length);
                    rurl = rurl.Substring(0, rurl.IndexOf("'"));
                   
                    //查询新建分类的ID
                    GetSmallClassID(rurl, _BBSOperateCallBack);
                }
                else
                {
                    tempstr = @"url=default.aspx?error=addsclass";
                    int errorno = -1;
                    tempint = rurl.ToLower().IndexOf(tempstr);

                    if (tempint != -1)
                    {
                        _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(AddSClassCompleted);
                        rurl = rurl.Substring(tempint + tempstr.Length);
                        rurl = rurl.Substring(0, rurl.IndexOf("'"));
                        int.TryParse(rurl, out errorno);
                        //触发事件
                        PutEvent(false, errorno);
                    }
                }
            }
        }
        #endregion

        #region 添加主题
        /// <summary>
        /// 添加新主题
        /// </summary>
        /// <param name="userID"></param>
        /// <param name="pass"></param>
        /// <param name="projectID"></param>
        /// <param name="callBack"></param>
        public void AddBBSPost(string userID, string pass,int bbsSID = -1, int projectID = -1, BBSOperateCompleteHandler callBack = null)
        {
            _BBSOperateCallBack = callBack;

            string uristr = string.Empty;

            if (userID == null || pass == null)
            {
                //触发事件
                PutEvent(false, 0);
            }
            else if (userID == "" || pass == "" || projectID == -1 || bbsSID == -1)
            {
                //触发事件
                PutEvent(false, 0);
            }
            else
            {
                //先登录后创建
                BBSLogin(userID, pass, "Default.aspx?loginok=" + bbsSID.ToString() + "," + projectID.ToString(), CanAddPost);

            }
        }

        public void CanAddPost(object sender, BBSOperateCompleteEventArgs e)
        {
            string uristr;
            int temppid=-1;
            int tempbbssid=-1;
            string[] tempstrl;
            tempstrl = e.SetInf.Split(',');
            int.TryParse(tempstrl[0], out tempbbssid);
            int.TryParse(tempstrl[1], out temppid);
            uristr = _bbsServerUrl + "Post.aspx?SmallClassID=" + tempbbssid.ToString() +"&autoaddpost=pid=" + temppid.ToString() + "&content=" + e.NewObjectNO.ToString();

            //先登录后创建

            _webClient.DownloadStringCompleted += new DownloadStringCompletedEventHandler(AddPostCompleted);
            Uri nu = new Uri(uristr);
            _webClient.DownloadStringAsync(nu);
        }

        private void AddPostCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            if (e.Error == null)
            {
                string rurl = e.Result;
                int tempint = -1;
                tempint = rurl.ToLower().IndexOf(@"url=topic-");

                if (tempint != -1)
                {
                    int newono = -1;
                    _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(AddPostCompleted);
                    rurl = rurl.Substring(tempint + 10);
                    rurl = rurl.Substring(0, rurl.IndexOf("."));
                    int.TryParse(rurl, out newono);
                    //触发事件
                    PutEvent(true, -1, newono);
                }
                else
                {
                    string tempstr = @"url=default.aspx?error=addpost";
                    int errorno = -1;
                    tempint = rurl.ToLower().IndexOf(tempstr);

                    if (tempint != -1)
                    {
                        _webClient.DownloadStringCompleted -= new DownloadStringCompletedEventHandler(AddPostCompleted);
                        rurl = rurl.Substring(tempint + tempstr.Length);
                        rurl = rurl.Substring(0, rurl.IndexOf("'"));
                        int.TryParse(rurl, out errorno);
                        //触发事件
                        PutEvent(false, errorno);
                    }
                }
            }
        }
        #endregion

    }


    /// <summary>
    /// 操作完成Args
    /// </summary>
    public class BBSOperateCompleteEventArgs : EventArgs
    {
        private int _errorStr;
        private int _newObjectNO;
        private string _setInf;

        public string SetInf
        {
            get { return _setInf; }
            set { _setInf = value; }
        }

        public int NewObjectNO
        {
            get { return _newObjectNO; }
            set { _newObjectNO = value; }
        } 
        private bool _isComplete = false;

        public bool IsComplete
        {
            get { return _isComplete; }
            set { _isComplete = value; }
        }

        public int ErrorStr
        {
            get { return _errorStr; }
            set { _errorStr = value; }
        }

        public BBSOperateCompleteEventArgs(bool isComplete, int errorStr = -1, int newObjectNO=-1)
        {
            ErrorStr = errorStr;
            IsComplete = isComplete;
            NewObjectNO = newObjectNO;
        }
    }
}
