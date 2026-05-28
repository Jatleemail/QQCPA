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
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;

namespace SageLightApplication.LogSystem
{
    public class LogSystem
    {
        public static void WriteOperationLog(string logMessage, Constants.OperationType operationType, int? userID)
        {
            SystemDomainContext _sysContext = new SystemDomainContext();
            //_sysContext.RecordOperationLog()
            _sysContext.RecordOperationLog(logMessage, (int)operationType, userID);
        }
        public static void WriteErrorLog(string logMessage)
        {
            SystemDomainContext _sysContext = new SystemDomainContext();
            _sysContext.WriteErrorLog(logMessage);
        }
    }
}
