using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Configuration;
using System.Configuration;
using System.Net.Mail;
using SageLightApplication.Lib.Definitions;
using System.IO;

namespace SageLightApplication.Web.MessageSystem
{
    public class MailSystem
    {
        private static readonly MailSystem _mailSystem = new MailSystem();
        private static string _projectMailBody = ConfigurationManager.AppSettings["ProjectMailBody"].ToString();
        private static string _informationMailBody = ConfigurationManager.AppSettings["InformationMailBody"].ToString();
        public static MailSystem Instance
        {
            get { return _mailSystem; }
        }

        private string SetMessageBody(string bodyAddress, string title, string messageStr)
        {
            string str = string.Empty;
            StreamReader sr = new StreamReader(System.Web.HttpContext.Current.Server.MapPath("~/" + bodyAddress));
            str = sr.ReadToEnd();
            str = string.Format(str, title, title, messageStr, messageStr);
            sr.Close();
            return str;
        }

        private string SetInformationMessageBody(string bodyAddress, string title,string userName,string messageStr)
        {
            string str = string.Empty;
            StreamReader sr = new StreamReader(System.Web.HttpContext.Current.Server.MapPath("~/" + bodyAddress));
            str = sr.ReadToEnd();
            str = string.Format(str, title, userName, messageStr);
            sr.Close();
            return str;
        }

        public void MailSendMessage(string title, string messageStr, string[] mailAddress)
        {
            if (mailAddress == null || mailAddress.Length==0)
            {
                return;
            }
            using (MailMessage message = new MailMessage())
            {
                //设置收件人
                foreach (string mail in mailAddress)
                {
                    message.To.Add(new MailAddress(mail));
                }
                message.IsBodyHtml = true;
                message.Subject = title;
                message.Body = SetMessageBody(_projectMailBody, messageStr, title);
                SmtpClient mailClient = new SmtpClient();
                try
                {                
                    mailClient.Send(message);
                }
                catch (System.Exception ex)
                {
                	//todo：写入错误日志
                    LogSystem.LogSystem.WriteErrorLog(ex.Message, Constants.LogSystemType.ErrorLog, 0);
                }
            }
        }
        public void MailSendInfomationMessage(string title, string userName, string messageStr, string[] mailAddress)
        {
            if (mailAddress == null)
            {
                return;
            }
            using (MailMessage message = new MailMessage())
            {
                //设置收件人
                foreach (string mail in mailAddress)
                {
                    message.To.Add(new MailAddress(mail));
                }
                message.IsBodyHtml = true;
                message.Subject = title;
                message.Body = SetInformationMessageBody(_informationMailBody, title, userName, messageStr); ;
                SmtpClient mailClient = new SmtpClient();
                try
                {
                    mailClient.Send(message);
                }
                catch (System.Exception ex)
                {
                    //todo：写入错误日志
                    LogSystem.LogSystem.WriteErrorLog(ex.Message, Constants.LogSystemType.ErrorLog, 0);
                }
            }
        }
    }
}