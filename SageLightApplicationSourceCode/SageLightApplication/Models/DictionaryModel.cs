using System;
using System.Collections.Generic;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Views;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Collections.ObjectModel;

namespace SageLightApplication.Models
{
    public class DictionaryModel
    {
        private SystemDomainContext _sdc = new SystemDomainContext();        
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        #region 系统数据字典属性（Sys_Dictionary）

        /// <summary>
        /// 系统数据字典：所有字典表
        /// </summary>
        private List<Sys_Dictionary> _allSys_Dictionary = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> AllSys_Dictionary
        {
            get { return _allSys_Dictionary; }
        }

        /// <summary>
        /// 系统数据字典：合同状态
        /// </summary>
        private List<Sys_Dictionary> _contractStatus = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> ContractStatus
        {
            get { return _contractStatus; }
        }

        /// <summary>
        /// 系统数据字典：客户组织形式
        /// </summary>
        private List<Sys_Dictionary> _customerOrganizations = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> CustomerOrganizations
        {
            get { return _customerOrganizations; }
        }

        /// <summary>
        /// 系统数据字典：客户服务类型
        /// </summary>
        private List<Sys_Dictionary> _customerType = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> CustomerType
        {
            get { return _customerType; }
        }

        /// <summary>
        /// 系统数据字典：客户服务类型
        /// </summary>
        private List<Sys_Dictionary> _customerCategory = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> CustomerCategory
        {
            get { return _customerCategory; }
        }

        /// <summary>
        /// 系统数据字典：客户服务类型ForSearch
        /// </summary>
        private List<Sys_Dictionary> _customerCategoryForSearch = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> CustomerCategoryForSearch
        {
            get { return _customerCategoryForSearch; }
        }

        /// <summary>
        /// 系统数据字典：客户信誉
        /// </summary>
        private List<Sys_Dictionary> _customerCredit = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> CustomerCredit
        {
            get { return _customerCredit; }
        }

        /// <summary>
        /// 系统数据字典：客户所属行业
        /// </summary>
        private List<Sys_Dictionary> _customerIndustrys = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> CustomerIndustrys
        {
            get { return _customerIndustrys; }
        }

        /// <summary>
        /// 系统数据字典：客户状态
        /// </summary>
        private List<Sys_Dictionary> _customerStates = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> CustomerStates
        {
            get { return _customerStates; }
        }

        /// <summary>
        /// 系统数据字典：渠道状态
        /// </summary>
        private List<Sys_Dictionary> _channelStatus = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> ChannelStatus
        {
            get { return _channelStatus; }
        }

        /// <summary>
        /// 系统数据字典：渠道组织形式
        /// </summary>
        private List<Sys_Dictionary> _channelOrganizationType = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> ChannelOrganizationType
        {
            get { return _channelOrganizationType; }
        }

        /// <summary>
        /// 系统数据字典：渠道来源
        /// </summary>
        private List<Sys_Dictionary> _channelSource = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> ChannelSource
        {
            get { return _channelSource; }
        }

        /// <summary>
        /// 系统数据字典：用户状态
        /// </summary>
        private List<Sys_Dictionary> _userStatus = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> UserStatus
        {
            get { return _userStatus; }
        }

        /// <summary>
        /// 系统数据字典：用户资质
        /// </summary>
        private List<Sys_Dictionary> _userQualification = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> UserQualification
        {
            get { return _userQualification; }
        }

        /// <summary>
        /// 组织类型
        /// </summary>
        private List<Sys_Dictionary> _organizationType = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> OrganizationType
        {
            get { return _organizationType; }
            set { _organizationType = value; }
        }

        /// <summary>
        /// 角色分类
        /// </summary>
        private List<Sys_Dictionary> _roleCategory = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> RoleCategory
        {
            get { return _roleCategory; }
            set { _roleCategory = value; }
        }

        /// <summary>
        /// 流转规则
        /// </summary>
        private List<Sys_Dictionary> _circulationRule = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> CirculationRule
        {
            get { return _circulationRule; }
            set { _circulationRule = value; }
        }

        /// <summary>
        /// 流转方式
        /// </summary>
        private List<Sys_Dictionary> _circulationMethod = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> CirculationMethod
        {
            get { return _circulationMethod; }
            set { _circulationMethod = value; }
        }

        /// <summary>
        /// 用户意见
        /// </summary>
        private List<Sys_Dictionary> _userOpinion = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> UserOpinion
        {
            get { return _userOpinion; }
            set { _userOpinion = value; }
        }

