using System;
using System.Linq;
using System.Collections.Generic;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Views;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Collections.ObjectModel;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Models
{
    public class CommonDataModel
    {
        private SystemDomainContext _sdc = new SystemDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private FinanceDomainContext _fdc = new FinanceDomainContext();
        private FlowDomainContext _flowContext = new FlowDomainContext();
        #region 人员相关信息
        /// <summary>
        ///  业务人员
        /// </summary>
        private ObservableCollection<Sys_User> _salesUser;
        public ObservableCollection<Sys_User> SalesUser
        {
            get
            {
                if (_salesUser == null || _salesUserForSearch == null)
                {
                    _salesUser = new ObservableCollection<Sys_User>();
                    _salesUserForSearch = new ObservableCollection<Sys_User>();
                    InitSaleUser();
                }
                return _salesUser;
            }
        }

        private ObservableCollection<Sys_User> _salesUserForSearch;
        public ObservableCollection<Sys_User> SalesUserForSearch
        {
            get { return _salesUserForSearch; }
            set { _salesUserForSearch = value; }
        }
        /// <summary>
        /// 项目经理
        /// </summary>
        private ObservableCollection<Sys_User> _pmUser;
        public ObservableCollection<Sys_User> PmUser
        {
            get
            {
                if (_pmUser == null)
                {
                    _pmUser = new ObservableCollection<Sys_User>();
                    InitPMUser();
                }
                return _pmUser;
            }
        }

        /// <summary>
        ///  项目助理
        /// </summary>
        private ObservableCollection<Sys_User> _assistantUser;
        public ObservableCollection<Sys_User> AssistantUser
        {
            get
            {
                if (_assistantUser == null)
                {
                    _assistantUser = new ObservableCollection<Sys_User>();
                    InitAssistantUser();
                }
                return _assistantUser;
            }
        }
        private ObservableCollection<Sys_User> _accounting;
        /// <summary>
        /// 会计
        /// </summary>
        public ObservableCollection<Sys_User> Accounting
        {
            get 
            {
                if (_accounting == null)
                {
                    _accounting = new ObservableCollection<Sys_User>();
                    InitAccounting();
                }
                return _accounting;
            }
        }
        private ObservableCollection<Sys_User> _cashier;
        /// <summary>
        /// 出纳
        /// </summary>
        public ObservableCollection<Sys_User> Cashier
        {
            get
            {
                if (_cashier == null)
                {
                    _cashier = new ObservableCollection<Sys_User>();
                    InitCashier();
                }
                return _cashier;
            }
        }
        /// <summary>
        /// 所有用户
        /// </summary>
        private ObservableCollection<Sys_User> _allUser;
        public ObservableCollection<Sys_User> AllUser
        {
            get
            {
                if (_allUser == null)
                {
                    _allUser = new ObservableCollection<Sys_User>();
                    InitUsers();
                }
                return _allUser;
            }
        }

        /// <summary>
        /// 活跃用户
        /// </summary>
        private ObservableCollection<Sys_User> _activeUser;
        public ObservableCollection<Sys_User> ActiveUser
        {
            get
            {
                if (_activeUser == null)
                {
                    _activeUser = new ObservableCollection<Sys_User>();
                    InitUsers();
                }
                return _activeUser;
            }
        }
        /// <summary>
        /// 开票人员
        /// </summary>
        private ObservableCollection<Sys_User> _invoicingUser;
        public ObservableCollection<Sys_User> InvoicingUser
        {
            get {
                if (_invoicingUser == null)
                {
                    _invoicingUser = new ObservableCollection<Sys_User>();
                }
                foreach (Sys_User user in ActiveUser.Where(it => it.LoginName != "admin"))
                {
                    _invoicingUser.Add(user);
                }
                return _invoicingUser; }

        }
        //注册会计师
        private ObservableCollection<Sys_User> _cpaUser;
        public ObservableCollection<Sys_User> CpaUser
        {
            get
            {
                if (_cpaUser == null)
                {
                    _cpaUser = new ObservableCollection<Sys_User>();
                    InitUsers();
                }
                return _cpaUser;
            }
        }

        //注册税务师
        private ObservableCollection<Sys_User> _ctaUser;
        public ObservableCollection<Sys_User> CtaUser
        {
            get
            {
                if (_ctaUser == null)
                {
                    _ctaUser = new ObservableCollection<Sys_User>();
                    InitUsers();
                }
                return _ctaUser;
            }
        }
        //角色
        private ObservableCollection<Sys_Role> _sysRole;
        public ObservableCollection<Sys_Role> SysRole
        {
            get
            {
                if (_sysRole == null)
                {
                    _sysRole = new ObservableCollection<Sys_Role>();
                    InitSysRole();
                }
                return _sysRole;
            }
        }

        //超级管理员
        private ObservableCollection<Sys_User> _supperUser;
        public ObservableCollection<Sys_User> SupperUser
        {
            get { return _supperUser; }
            set { _supperUser = value; }
        }
        private ObservableCollection<Sys_User> _contractAdmin;
        /// <summary>
        /// 合同管理员
        /// </summary>
        public ObservableCollection<Sys_User> ContractAdmin
        {
            get { return _contractAdmin; }
            set { _contractAdmin = value; }
        }
        #endregion
        #region 组织机构相关信息
        /// <summary>
        /// 机构信息
        /// </summary>
        private ObservableCollection<Sys_Institution> _institution;
        public ObservableCollection<Sys_Institution> Institution
        {
            get
            {

                if (_institution == null)
                {
                    _institution = new ObservableCollection<Sys_Institution>();
                    _institutionForSearch = new ObservableCollection<Sys_Institution>();
                    InitInstitutionData();
                }
                return _institution;
            }
        }

        /// <summary>
        /// 机构信息+不限
        /// </summary>
        private ObservableCollection<Sys_Institution> _institutionForSearch;
        public ObservableCollection<Sys_Institution> InstitutionForSearch
        {
            get
            {

                if (_institutionForSearch == null)
                {
                    _institution = new ObservableCollection<Sys_Institution>();
                    _institutionForSearch = new ObservableCollection<Sys_Institution>();
                    InitInstitutionData();
                }
                return _institutionForSearch;
            }
        }
        #endregion
        #region 实付相关信息
        /// <summary>
        /// 实付信息
        /// </summary>      
        private ObservableCollection<Fina_RealPayable> _realPayable;
        public ObservableCollection<Fina_RealPayable> RrealPayable
        {
            get
            {

                if (_realPayable == null)
                {

                    InitRealPayableData();
                }
                return _realPayable;
            }
        }
        #endregion
        #region 流程节点相关信息
        /// <summary>
        /// 实付信息
        /// </summary>      
        private ObservableCollection<Flow_Node> _flowInfoNode;
        public ObservableCollection<Flow_Node> FlowInfoNode
        {
            get
            {

                if (_flowInfoNode == null)
                {

                    InitFlowInfoData();
                }
                return _flowInfoNode;
            }
        }
        #endregion
        #region 项目相关信息
        /// <summary>
        /// 年度
        /// </summary>
        private ObservableCollection<AnnualInfo> _annualCmb;
        public ObservableCollection<AnnualInfo> AnnualCmb
        {
            get
            {
                if (_annualCmb == null)
                {
                    _annualCmb = new ObservableCollection<AnnualInfo>();
                    int currentYear = DateTime.Today.Year;
                    for (int i = currentYear - 8; i <= currentYear + 1; i++)
                    {
                        AnnualInfo AI = new AnnualInfo();
                        AI.Name = i+" 年度";
                        AI.ID = i.ToString();
                        _annualCmb.Add(AI);
                    }
                }
                return _annualCmb;
            }
        }
        /// <summary>
        /// 年度
        /// </summary>
        private ObservableCollection<string> _annual;
        public ObservableCollection<string> Annual
        {
            get
            {
                if (_annual == null)
                {
                    _annual = new ObservableCollection<string>();
                    int currentYear = DateTime.Today.Year;
                    for (int i = currentYear - 8; i <= currentYear + 1; i++)
                    {
                        _annual.Add(i.ToString());
                    }
                }
                return _annual;
            }
        }
        /// <summary>
        /// 地域信息
        /// </summary>
        private ObservableCollection<Sys_ReferenceNumber> _region;
        public ObservableCollection<Sys_ReferenceNumber> Region
        {
            get
            {
                if (_region == null)
                {
                    _region = new ObservableCollection<Sys_ReferenceNumber>();
                    InitRegionData();
                }
                return _region;
            }
        }

        private ObservableCollection<Sys_Organization> _organization;
        public ObservableCollection<Sys_Organization> Organization
        {
            get
            {
                if (_organization == null)
                {
                    _organization = new ObservableCollection<Sys_Organization>();
                    InitOrganizationData();
                }
                return _organization;
            }
        }

        private ObservableCollection<Fina_Invoice> _invoice;

        public ObservableCollection<Fina_Invoice> Invoice
        {
            get { return _invoice; }
            set { _invoice = value; }
        }

        private ObservableCollection<spGetFina_RealCollection_Result> _realCollection;

        public ObservableCollection<spGetFina_RealCollection_Result> RealCollection
        {
            get { return _realCollection; }
            set { _realCollection = value; }
        }

        /// <summary>
        /// 节点对象
        /// </summary>
        private ObservableCollection<Flow_Node> _flowNode;
        public ObservableCollection<Flow_Node> FlowNode
        {
            get { return _flowNode; }
            set { _flowNode = value; }
        }

        #endregion

        private static readonly CommonDataModel _dataSingleton = new CommonDataModel();
        public static CommonDataModel Instance
        {
            get { return _dataSingleton; }
        }

        private CommonDataModel()
        {
        }

        #region 初始化组织机构相关信息
        public void InitInstitutionData()
        {
            LoadOperation<Sys_Institution> lo = this._sdc.Load(this._sdc.GetInstitutionQuery());
            lo.Completed += (s, e) =>
            {
                if (_institution == null) _institution = new ObservableCollection<Sys_Institution>();
                if (_institutionForSearch == null) _institutionForSearch = new ObservableCollection<Sys_Institution>();
                this._institution.Clear();
                this._institutionForSearch.Clear();
                Sys_Institution ins = new Sys_Institution();
                ins.Name = ControlStrings.SearchBox_NoRestrictions;
                _institutionForSearch.Add(ins);
                IEnumerator<Sys_Institution> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._institution.Add(ie.Current);
                    this._institutionForSearch.Add(ie.Current);
                }
            };
        }
        #endregion

        #region 初始化实付相关信息
        public void InitRealPayableData()
        {
            _realPayable = new ObservableCollection<Fina_RealPayable>();
            LoadOperation<Fina_RealPayable> lo = this._fdc.Load(this._fdc.GetFina_RealPayableQuery());
            lo.Completed += (s, e) =>
            {
                if (_realPayable == null) _realPayable = new ObservableCollection<Fina_RealPayable>();
                this._realPayable.Clear();
                IEnumerator<Fina_RealPayable> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._realPayable.Add(ie.Current);
                }
            };
        }
        #endregion
        #region 初始化流程节点信息
        public void InitFlowInfoData()
        {
            _flowInfoNode = new ObservableCollection<Flow_Node>();
            LoadOperation<Flow_Node> lo = this._flowContext.Load(this._flowContext.GetFlow_NodeQuery());
            lo.Completed += (s, e) =>
            {
                if (_flowInfoNode == null) _flowInfoNode = new ObservableCollection<Flow_Node>();
                this._flowInfoNode.Clear();
                IEnumerator<Flow_Node> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._flowInfoNode.Add(ie.Current);
                }
            };
        }
        #endregion
        #region 初始化人员相关信息
        /// <summary>
        /// 初始化业务人员信息
        /// </summary>
        public void InitSaleUser()
        {
            LoadOperation<Sys_User> lo = this._sdc.Load(this._sdc.GetSys_UserByRoleIDQuery(DataConfigModel.Instance.RoleDictionary["Sales"]));
            lo.Completed += (s, e) =>
            {
                if (_salesUser == null) _salesUser = new ObservableCollection<Sys_User>();
                if (_salesUserForSearch == null) _salesUserForSearch = new ObservableCollection<Sys_User>();
                this._salesUser.Clear();
                this._salesUserForSearch.Clear();
                Sys_User user = new Sys_User();
                user.Name = OtherStrings.Dictionary_DefaultItem;
                _salesUserForSearch.Add(user);
                IEnumerator<Sys_User> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._salesUser.Add(ie.Current);
                    _salesUserForSearch.Add(ie.Current);
                }
            };
        }

        /// <summary>
        /// 初始化项目经理信息
        /// </summary>
        public void InitPMUser()
        {
            LoadOperation<Sys_User> lo = this._sdc.Load(this._sdc.GetSys_UserByRoleIDQuery(DataConfigModel.Instance.RoleDictionary["PM"]));
            lo.Completed += (s, e) =>
            {
                if (_pmUser == null) _pmUser = new ObservableCollection<Sys_User>();
                this._pmUser.Clear();
                IEnumerator<Sys_User> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._pmUser.Add(ie.Current);
                }
            };
        }

        /// <summary>
        /// 初始化项目助理信息
        /// </summary>
        public void InitAssistantUser()
        {
            LoadOperation<Sys_User> lo = this._sdc.Load(this._sdc.GetSys_UserByRoleIDQuery(DataConfigModel.Instance.RoleDictionary["Assistant"]));
            lo.Completed += (s, e) =>
            {
                if (_assistantUser == null) _assistantUser = new ObservableCollection<Sys_User>();
                this._assistantUser.Clear();
                IEnumerator<Sys_User> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._assistantUser.Add(ie.Current);
                }
            };
        }
        /// <summary>
        /// 初始化会计人员
        /// </summary>
        public void InitAccounting()
        {
            LoadOperation<Sys_User> lo = this._sdc.Load(this._sdc.GetSys_UserByRoleIDQuery(DataConfigModel.Instance.RoleDictionary["Accounting"]));
            lo.Completed += (s, e) =>
            {
                if (_accounting == null) _accounting = new ObservableCollection<Sys_User>();
                this._accounting.Clear();
                IEnumerator<Sys_User> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._accounting.Add(ie.Current);
                }
            };
        }
        /// <summary>
        /// 初始化出纳人员
        /// </summary>
        public void InitCashier()
        {
            LoadOperation<Sys_User> lo = this._sdc.Load(this._sdc.GetSys_UserByRoleIDQuery(DataConfigModel.Instance.RoleDictionary["Cashier"]));
            lo.Completed += (s, e) =>
            {
                if (_cashier == null) _cashier = new ObservableCollection<Sys_User>();
                this._cashier.Clear();
                IEnumerator<Sys_User> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._cashier.Add(ie.Current);
                }
            };
        }
        /// <summary>
        /// 初始化所有用户信息
        /// </summary>
        public void InitUsers()
        {
            LoadOperation<Sys_User> lo = this._sdc.Load(this._sdc.GetSys_UserQuery());
            lo.Completed += (s, e) =>
            {
                if (_allUser == null) _allUser = new ObservableCollection<Sys_User>();
                this._allUser.Clear();
                if (_activeUser == null) _activeUser = new ObservableCollection<Sys_User>();
                this._activeUser.Clear();
                if (_cpaUser == null) _cpaUser = new ObservableCollection<Sys_User>();
                this._cpaUser.Clear();
                if (_ctaUser == null) _ctaUser = new ObservableCollection<Sys_User>();
                this._ctaUser.Clear();
                IEnumerator<Sys_User> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    //Initialize All User
                    this._allUser.Add(ie.Current);
                    //Initialize Active User
                    if (ie.Current.Status == (int)DataConfigModel.Instance.UserStatus["Activity"])
                        this._activeUser.Add(ie.Current);
                    //initialize CPA User
                    if ((ie.Current.Qualification + ",").IndexOf(((int)DataConfigModel.Instance.Qualifications["CPA"]).ToString() + ",") >= 0)
                        this._cpaUser.Add(ie.Current);
                    //initialize CTA User
                    if ((ie.Current.Qualification + ",").IndexOf(((int)DataConfigModel.Instance.Qualifications["CTA"]).ToString() + ",") >= 0)
                        this._ctaUser.Add(ie.Current);
                }
            };
        }

        /// <summary>
        /// 初始化超级管理员
        /// </summary>
        public void InitSupperUser()
        {
            int[] userArray = new int[DataConfigModel.Instance.SupperRole.Count];
            int index = 0;
            foreach (KeyValuePair<string, short> role in DataConfigModel.Instance.SupperRole)
            {
                userArray[index] = (int)role.Value;
                index++;
            }
            LoadOperation<Sys_User> lo = this._sdc.Load(this._sdc.GetSys_UserByRoleIDListQuery(userArray));
            lo.Completed += (s, e) =>
            {
                if (_supperUser == null) _supperUser = new ObservableCollection<Sys_User>();
                this._supperUser.Clear();
                IEnumerator<Sys_User> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    _supperUser.Add(ie.Current);
                }
            };
        }
        /// <summary>
        /// 初始化合同管理员
        /// </summary>
        public void InitContractAdmin()
        {
            int[] userArray = new int[DataConfigModel.Instance.ContractAdminRole.Count];
            int index = 0;
            foreach (KeyValuePair<string, short> role in DataConfigModel.Instance.ContractAdminRole)
            {
                userArray[index] = (int)role.Value;
                index++;
            }
            LoadOperation<Sys_User> lo = this._sdc.Load(this._sdc.GetSys_UserByRoleIDListQuery(userArray));
            lo.Completed += (s, e) =>
            {
                if (_contractAdmin == null) _contractAdmin = new ObservableCollection<Sys_User>();
                this._contractAdmin.Clear();
                IEnumerator<Sys_User> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    _contractAdmin.Add(ie.Current);
                }
            };
        }

        public void InitSysRole()
        {
            LoadOperation<Sys_Role> lo = this._sdc.Load(this._sdc.GetSys_RoleQuery());
            lo.Completed += (s, e) =>
            {
                if (_sysRole == null) _sysRole = new ObservableCollection<Sys_Role>();
                this._sysRole.Clear();
                IEnumerator<Sys_Role> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._sysRole.Add(ie.Current);
                }
            };
        }

        #endregion
        #region 初始化项目相关信息
        /// <summary>
        /// 初始化地域信息
        /// </summary>
        public void InitRegionData()
        {
            LoadOperation<Sys_ReferenceNumber> lo = this._sdc.Load(this._sdc.GetSys_ReferenceNumberQuery());
            lo.Completed += (s, e) =>
            {
                if (_region == null) this._region = new ObservableCollection<Sys_ReferenceNumber>();
                this._region.Clear();
                IEnumerator<Sys_ReferenceNumber> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._region.Add(ie.Current);
                }
            };
        }

        /// <summary>
        /// 初始化部门信息
        /// </summary>
        public void InitOrganizationData()
        {
            LoadOperation<Sys_Organization> lo = this._sdc.Load(this._sdc.GetOrganizationQuery());
            lo.Completed += (s, e) =>
            {
                if (_organization == null) this._organization = new ObservableCollection<Sys_Organization>();
                this._organization.Clear();
                IEnumerator<Sys_Organization> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._organization.Add(ie.Current);
                }
            };
        }

        public void InitInvoiceData() 
        {
            LoadOperation<Fina_Invoice> lo = this._fdc.Load(this._fdc.GetFina_InvoiceQuery());
            lo.Completed += (s, e) =>
            {
                if (_invoice == null) this._invoice = new ObservableCollection<Fina_Invoice>();
                this._invoice.Clear();
                IEnumerator<Fina_Invoice> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._invoice.Add(ie.Current);
                }
            };
        }

        public void InitReceiveable() 
        {
            LoadOperation<spGetFina_RealCollection_Result> lo = this._fdc.Load(this._fdc.GetContractAllNoPayingQuery());
            lo.Completed += (s, e) =>
            {
                if (_realCollection == null) this._realCollection = new ObservableCollection<spGetFina_RealCollection_Result>();
                this._realCollection.Clear();
                IEnumerator<spGetFina_RealCollection_Result> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._realCollection.Add(ie.Current);
                }
            };
        }
        #endregion
    }

    public class AnnualInfo
    {
        public string ID { get; set; }
        public string Name { get; set; }
    }
}
