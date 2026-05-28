using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Security;
using System.Web.SessionState;
using System.Web.Routing;
using log4net;
using SageLightApplication.Web.MessageSystem;
using SageLightApplication.Web.Helper;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Web
{
    public class Global : System.Web.HttpApplication
    {
        Random rd = null;
        protected void Application_Start(object sender, EventArgs e)
        {
            SageLightApplication.Lib.Helper.DataXMLConfigModel.DataSingleton = new SageLightApplication.Lib.Helper.DataXMLConfigModel(System.Web.HttpContext.Current.Server.MapPath("~/" + "DataConfig.xml"));
            //在应用程序启动时运行的代码    
            log4net.Config.XmlConfigurator.Configure();
            try
            {
                //注册亿美短信接口
                rd = new Random();
                EUCPComm comm = EUCPComm.GetInstance();
                comm.mySmsContent += new EUCPComm.deleSQF(comm_mySmsContent);
                comm.mySmsReport += new EUCPComm.delegSMSReport(comm_mySmsReport);
                comm.mySmsReportEx += new EUCPComm.delegSMSReportEx(comm_mySmsReportEx);

                //SMSSystem.Instance.SMSRegister();
            }
            catch (System.Exception ex)
            {
                //注册亿美短信接口失败
                LogSystem.LogSystem.WriteErrorLog(ex.Message, Constants.LogSystemType.ErrorLog, 0);
            }
            try
            {
                //验证服务器加密狗
                RY3_RockeyModel_X86 tempry = new RY3_RockeyModel_X86();
                RY3_Result tempresult = null;//tempry.IsAuthorizationDeadline();
                //if (tempresult.ErrorID != null)
                //{
                //    string tempstr = RY3_DEFINE.Instance.GetErrorName((uint)tempresult.ErrorID);
                //    throw new Exception(tempstr);
                //}
                if ((bool)tempresult.Result)
                {

                }
            }
            catch (System.Exception ex)
            {
                LogSystem.LogSystem.WriteErrorLog(ex.StackTrace.ToString(), Constants.LogSystemType.ErrorLog, 0);
            }
        }

        protected void Session_Start(object sender, EventArgs e)
        {

        }

        protected void Application_BeginRequest(object sender, EventArgs e)
        {

        }

        protected void Application_AuthenticateRequest(object sender, EventArgs e)
        {

        }

        protected void Application_Error(object sender, EventArgs e)
        {

        }

        protected void Session_End(object sender, EventArgs e)
        {

        }

        protected void Application_End(object sender, EventArgs e)
        {

        }

        void comm_mySmsReportEx(string seq, string mobile, string errorCode, string serviceCodeAdd, string reportType, ref int flag)
        {
            GlobalDate date = GlobalDate.GetDate();
            SMSReport report = new SMSReport();
            report.seq = seq;
            report.mobile = mobile;
            report.errorCode = errorCode;
            report.serviceCodeAdd = serviceCodeAdd;
            report.reportType = reportType;
            report.flag = flag;
            date.SMSReportList.Add(report);
        }

        void comm_mySmsReport(string mobile, string errorCode, string serviceCodeAdd, string reportType, ref int flag)
        {
            GlobalDate date = GlobalDate.GetDate();
            SMSReport report = new SMSReport();
            report.seq = "0";
            report.mobile = mobile;
            report.errorCode = errorCode;
            report.serviceCodeAdd = serviceCodeAdd;
            report.reportType = reportType;
            report.flag = flag;
            date.SMSReportList.Add(report);
        }

        void comm_mySmsContent(string mobile, string senderaddi, string recvaddi, string ct, string sd, ref int flag)
        {
            GlobalDate date = GlobalDate.GetDate();
            SMSContent content = new SMSContent();
            content.Mobile = mobile;
            content.Senderaddi = senderaddi;
            content.Recvaddi = recvaddi;
            content.Ct = ct;
            content.Sd = sd;
            content.Flag = flag;
            content.Id = System.DateTime.Now.Ticks + rd.Next(1, 100);
            date.SMSContentList.Add(content);
        }
    }
}