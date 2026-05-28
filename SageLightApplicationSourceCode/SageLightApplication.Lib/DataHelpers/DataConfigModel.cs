using System;
using System.Net;
using System.Xml;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Collections;
using System.Collections.Generic;

namespace SageLightApplication.Lib.Helper
{
    public class DataXMLConfigModel
    {
        #region 流程信息配置字段

        /// <summary>
        /// 流程节点选择方式字典信息
        /// </summary>
        private Dictionary<string, Int16> _flowNodeCirculationMethod;
        public Dictionary<string, Int16> FlowNodeCirculationMethod
        {
            get { return _flowNodeCirculationMethod; }
        }

        #endregion

        #region 合同信息配置字段

        /// <summary>
        /// 合同状态字典信息
        /// </summary>
        private Dictionary<string, Int16> _contractStatus;
        public Dictionary<string, Int16> ContractStatus
        {
            get { return _contractStatus; }
        }

        #endregion

        #region 发票信息配置字段
        /// <summary>
        /// 发票状态字典信息
        /// </summary> 
        private Dictionary<string, FlowStatus> _invoiceStatus;
        public Dictionary<string, FlowStatus> InvoiceStatus
        {
            get { return _invoiceStatus; }
        }

        #endregion

        #region 客户信息配置字段

        /// <summary>
        /// 客户类型
        /// </summary>
        private Dictionary<string, Int16> _customerType;
        public Dictionary<string, Int16> CustomerType
        {
            get { return _customerType; }
        }

        /// <summary>
        /// 客户状态字典信息
        /// </summary>
        private Dictionary<string, Int16> _customerStatus;
        public Dictionary<string, Int16> CustomerStatus
        {
            get { return _customerStatus; }
        }

        #endregion

        #region 用户相关配置字段
        /// <summary>
        /// 角色字典信息
        /// </summary>
        private Dictionary<string, Int16> _roleDictionary;
        public Dictionary<string, Int16> RoleDictionary
        {
            get { return _roleDictionary; }
        }
       
        /// <summary>
        /// 用户资质字典信息
        /// </summary>
        private Dictionary<string, Int16> _qualifications;
        public Dictionary<string, Int16> Qualifications
        {
            get { return _qualifications; }
        }

        /// <summary>
        /// 用户状态字典信息
        /// </summary>
        private Dictionary<string, Int16> _userStatus;
        public Dictionary<string, Int16> UserStatus
        {
            get { return _userStatus; }
        }

        private Dictionary<string, Int16> _supperRole;
        public Dictionary<string, Int16> SupperRole
        {
            get { return _supperRole; }
            set { _supperRole = value; }
        }
       //结算角色
        private Dictionary<string, Int16> _balanceRole;
        public Dictionary<string, Int16> BalanceRole
        {
            get { return _balanceRole; }
            set { _balanceRole = value; }
        }
        //项目修改角色编号
        private Dictionary<string, Int16> _projectChangeRoles;

        public Dictionary<string, Int16> ProjectChangeRoles
        {
            get { return _projectChangeRoles; }
            set { _projectChangeRoles = value; }
        }
        #endregion

        #region 项目相关配置字段

        /// <summary>
        /// 项目信息模块ID
        /// </summary>
        private Dictionary<string, string> _projectListModuleID;
        public Dictionary<string, string> ProjectListModuleID
        {
            get { return _projectListModuleID; }
        }

        private Dictionary<string, string> _projectNumberRule;

        public Dictionary<string, string> ProjectNumberRule
        {
            get { return _projectNumberRule; }
            set { _projectNumberRule = value; }
        }

        /// <summary>
        /// 项目状态字典信息
        /// </summary>
        private Dictionary<string, FlowStatus> _projectStatus;
        public Dictionary<string, FlowStatus> ProjectStatus
        {
            get { return _projectStatus; }
        }

        /// <summary>
        /// 待办服务信息模块跳转信息
        /// </summary>
        private Dictionary<string, string> _serviceModuleList;
        public Dictionary<string, string> ServiceModuleList
        {
            get { return _serviceModuleList; }
        }

        /// <summary>
        /// 支付对象类型信息
        /// </summary>
        private Dictionary<string, string> _targetTypeList;
        public Dictionary<string, string> TargetTypeList
        {
            get { return _targetTypeList; }
        }
        #endregion
        private static readonly DataXMLConfigModel _dataSingleton = new DataXMLConfigModel();
        public static DataXMLConfigModel DataSingleton;
        public static DataXMLConfigModel Instance
        {
            get { return _dataSingleton; }
        }

        private DataXMLConfigModel()
        {
            InitConfigData();
        }

        public DataXMLConfigModel(string path)
        {
            InitConfigData(path);
        }