        /// <summary>
        /// 教育程度
        /// </summary>
        private List<Sys_Dictionary> _userEducation = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> UserEducation
        {
            get { return _userEducation; }
            set { _userEducation = value; }
        }

        /// <summary>
        /// 最高学历
        /// </summary>
        private List<Sys_Dictionary> _userTopDegree = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> UserTopDegree
        {
            get { return _userTopDegree; }
            set { _userTopDegree = value; }
        }

        /// <summary>
        /// 专业
        /// </summary>
        private List<Sys_Dictionary> _userProfessional = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> UserProfessional
        {
            get { return _userProfessional; }
            set { _userProfessional = value; }
        }

        /// <summary>
        /// 级别
        /// </summary>
        private List<Sys_Dictionary> _userLevel = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> UserLevel
        {
            get { return _userLevel; }
            set { _userLevel = value; }
        }

        /// <summary>
        /// 支付方式，银行存款，现金，结算
        /// </summary>
        private List<Sys_Dictionary> _paymentType = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> PaymentType
        {
            get { return _paymentType; }
            set { _paymentType = value; }
        }

        /// <summary>
        /// 发票状态：申请，审批，审批完成，终止
        /// </summary>
        private List<Sys_Dictionary> _invoiceState = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> InvoiceState
        {
            get { return _invoiceState; }
            set { _invoiceState = value; }
        }
        /// <summary>
        /// 支付类型：油费，餐费，住宿费
        /// </summary>
        private List<Sys_Dictionary> _hasPayableType = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> HasPayableType
        {
            get { return _hasPayableType; }
            set { _hasPayableType = value; }
        }

        /// <summary>
        /// 支付对象类型：用户、渠道、客户
        /// </summary>
        private List<Sys_Dictionary> _hasPayableTargetType = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> HasPayableTargetType
        {
            get { return _hasPayableTargetType; }
            set { _hasPayableTargetType = value; }
        }

        /// <summary>
        /// 收款方式，银行存款，现金，结算
        /// </summary>
        private List<Sys_Dictionary> _revicedType = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> RevicedType
        {
            get { return _revicedType; }
            set { _revicedType = value; }
        }
        /// <summary>
        /// 发票类型
        /// </summary>
        private List<Sys_Dictionary> _invoiceType = new List<Sys_Dictionary>();
        public List<Sys_Dictionary> InvoiceType
        {
            get { return _invoiceType; }
            set { _invoiceType = value; }
        }
        #endregion
        #region 文件数据字典属性（Sys_FileDictionary）
        /// <summary>
        /// 文件数据字典：服务体系第一级数据
        /// </summary>
        private List<Sys_FileDictionary> _serviceSystemLevel1 = new List<Sys_FileDictionary>();
        public List<Sys_FileDictionary> ServiceSystemLevel1
        {
            get { return _serviceSystemLevel1; }
            set { _serviceSystemLevel1 = value; }
        }

        /// <summary>
        /// 文件数据字典：服务体系第二级数据
        /// </summary>
        private List<Sys_FileDictionary> _serviceSystemLevel2 = new List<Sys_FileDictionary>();
        public List<Sys_FileDictionary> ServiceSystemLevel2
        {
            get { return _serviceSystemLevel2; }
            set { _serviceSystemLevel2 = value; }
        }

        /// <summary>
        /// 文件数据字典：服务体系第三级数据
        /// </summary>
        private ObservableCollection<Sys_FileDictionary> _serviceSystemLevel3 = new ObservableCollection<Sys_FileDictionary>();
        public ObservableCollection<Sys_FileDictionary> ServiceSystemLevel3
        {
            get { return _serviceSystemLevel3; }
            set { _serviceSystemLevel3 = value; }
        }
        #endregion
        #region 项目数据字典属性（Sys_ProjectDictionary）
        /// <summary>
        /// 项目状态
        /// </summary>
        private List<Sys_ProjectDictionary> _projectStatus = new List<Sys_ProjectDictionary>();
        public List<Sys_ProjectDictionary> ProjectStatus
        {
            get { return _projectStatus; }
            set { _projectStatus = value; }
        }

        /// <summary>
        /// 报告领取方式
        /// </summary>
        private List<Sys_ProjectDictionary> _reportTakenType = new List<Sys_ProjectDictionary>();
        public List<Sys_ProjectDictionary> ReportTakenType
        {
            get { return _reportTakenType; }
            set { _reportTakenType = value; }
        }

