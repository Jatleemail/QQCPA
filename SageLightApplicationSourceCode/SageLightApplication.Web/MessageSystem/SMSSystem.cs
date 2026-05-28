using System;
using System.Collections.Generic;
using System.Linq;
using System.Web;
using System.Web.Configuration;
using System.Configuration;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Web.MessageSystem
{
    public class SMSSystem
    {
        private static readonly SMSSystem _smsSystem = new SMSSystem();
        private static MessageSDKService.SDKClientClient _smsClient = null;
        private static string _smsCompanyNumber = ConfigurationManager.AppSettings["SMSCompanyNumber"].ToString();
        private static string _smsCompanyKey = ConfigurationManager.AppSettings["SMSCompanyKey"].ToString();
        private static string _smsCompanySerialpass = ConfigurationManager.AppSettings["SMSCompanySerialpass"].ToString();
        private static string _regError = "注册失败";
        private static string _sendError = "发送失败";
        private bool _isNeedSMS = false;
        public static SMSSystem Instance
        {
            get 
            {
                try
                {
                    _smsClient = new MessageSDKService.SDKClientClient();
                }
                catch (System.Exception ex)
                {
                    LogSystem.LogSystem.WriteErrorLog(ex.Message, Constants.LogSystemType.ErrorLog, 0);
                }
                
                return _smsSystem; 
            }
        }
        
        public void SMSRegister()
        {
            //CompanyKey表示不需要短信增值服务
            if (_smsCompanyKey == "")
            {   
                _isNeedSMS = false;
                return;
            }
            //int result = _smsClient.registEx(_smsCompanyNumber, _smsCompanyKey, _smsCompanySerialpass);
            int result = EUCPComm.Register(_smsCompanyKey, _smsCompanySerialpass, "1", "1", "1", "1", "1", "1", "1", "1");
            string _Response = string.Empty;
            if (result == 1)
            {
                _isNeedSMS = true;
                _Response = "短信接口注册成功";
            }
            else if (result == 101)
                _Response = "网络故障";
            else if (result == 999)
                _Response = "调用频率过快";
            else if (result == -111)
                _Response = "企业注册失败";
            else if (result == -9001)
                _Response = "序列号格式错误";
            else if (result == -1104)
                _Response = "路由失败，请联系系统管理员";
            else if (result == -1100)
                _Response = "序列号错误，序列号不存在内存中，或尝试攻击的用户";
            else if (result == -101)
                _Response = "命令不被支持";
            else
                _Response = "其他故障值：" + result.ToString();
            if (result != 1)
            {
                LogSystem.LogSystem.WriteErrorLog(_Response, Constants.LogSystemType.ErrorLog, 0);
            }
            else
            {
                LogSystem.LogSystem.WriteOperationLog(_Response, Constants.OperationType.Login, 0);
                _isNeedSMS = true;
            }
        }

        public void SMSSendMessage(string message, string[] mobiles)
        {
            //不需要发短信服务，则直接返回
            if (!_isNeedSMS)
            {
                LogSystem.LogSystem.WriteErrorLog("短信接口注册没有成功！", Constants.LogSystemType.ErrorLog, 0);
                //return;
            }
            try
            {
                LogSystem.LogSystem.WriteOperationLog("准备发送：" + message, Constants.OperationType.Login, 0);
                //string[] mobiles1 = {"13910877801", "13683384231", "13651206167", "13683384231","18610080349","15911056595"};
                string cellPhone = string.Empty;
                int index = 0;
                foreach (string str in mobiles)
                {
                    if (index == 0)
                    {
                        cellPhone = str;
                    }
                    else
                    {
                        cellPhone = cellPhone + "," + str;
                    }
                    index++;
                }
                //int result = _smsClient.sendSMS(_smsCompanyNumber, _smsCompanyKey, null, mobiles1, "北京全企会计师事务所维护信息。[全企]", null, "GBK", 1);

                int result = EUCPComm.SendSMS(_smsCompanyKey, cellPhone, message, "1");
                string _Response = string.Empty;
                LogSystem.LogSystem.WriteOperationLog("发送内容：" + message + "发送号码：" + cellPhone + " 结果：" + result.ToString(), Constants.OperationType.Login, 0);
                if (result == 1)
                {
                    _Response = "发送成功";
                    LogSystem.LogSystem.WriteOperationLog(message + cellPhone, Constants.OperationType.Login, 0);
                }
                else if (result == 101)
                    _Response = "网络故障";
                else if (result == -117)
                    _Response = "发送短信失败";
                else if (result == -9016)
                    _Response = "发送短信包大小超出范围";
                else if (result == -9001)
                    _Response = "序列号格式错误";
                else if (result == 110)
                    _Response = "短信内容为空或超长";
                else if (result == -1)
                    _Response = "系统异常";
                else if (result == 109)
                    _Response = "部分手机号码不正确，已删除，其余手机号码被发送";
                else if (result == -9019)
                    _Response = "发送短信优先级格式错误";
                else if (result == -9017)
                    _Response = "发送短信内容格式错误";
                else
                    _Response = "其他故障值：" + result.ToString();
                if (result == 1)
                {
                    LogSystem.LogSystem.WriteOperationLog(message, Constants.OperationType.Login, 0);
                }
                else
                {
                    LogSystem.LogSystem.WriteErrorLog(_Response + ":" + message, Constants.LogSystemType.ErrorLog, 0);
                }
            }
            catch (Exception e)
            {
                LogSystem.LogSystem.WriteErrorLog(e.Message, Constants.LogSystemType.ErrorLog, 0);
            }
        }
    }
}