        #region 初始化DataConfig数据
        private void InitConfigData()
        {
            //WebClient client = new WebClient();
            //client.DownloadStringAsync(new Uri(HtmlPage.Document.DocumentUri, "DataConfig.xml"));
            //client.DownloadStringCompleted += new DownloadStringCompletedEventHandler(client_DownloadStringCompleted);
        }

        private void InitConfigData(string path)
        {
            ReadXmlConfig(null, null, true, path);
        }

        private void client_DownloadStringCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            ReadXmlConfig(sender, e, false, string.Empty);
        }

        private void ReadXmlConfig(object sender, DownloadStringCompletedEventArgs e, bool isServer, string path)
        {
            XmlReader reader = null;
            if (isServer)
            {
                reader = XmlReader.Create(path);
            }
            else
                reader = XmlReader.Create(new StringReader(e.Result));
            XDocument document = XDocument.Load(reader);
            IEnumerable<XElement> elements = from x in document.Descendants("RightsConfig").Elements()
                                             select x;
            foreach (XElement sxe in elements)
            {
                switch (sxe.Name.ToString())
                {
                    //用户角色数据
                    case "Roles":
                        this._roleDictionary = initDictionary(sxe.Elements());
                        break;
                    //用户状态数据
                    case "SuperRoles":
                        this._supperRole = initDictionary(sxe.Elements());
                        break;
                    case "BalanceRoles":
                        this._balanceRole = initDictionary(sxe.Elements());
                        break;
                    case "ProjectChangeRoles":
                        this._projectChangeRoles = initDictionary(sxe.Elements());
                        break;
                }
            }

            IEnumerable<XElement> dicelements = from x in document.Descendants("DictionaryConfig").Elements()
                                                select x;
            foreach (XElement sxe in dicelements)
            {
                switch (sxe.Name.ToString())
                {
                    //合同状态数据
                    case "ContractStatus":
                        this._contractStatus = initDictionary(sxe.Elements());
                        break;
                    //客户类型数据
                    case "CustomerType":
                        this._customerType = initDictionary(sxe.Elements());
                        break;
                    //客户状态数据
                    case "CustomerStatus":
                        this._customerStatus = initDictionary(sxe.Elements());
                        break;
                    //用户角色数据
                    case "Roles":
                        this._roleDictionary = initDictionary(sxe.Elements());
                        break;
                    //用户资质数据
                    case "Qualifications":
                        this._qualifications = initDictionary(sxe.Elements());
                        break;
                    //用户状态数据
                    case "UserStatus":
                        this._userStatus = initDictionary(sxe.Elements());
                        break;
                    //项目状态数据
                    case "FlowStatus":
                        this._projectStatus = initFlowDictionary(sxe.Elements());
                        this._invoiceStatus = initFlowDictionary(sxe.Elements());
                        break;
                    //流程选择方式状态数据
                    case "FlowNodeCirculationMethod":
                        this._flowNodeCirculationMethod = initDictionary(sxe.Elements());
                        break;
                    //路径跳转模块信息
                    case "ServiceModuleType":
                        this._serviceModuleList = new Dictionary<string, string>();
                        foreach (XElement xec in sxe.Elements())
                        {
                            this._serviceModuleList.Add(xec.Attribute("name").Value, xec.Attribute("value").Value);
                        }
                        break;
                    //支付对象类型信息
                    case "PayableTarget":
                        this._targetTypeList = new Dictionary<string, string>();
                        foreach (XElement xec in sxe.Elements())
                        {
                            this._targetTypeList.Add(xec.Attribute("name").Value, xec.Attribute("value").Value);
                        }
                        break;
                }
            }
        }

        //初始化数据字典
        private Dictionary<string, short> initDictionary(IEnumerable<XElement> ie)
        {
            Dictionary<string, short> dic = new Dictionary<string, short>();            
            foreach (XElement xe in ie)
            {
                dic.Add(xe.Attribute("name").Value, Int16.Parse(xe.Attribute("value").Value));
            }

            return dic;
        }

        //初始化流程字典
        private Dictionary<string, FlowStatus> initFlowDictionary(IEnumerable<XElement> ie)
        {
            Dictionary<string, FlowStatus> dic = new Dictionary<string, FlowStatus>();
            foreach (XElement xe in ie)
            {
                FlowStatus status = new FlowStatus();
                status.DatabaseValue = Int16.Parse(xe.Attribute("value").Value);
                if (xe.Attribute("Modify").ToString() == "True")
                {
                    status.CanModify = true;
                }
                else if (xe.Attribute("Modify").ToString() == "False")
                {
                    status.CanModify = false;
                }
                dic.Add(xe.Attribute("name").Value, status);
            }

            return dic;
        }

        #endregion
    }

    public class FlowStatus
    {
        public Int16 DatabaseValue { get; set; }
        public bool CanModify { get; set; }
    }
}