        /// <summary>
        /// 报告类型
        /// </summary>
        private List<Sys_ProjectDictionary> _reportType = new List<Sys_ProjectDictionary>();
        public List<Sys_ProjectDictionary> ReportType
        {
            get { return _reportType; }
            set { _reportType = value; }
        }

        /// <summary>
        /// 工作方式
        /// </summary>
        private List<Sys_ProjectDictionary> _workingMode = new List<Sys_ProjectDictionary>();
        public List<Sys_ProjectDictionary> WorkingMode
        {
            get { return _workingMode; }
            set { _workingMode = value; }
        }
        #endregion
        #region 系统模块数据属性(Sys_Module)
        /// <summary>
        /// 系统模块
        /// </summary>
        private List<Sys_Module> _systemModule = new List<Sys_Module>();
        public List<Sys_Module> SystemModule
        {
            get { return _systemModule; }
            set { _systemModule = value; }
        }
        #endregion
        #region 职位数据字典表(Sys_Position)
        /// <summary>
        /// 职位
        /// </summary>
        private List<Sys_Position> _position = new List<Sys_Position>();
        public List<Sys_Position> Position
        {
            get { return _position; }
            set { _position = value; }
        }
        #endregion

        private static readonly DictionaryModel _dicSingleton = new DictionaryModel();
        public static DictionaryModel Instance
        {
            get { return _dicSingleton; }
        }

