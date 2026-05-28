using System;
using System.Net;
using System.Windows.Browser;
using System.Xml;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Collections;
using System.Collections.Generic;

namespace SageLightApplication.Models
{
    public class DataConfigModel
    {
        #region 页面对应模块ID配置字段

        /// <summary>
        /// 页面对应模块ID信息
        /// </summary>
        private Dictionary<string, string> _moduleIDByPage;
        public Dictionary<string, string> ModuleIDByPage
        {
            get { return _moduleIDByPage; }
        }

        #endregion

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
        /// 财务类型
        /// </summary>
        private Dictionary<string, Int16> _invoiceType;

        public Dictionary<string, Int16> InvoiceType
        {
            get { return _invoiceType; }
            set { _invoiceType = value; }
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
        private Dictionary<string, List<int>> _roleDictionary;
        public Dictionary<string, List<int>> RoleDictionary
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

        private Dictionary<string, Int16> _contractAdminRole;
        public Dictionary<string, Int16> ContractAdminRole
        {
            get { return _contractAdminRole; }
            set { _contractAdminRole = value; }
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

        /// <summary>
        /// 项目状态字典信息
        /// </summary>
        private Dictionary<string, FlowStatus> _projectStatus;
        public Dictionary<string, FlowStatus> ProjectStatus
        {
            get { return _projectStatus; }
        }

        /// <summary>
        /// 待办服务信息跳转参数信息
        /// </summary>
        private Dictionary<string, string> _serverInfoList;
        public Dictionary<string, string> ServerInfoList
        {
            get { return _serverInfoList; }
        }
        /// <summary>
        /// 待办服务信息模块跳转信息
        /// </summary>
        private Dictionary<string, string> _serviceModuleList;
        public Dictionary<string, string> ServiceModuleList
        {
            get { return _serviceModuleList; }
        }

        private Dictionary<string, string> _projectNumberRule;

        public Dictionary<string, string> ProjectNumberRule
        {
            get { return _projectNumberRule; }
            set { _projectNumberRule = value; }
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

        private static readonly DataConfigModel _dataSingleton = new DataConfigModel();
        public static DataConfigModel Instance
        {
            get { return _dataSingleton; }
        }

        private DataConfigModel()
        {
            InitConfigData();
        }

        #region 初始化DataConfig数据
        private void InitConfigData()
        {
            WebClient client = new WebClient();
            client.DownloadStringAsync(new Uri(HtmlPage.Document.DocumentUri, "DataConfig.xml"));
            client.DownloadStringCompleted += new DownloadStringCompletedEventHandler(client_DownloadStringCompleted);
        }

        private void client_DownloadStringCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            XmlReader reader = XmlReader.Create(new StringReader(e.Result));
            XDocument document = XDocument.Load(reader);

            IEnumerable<XElement> elements = from x in document.Descendants("RightsConfig").Elements()
                                                    select x;
            foreach (XElement sxe in elements)
            {
                switch (sxe.Name.ToString())
                {
                    //用户角色数据
                    case "Roles":
                        this._roleDictionary = InitDictionaryInList(sxe.Elements());
                        break;
                    //用户状态数据
                    case "SuperRoles":
                        this._supperRole = initDictionary(sxe.Elements());
                        break;
                    case "ProjectChangeRoles":
                        this._projectChangeRoles = initDictionary(sxe.Elements());
                        break;
                    case "ContractAdminRoles":
                        this._contractAdminRole = initDictionary(sxe.Elements());
                        break;
                    //case "BalanceRoles":
                    //    this._balanceRole = initDictionary(xe.Elements());
                    //    break;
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
                    //财务管理数据
                    case "InvoiceType":
                        this._invoiceType = initDictionary(sxe.Elements());
                        break;
                    //客户状态数据
                    case "CustomerStatus":
                        this._customerStatus = initDictionary(sxe.Elements());
                        break;
                    //用户角色数据
                    case "Roles":
                        //this._roleDictionary = initDictionary(sxe.Elements());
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
                        break;
                    //项目状态数据
                    case "InvoiceFlowStatus":
                        this._invoiceStatus = initFlowDictionary(sxe.Elements());
                        break;
                    //流程选择方式状态数据
                    case "FlowNodeCirculationMethod":
                        this._flowNodeCirculationMethod = initDictionary(sxe.Elements());
                        break;
                    //路径跳转所需参数
                    case "ServerInfo":
                        this._serverInfoList = new Dictionary<string, string>();
                        foreach (XElement xec in sxe.Elements())
                        {
                            this._serverInfoList.Add(xec.Attribute("name").Value, xec.Attribute("value").Value);
                        }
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

            IEnumerable<XElement> moduleelements = from x in document.Descendants("PageConfig").Elements()
                                                select x;
            this._moduleIDByPage = new Dictionary<string, string>();
            foreach (XElement xe in moduleelements)
            {
                this._moduleIDByPage.Add(xe.Attribute("name").Value, xe.Attribute("value").Value);
            }
            InitializeData();
        }

        //初始化普通数据,config有联系，此初始化需要放在config读取之后
        private void InitializeData()
        {
            CommonDataModel.Instance.InitUsers();
            CommonDataModel.Instance.InitInstitutionData();
            CommonDataModel.Instance.InitRegionData();
            //todo: 合同数据量大需要优化，不能初始化

            CommonDataModel.Instance.InitOrganizationData();
            CommonDataModel.Instance.InitSysRole();
            CommonDataModel.Instance.InitSaleUser();
            CommonDataModel.Instance.InitAssistantUser();
            CommonDataModel.Instance.InitPMUser();
            //todo:大数据量需要修改
            CommonDataModel.Instance.InitRealPayableData();
            CommonDataModel.Instance.InitContractAdmin();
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

        private Dictionary<string, List<int>> InitDictionaryInList(IEnumerable<XElement> ie)
        {
            Dictionary<string, List<int>> dic = new Dictionary<string, List<int>>();
            foreach (XElement xe in ie)
            {
                string[] idStr = xe.Attribute("value").Value.Split(',');
                List<int> idList = new List<int>();
                foreach (string str in idStr)
                {
                    idList.Add(int.Parse(str));
                }
                dic.Add(xe.Attribute("name").Value, idList);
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
                status.DatabaseValue = int.Parse(xe.Attribute("value").Value);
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
        public int DatabaseValue { get; set; }
        public bool CanModify { get; set; }
    }
}
