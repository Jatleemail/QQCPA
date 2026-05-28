using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using log4net;
using System.Reflection;
using System.IO;
using SageLightApplication.Lib.Definitions;
using System.Text;

namespace SageLightApplication.Web.LogSystem
{
    [assembly: log4net.Config.XmlConfigurator(Watch = true)]  
    public class LogSystem
    {
        private static readonly LogSystem _logSysSingleton = new LogSystem();
        public static LogSystem Instance
        {   
            get { return _logSysSingleton; }
        }
        public static ILog Operationlog = LogManager.GetLogger("OperationLogging");
        public static ILog Errorlog = LogManager.GetLogger("ErrorLogging");
        public static ILog SMSlog = LogManager.GetLogger("UserSMSLogging");

        public LogSystem()
        {

        }

        /// <summary>
        /// 操作日志
        /// </summary>
        /// <param name="logMessage"></param>
        /// <param name="operationType"></param>
        /// <param name="userID"></param>
        public static void WriteOperationLog(string logMessage, Constants.OperationType operationType, int? userID)
        {
            StringBuilder str = new StringBuilder();
            str.Append("\t");
            str.Append(userID);
            str.Append("\t");
            str.Append(((int)operationType).ToString());
            str.Append("\t");
            str.Append(logMessage);
            Operationlog.Info(str);
        }

        /// <summary>
        /// 错误日志
        /// </summary>
        /// <param name="logMessage"></param>
        /// <param name="logType"></param>
        /// <param name="userID"></param>
        public static void WriteErrorLog(string logMessage, Constants.LogSystemType logType, int? userID)
        {
            StringBuilder str = new StringBuilder();
            str.Append("\t");
            str.Append(userID);
            str.Append("\t");
            str.Append(((int)logType).ToString());
            str.Append("\t");
            str.Append(logMessage);
            Errorlog.Error(str);
        }

        /// <summary>
        /// 记录短信发送日志
        /// </summary>
        /// <param name="logMessage"></param>
        /// <param name="logType"></param>
        /// <param name="userID"></param>
        public static void WriteSMSLog(string logMessage, Constants.LogSystemType logType, int? userID)
        {
            StringBuilder str = new StringBuilder();
            str.Append("\t");
            str.Append(userID);
            str.Append("\t");
            str.Append(((int)logType).ToString());
            str.Append("\t");
            str.Append(logMessage);
            SMSlog.Debug(str);
        }
    }
}