        private DictionaryModel()
        {
            try
            {
                //初始化系统数据字典信息
                InitSystemDictionary();
                //初始化文件数据字典信息
                InitFileDictionary();
                //初始化项目数据字典信息
                InitProjectDictionary();
                //初始化系统模块数据
                InitSystemModule();
                //初始化职位数据字典
                InitSystemPosition();
                //初始化职位数据字典
                InitSystemPosition();
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }        

        #region 初始化系统字典数据
        private void InitSystemDictionary()
        {            
            //设置系统字典表缺省选项
            //Sys_Dictionary defaultItem = new Sys_Dictionary { DictionaryID = 0, Name = OtherStrings.Dictionary_DefaultItem };
            //this._customerOrganizations.Add(defaultItem);
            //this._customerIndustrys.Add(defaultItem);
            //this._customerCredit.Add(defaultItem);
            //this._customerType.Add(defaultItem);
            //this._customerStates.Add(defaultItem);
            //this._userStatus.Add(defaultItem);
            //this._userQualification.Add(defaultItem);
            //this._organizationType.Add(defaultItem);
            //this._roleCategory.Add(defaultItem);
            //this._circulationMethod.Add(defaultItem);
            //this._circulationRule.Add(defaultItem);
            //this._allSys_Dictionary.Add(defaultItem);
            //this._channelOrganizationType.Add(defaultItem);
            //this._channelSource.Add(defaultItem);
            //this._channelStatus.Add(defaultItem);

            //设置数据内容
            LoadOperation<Sys_Dictionary> lo = this._sdc.Load(this._sdc.GetSystemDictionaryQuery());
            lo.Completed += (s, e) =>
            {
                IList<Sys_Dictionary> items = new List<Sys_Dictionary>(((LoadOperation<Sys_Dictionary>)s).Entities);
                foreach (Sys_Dictionary item in items)
                {
                    _allSys_Dictionary.Add(item);
                    switch (item.TableName)
                    {
                        case "Contract_BaseInfo":
                            if (item.Type.Equals("Status"))
                            {
                                _contractStatus.Add(item);
                                break;
                            }
                            else
                                break;

                        case "Cust_Organization":
                            if (item.Type.Equals("OrganizationalType"))
                            {
                                _customerOrganizations.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("Industry"))
                            {
                                _customerIndustrys.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("Status"))
                            {
                                _customerStates.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("CustomerType"))
                            {
                                _customerType.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("CustomerCategory"))
                            {
                                _customerCategoryForSearch.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("Credit"))
                            {
                                _customerCredit.Add(item);
                                break;
                            }
                            else
                                break;

                        case "Cust_Channel":
                            if (item.Type.Equals("OrganizationalType"))
                            {
                                _channelOrganizationType.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("Status"))
                            {
                                _channelStatus.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("CustomerSource"))
                            {
                                _channelSource.Add(item);
                                break;
                            }
                            else
                                break;

                        case "Sys_User":
                            if (item.Type.Equals("Status"))
                            {
                                _userStatus.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("Certification"))
                            {
                                _userQualification.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("TopDegree"))
                            {
                                _userTopDegree.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("Education"))
                            {
                                _userEducation.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("ProfessionalTitle"))
                            {
                                _userProfessional.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("Level"))
                            {
                                _userLevel.Add(item);
                                break;
                            }
                            else
                                break;
                        case "Sys_Organization":
                            if (item.Type.Equals("Type"))
                            {
                                _organizationType.Add(item);
                                break;
                            }
                            else break;
                        case "Sys_Role":
                            if (item.Type.Equals("Category"))
                            {
                                _roleCategory.Add(item);
                                break;
                            }
                            else break;
                        case "Flow_Node":
                            if (item.Type.Equals("CirculationRule"))
                            {
                                _circulationRule.Add(item);
                                break;
                            }
                            else if (item.Type.Equals("CirculationMethod"))
                            {
                                _circulationMethod.Add(item);
                                break;
                            }
                            else break;
                        case "Flow_Opinion":
                            if (item.Type.Equals("Opinion"))
                            {
                                _userOpinion.Add(item);
                                break;
                            }
                            else break;
                        case "Fina_RealCollection":
                            if (item.Type.Equals("RealCollectionType"))
                            {
                                _paymentType.Add(item);
                                break;
                            }
                            else break;
                        case"Fina_HasPayableType":
                            if (item.Type.Equals("HasPayableType"))
                            {
                                _hasPayableType.Add(item);
                                break;
                            }
                            else break;
                        case "Fina_HasPayableTargetType":
                            if (item.Type.Equals("HasPayableTargetType"))
                            {
                                _hasPayableTargetType.Add(item);
                                break;
                            }
                            else break;
                        case "Fina_RevicedType":
                            if (item.Type.Equals("RevicedType"))
                            {
                                _revicedType.Add(item);
                                break;
                            }
                            else break;
                        case "Fina_InvoiceState":
                            if (item.Type.Equals("Fina_Invoice"))
                            {
                                _invoiceState.Add(item);
                                break;
                            }
                            else break;
                        case "Fina_Invoice":
                            if (item.Type.Equals("InvoiceType"))
                            {
                                _invoiceType.Add(item);
                                break;
                            }
                            else break;
                    }
                }
            };            
        }
        #endregion        

        #region 初始化文件数据字典信息
        private void InitFileDictionary()
        {
           LoadOperation<Sys_FileDictionary> lo = this._sdc.Load(this._sdc.GetFileDictionaryQuery("ServiceSystem",3,true));
            lo.Completed += (s, e) =>
           {
               IList<Sys_FileDictionary> items = new List<Sys_FileDictionary>(((LoadOperation<Sys_FileDictionary>)s).Entities);
               foreach (Sys_FileDictionary item in items)
               {
                   switch (item.Level)
                   {
                       case 1: _serviceSystemLevel1.Add(item);
                           break;
                       case 2: _serviceSystemLevel2.Add(item);
                           break;
                       case 3: _serviceSystemLevel3.Add(item);
                           break; 
                   }
               }
           };
        }
        #endregion

        #region 初始化项目字典信息
        private void InitProjectDictionary()
        {
            //设置项目字典表缺省选项
           LoadOperation<Sys_ProjectDictionary> lo = _pdc.Load(_pdc.GetSys_ProjectDictionaryQuery());
            lo.Completed += (s, e) =>
            {
                IList<Sys_ProjectDictionary> items = new List<Sys_ProjectDictionary>(((LoadOperation<Sys_ProjectDictionary>)s).Entities);
                foreach (Sys_ProjectDictionary item in items)
                {
                    switch (item.ProjectDictionary)
                    {
                        case "Status":
                            _projectStatus.Add(item);
                            break;
                        case "ReportType":
                            _reportType.Add(item);
                            break;
                        case "TakenType":
                            _reportTakenType.Add(item);
                            break;
                        case "WorkingMode":
                            _workingMode.Add(item);
                            break;
                    }
                }
            };
        }
        #endregion               
        
        #region 初始化系统模块数据
        private void InitSystemModule()
        {             
            LoadOperation<Sys_Module> lo = this._sdc.Load(this._sdc.GetSys_ModuleQuery());
            lo.Completed += (s, e) =>
            {
                _systemModule = new List<Sys_Module>(((LoadOperation<Sys_Module>)s).Entities);
            };
        }
        #endregion

        #region 初始化职位数据
        private void InitSystemPosition()
        {
            LoadOperation<Sys_Position> lo = this._sdc.Load(this._sdc.GetSys_PositionQuery());
            lo.Completed += (s, e) =>
            {
                _position = new List<Sys_Position>(((LoadOperation<Sys_Position>)s).Entities);
            };
        }
        #endregion
    }
}
