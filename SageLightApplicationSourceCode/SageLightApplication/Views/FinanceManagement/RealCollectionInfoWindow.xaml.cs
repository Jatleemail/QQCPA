using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Helpers;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Windows;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class RealCollectionInfoWindow : ChildWindow
    {
        #region 属性
        public string ModuleID = string.Empty;
        private string _financeModulePath = string.Empty;
        public string FinanceModulePath
        {
            get { return _financeModulePath; }
            set { _financeModulePath = value; }
        }
        private bool _allowOpen = false;
        public bool AllowOpen
        {
            get { return _allowOpen; }
            set { _allowOpen = value; }
        }
        private string _customerTitle;

        public string CustomerTitle
        {
            get { return _customerTitle; }
            set { _customerTitle = value; }
        }
        private int realCollectionID;

        public int RealCollectionID
        {
            get { return realCollectionID; }
            set { realCollectionID = value; }
        }

        private string relationID;
        public string RelationID
        {
            get { return relationID; }
            set { relationID = value; }
        }

        Button ContractBtn;
        //存储新建实付信息数据库产生的realCollectionID
        private int newrealCollectionID;

        public int NewrealCollectionID
        {
            get { return newrealCollectionID; }
            set { newrealCollectionID = value; }
        }
        private INinanceControl _currentTabControl;
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        ProcedureDomainContext _prodc = new ProcedureDomainContext();
        /// <summary>
        /// 回收站--暂不做删除点击保存时，进行删除操作
        /// </summary>
        private List<Fina_HasReceived> DeleteHas = new List<Fina_HasReceived>();
        private ObservableCollection<Fina_HasReceived> hasReceviedList = new ObservableCollection<Fina_HasReceived>();
        public List<Fina_HasReceived> list = new List<Fina_HasReceived>();
        //存储临时的实付信息
        public ObservableCollection<Fina_RealCollection> _tempRealPayableInfoList = new ObservableCollection<Fina_RealCollection>();
        private ObservableCollection<viewProjectInfo> _projBaseInfolist;

        public ObservableCollection<viewProjectInfo> ProjBaseInfolist
        {
            get { return _projBaseInfolist; }
            set { _projBaseInfolist = value; }
        }
        //临时存储的项目Combox
        List<ComboBox> projectComboBox = new List<ComboBox>();
        //临时存储付款类型Combox
        List<ComboBox> payTypeComboBox = new List<ComboBox>();
        //临时存储金额textBox
        List<TextBox> txtAmmout = new List<TextBox>();
         //临时存储付款标题
        List<TextBox> txtTitle = new List<TextBox>();
        //临时存储的支付对象类型Combox
        List<ComboBox> hasPayableTargetTypeComboBoxList = new List<ComboBox>();
        //临时存储的支付对象Combox
        List<ComboBox> hasPayableTargetComboBoxList = new List<ComboBox>();
        //临时存储其他支付对象textBox
        List<TextBox> txtPayTargetList = new List<TextBox>();
         //临时存储付款描述
        List<TextBox> txtDescription = new List<TextBox>();
        //存储临时的付款信息
        List<Fina_HasReceived> tempHasPayableList = new List<Fina_HasReceived>();

        private int _contractID;

        public int ContractID
        {
            get { return _contractID; }
            set { _contractID = value; }
        }
        private bool? _isEdit;
        public bool? IsEdit
        {
            get { return _isEdit; }
            set { _isEdit = value; }
        }
        private double _errorDataFormRHight;

        private AmountError _ammountError = new AmountError();

        //记录是否初始化完成
        private bool _initialized = false;
        //全局变量实付金额付款
        public decimal? _realCollectionAmmout = 0;

        #endregion 
        public RealCollectionInfoWindow(string moduleID, string name, string path, bool isOpen, int realCollectionID,bool isEdit,int contractID)
        {
            InitializeComponent();
            _initialized = true;
            if (!WebContext.Current.User.IsAuthenticated)
            {
                MessageBox.Show("您没有权限进行修改");
                this.Close();
            }
            else
            {
                //已验证用户身份
                this.ModuleID = moduleID;
                this.FinanceModulePath = path;
                this.CustomerTitle = name;
                this.IsEdit = isEdit;
                _allowOpen = isOpen;
                this.RealCollectionID = realCollectionID;
                this.ContractID = contractID;
            }
        }
        private void ChildWindow_Loaded(object sender, RoutedEventArgs e)
        {
            SetToolbar(); 
            this.WarningDataform.CurrentItem = _ammountError;
            if (realCollectionID == 0)
            {
                //显示创建
                CreateData();
                InitButtonStatus();
                SetGridControlData();
                this.myFileBox.DisableAllOperation();
                RealCollectionToolbar.SaveButton.IsEnabled = true;
            }
            else
            {
                if (IsEdit??false)
                {
                    SetControlData();
                    InitButtonStatus();
                    OpenGridButtons();
                }
                else
                {
                    RealCollectionToolbar.Visibility = System.Windows.Visibility.Collapsed;
                    SetControlData();
                    this.myFileBox.DisableAllOperation();
                    CloseGridButtons();
                } 
                this.Title = CustomerTitle;
            }
            SetFileBox();
        }
        #region 事件处理
        private void RealCollectionToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Save)
            {
                SaveData();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Cancel)
            {
                this.RealCollectionInfoDataForm.CancelEdit();
                RealCollectionToolbar.CancelButton.IsEnabled = false;
                this.RealCollectionToolbar.SaveButton.IsEnabled = false;
                this.RealCollectionToolbar.ModifyButton.IsEnabled = true;
                this.RealCollectionToolbar.CreateButton.IsEnabled = false;
                SetGridControlData();
                IsEdit = false;
                CloseGridButtons();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Modify)
            {
                this.RealCollectionInfoDataForm.BeginEdit();
                RealCollectionToolbar.ModifyButton.IsEnabled = false;
                this.RealCollectionToolbar.CreateButton.IsEnabled = true;
                this.RealCollectionToolbar.SaveButton.IsEnabled = true;
                this.RealCollectionToolbar.CancelButton.IsEnabled = true;
                OpenGridButtons();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Create)
            {
                this._realCollectionAmmout = (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).Amount;
                HasReceivedWindow childwidown = new HasReceivedWindow(ModuleID, string.Empty, FinanceModulePath, AllowOpen, new Fina_HasReceived(), this.realCollectionID, this._realCollectionAmmout ?? 0, this.hasReceviedList.ToList(), this.ContractID, relationID);
                childwidown.Unloaded += childwidown_Unloaded;
                childwidown.Show();
            }
        }
        void OpenGridButtons()
        {
            HasReceivedGrid.Columns[0].Visibility = System.Windows.Visibility.Visible;
        }
        void CloseGridButtons()
        {
            HasReceivedGrid.Columns[0].Visibility = System.Windows.Visibility.Collapsed;
        }
        void childwidown_Unloaded(object sender, RoutedEventArgs e)
        {
            HasReceivedWindow win = sender as HasReceivedWindow;
            if (win.ReturnReceived != null)
            {
                if (win.ReturnReceived.HasReceivedID != 0)
                {
                    Fina_HasReceived has = hasReceviedList.SingleOrDefault(it => it.HasReceivedID == win.ReturnReceived.HasReceivedID);
                    if (has != null)
                    {
                        int index = hasReceviedList.IndexOf(has);
                        hasReceviedList.Remove(has);
                        hasReceviedList.Insert(index, win.ReturnReceived);
                    }
                    else
                    {
                        hasReceviedList.Add(win.ReturnReceived);
                    }
                }
                else
                {
                    if (!string.IsNullOrEmpty(win.ReturnReceived.Title) && win.ReturnReceived.ContractID != 0 && win.ReturnReceived.ProjectID != 0)
                    {
                        //Fina_HasReceived newAdd = new Fina_HasReceived();
                        //newAdd.Amount = win.ReturnReceived.Amount;
                        //newAdd.BalanceAmount = win.ReturnReceived.BalanceAmount;
                        //newAdd.ContractID = win.ReturnReceived.ContractID;
                        //newAdd.CreateTime = win.ReturnReceived.CreateTime;
                        //newAdd.CreateUserID = win.ReturnReceived.CreateUserID;
                        //newAdd.Description = win.ReturnReceived.Description;
                        //newAdd.EditorID = win.ReturnReceived.EditorID;
                        //newAdd.HasReceivedID = win.ReturnReceived.HasReceivedID;
                        //newAdd.ProjectID = win.ReturnReceived.ProjectID;
                        //newAdd.ReaderID = win.ReturnReceived.ReaderID;
                        //newAdd.RealCollectionID = win.ReturnReceived.RealCollectionID;
                        hasReceviedList.Add(win.ReturnReceived);
                    }
                }
                OpenGridButtons();
            }
            //HasReceivedWindow win = sender as HasReceivedWindow;
            //Fina_HasReceived Received=null;
            //if (win.ReturnReceived != null && win.ReturnReceived.ProjectID != null)
            //{
            //     Received = win.ReturnReceived;
            //}
            //if (Received != null)
            //{
            //    if (Received.HasReceivedID != 0)
            //    {
            //        Fina_HasReceived has = hasReceviedList.SingleOrDefault(it => it.HasReceivedID == Received.HasReceivedID);
            //        if (has != null)
            //        {
            //            int index = hasReceviedList.IndexOf(has);
            //            hasReceviedList.Remove(has);
            //            hasReceviedList.Insert(index, Received);
            //        }
            //        else
            //        {
            //            hasReceviedList.Add(Received);
            //        }
            //    }
            //    else
            //    {
            //        if (!string.IsNullOrEmpty(Received.Title) && Received.ContractID != 0 && Received.ProjectID != 0)
            //        {
            //            hasReceviedList.Add(Received);
            //            //list.Add(Received);
            //        }
            //    }
            //    OpenGridButtons();
            //}
        }
        #endregion
        #region 增删改查
        private void SaveData()
        {
            ReceiveableValidate();
            try
            {
                if (WarningDataform.ValidateItem() && RealCollectionInfoDataForm.ValidateItem())
                {
                    //提交更改
                    this.RealCollectionInfoDataForm.CommitEdit();
                    //如果是新建实收
                    if ((RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RealCollectionID == 0)
                    {
                        (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).CreateTime = DateTime.Now;
                        (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).CreateUserID = WebContext.Current.User.UserID;
                        (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RelationID = Guid.NewGuid().ToString();
                        relationID = (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RelationID;
                         _financeContext.Fina_RealCollections.Add(RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection);
                    }
                    _financeContext.SubmitChanges(c =>
                    {
                        if (c.HasError)
                        {
                            ErrorWindow.CreateNew(c.Error);
                        }
                        else
                        {
                            if (c.IsComplete)
                            {
                                this.RealCollectionID = (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RealCollectionID;
                                //SaveHasReceivedData();
                            }
                        }
                    }, null);
                }
            }
            catch (Exception ex)
            {
                this.RealCollectionInfoDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }
        }

        private void SaveHasReceivedData()
        {
            /*增加测试代码*/
            MessageBox.Show(PageStrings.FinancePage_SaveBasicInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
            tempHasPayableList.Clear();
            this.myFileBox.AllowAllOperation();
            IsEdit = false;
            InitButtonStatus();
            this.RealCollectionInfoDataForm.CancelEdit();
            CloseGridButtons();
            return;
            /*
            foreach (Fina_HasReceived fh in hasReceviedList)
            {
                if (fh.HasReceivedID == 0)
                {
                    fh.CreateTime = DateTime.Now;
                    fh.CreateUserID = WebContext.Current.User.UserID;
                    fh.RealCollectionID = this.RealCollectionID;
                    _financeContext.Fina_HasReceiveds.Add(fh);
                    SendInfoMess(fh.ProjectID ?? 0, fh.Amount ?? 0);
                }
            }
            //提交新建的数据
            _financeContext.SubmitChanges(x =>
            {
                if (x.HasError)
                {
                    ErrorWindow.CreateNew(x.Error);
                }
                else
                {
                    if (x.IsComplete)
                    {
                        MessageBox.Show(PageStrings.FinancePage_SaveBasicInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        tempHasPayableList.Clear();
                        this.myFileBox.AllowAllOperation();
                        IsEdit = false;
                        InitButtonStatus();
                        this.RealCollectionInfoDataForm.CancelEdit();
                        CloseGridButtons();
                    }
                }
            }, null);*/
            #region 删除操作
            foreach (Fina_HasReceived fhs in DeleteHas)
            {
                if (fhs != null)
                {
                    _prodc.DeleteProcedure("Fina_HasReceived", fhs.HasReceivedID, " and HasReceivedID=" + fhs.HasReceivedID);
                }
            }
            DeleteHas.Clear();
            #endregion
        }

        private void SendInfoMess(int projectid, decimal amount)
        {
            if (projectid == 0)
            {
                return;
            }
            else
            {
                _pdc.GetProjectNumber(projectid, lo =>
                {
                    if (lo.IsComplete)
                    {
                        //发通知
                        var query = _pdc.Load(_pdc.GetProjectInfoByIDQuery(projectid));
                        query.Completed += (s, e) => {
                            try
                            {
                                LoadOperation<Proj_BaseInfo> result = (LoadOperation<Proj_BaseInfo>)s;
                                if (result.TotalEntityCount >= 1)
                                {
                                    Proj_BaseInfo pro = result.Entities.FirstOrDefault();
                                    if (pro != null)
                                    {
                                        _sdc.SaveHasInfomation(projectid, string.Format(PageStrings.RealCollectionPage_SendHasInfomationTitle, pro.Name + " （" + lo.Value + "）"), string.Format(PageStrings.RealCollectionPage_SendHasInfomationContent, pro.Name + " （" + lo.Value + "）", amount), WebContext.Current.User.UserID);
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                ErrorWindow.CreateNew(ex.Message);
                            }
                        };
                    }
                }, null);
            }
        }
        //已付信息Datagrid中Combox的绑定
        private void HasReceivedGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            Fina_HasReceived fh = e.Row.DataContext as Fina_HasReceived;
            this.HasReceivedGrid.Columns[1].GetCellContent(e.Row).HorizontalAlignment = HorizontalAlignment.Left;          
            if(realCollectionID==0)
            {
                CloseGridButtons();
            }
            TextBlock contractNum = this.HasReceivedGrid.Columns[3].GetCellContent(e.Row).FindName("ContractNum") as TextBlock;
            if (contractNum != null)
            {
                _cdc.GetContractNumber(fh.ContractID ?? 0, lo =>
                {
                    if (lo.IsComplete)
                    {
                        contractNum.Text = lo.Value;
                    }
                }, null);
            }
            TextBlock projectNum = this.HasReceivedGrid.Columns[4].GetCellContent(e.Row).FindName("ProjectNum") as TextBlock;
            if (projectNum != null)
            {
                _pdc.GetProjectNumber(fh.ProjectID ?? 0, lo =>
                {
                    if (lo.IsComplete)
                    {
                        projectNum.Text = lo.Value;
                    }
                }, null);
            }
        }
        #endregion
        #region 数据加载
        //实付信息DataForm中ComBox数据源加载
        private void RealCollectionInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            Fina_RealCollection fr = RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection;
            //初始化ComBox
            Binding tempBinding;
            ComboBox InstitutionComboBox = (ComboBox)RealCollectionInfoDataForm.FindNameInContent("InstitutionComBox");
            if (InstitutionComboBox != null)
            {
                InstitutionComboBox.SelectionChanged += InstitutionComboBox_SelectionChanged;
                InstitutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;
            }
            if (IsEdit ?? false)
            {
                this.RealCollectionInfoDataForm.BeginEdit();
                RealCollectionToolbar.ModifyButton.IsEnabled = false;
                this.RealCollectionToolbar.CreateButton.IsEnabled = true;
                this.RealCollectionToolbar.SaveButton.IsEnabled = true;
                this.RealCollectionToolbar.CancelButton.IsEnabled = true;
            }
        }

        /// <summary>
        /// 设置文件管理控件
        /// </summary>
        private void SetFileBox()
        {
            myFileBox.ModuleID = this.ModuleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }

        #endregion

        #region 功能方法
        private void ParentDataform_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            this.HasReceivedGrid.Margin = new Thickness(0, 5, 0, 5 + e.NewSize.Height - _errorDataFormRHight);
        }

        private void SetToolbar()
        {
            RealCollectionToolbar.CollapsedAllButton();
            RealCollectionToolbar.RefreshButton.Visibility = Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(ModuleID);
            if (_userPermissions[1])
            {
                //有新增权限
                RealCollectionToolbar.CreateButton.Visibility = Visibility.Visible;
            }
            if (_userPermissions[3])
            {
                //有删除权限
                RealCollectionToolbar.ModifyButton.Visibility = Visibility.Visible;
                RealCollectionToolbar.SaveButton.Visibility = Visibility.Visible;
                RealCollectionToolbar.CancelButton.Visibility = Visibility.Visible;  
            }
            RealCollectionToolbar.RefreshButton.Visibility = Visibility.Visible;
        }
        
        SystemDomainContext _sdc = new SystemDomainContext();
        void InstitutionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Fina_RealCollection fr = RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection;
            ComboBox InstitutionComboBox = sender as ComboBox;
            if (InstitutionComboBox != null && InstitutionComboBox.SelectedValue != null)
            {
                InitAccountComboBox(fr.InstitutionID??0);
            }
        }
        void InitAccountComboBox(int InstitutionID)
        {
            //加载账户列表
            if (InstitutionID != 0)
            {
                ComboBox AccountComBox = (ComboBox)RealCollectionInfoDataForm.FindNameInContent("AccountComBox");
                _sdc.GetAccountByOrgID(InstitutionID, lo =>
                {
                    if (lo.IsComplete)
                    {
                        AccountComBox.ItemsSource = lo.Value;
                        Binding tempBinding = new Binding();
                        tempBinding.Path = new PropertyPath("AccountID");
                        tempBinding.Mode = BindingMode.TwoWay;
                        AccountComBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                    }
                }, null);
            }
        }
        //设置控件初始化状态
        private void SetControlData()
        {
            LoadOperation<Fina_RealCollection> lo = this._financeContext.Load(this._financeContext.GetFina_RealCollectionByRealCollectionIDQuery(realCollectionID));
            lo.Completed += (s, ev) =>
            {
                IEnumerator<Fina_RealCollection> ie = lo.Entities.GetEnumerator();
                if (lo.Entities.Count() > 0)
                {
                    RealCollectionInfoDataForm.CurrentItem = lo.Entities.FirstOrDefault();
                    _realCollectionAmmout = lo.Entities.FirstOrDefault().Amount;
                    relationID = lo.Entities.FirstOrDefault().RelationID;
                    SetGridControlData();
                    if (RealCollectionInfoDataForm.CurrentItem != null && _financeModulePath != null)
                        myFileBox.Directory = System.IO.Path.Combine(this._financeModulePath, (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RealCollectionID.ToString());
                }
            };
        }
        private void InitButtonStatus()
        {
            this.RealCollectionToolbar.CollapsedAllButton();
            this.RealCollectionToolbar.CreateButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.CreateButton.Content = "新建已收信息";
            this.RealCollectionToolbar.CreateButton.IsEnabled = false;
            this.RealCollectionToolbar.CancelButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.CancelButton.IsEnabled = false;
            this.RealCollectionToolbar.ModifyButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.ModifyButton.IsEnabled = true;
            this.RealCollectionToolbar.SaveButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.SaveButton.IsEnabled = false;
        }
        //设置DataGrid初始化状态
        private void SetGridControlData()
        {
            Fina_RealCollection RealCollection = RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection;
            if (RealCollection != null)
            {
                LoadOperation<Fina_HasReceived> HasReceivedLoad 
                    = this._financeContext.Load(this._financeContext.GetFina_HasReceivedQuery().Where(it => it.RealCollectionID == RealCollection.RealCollectionID && it.RelationID==relationID));
                HasReceivedLoad.Completed += HasReceivedLoad_Completed;
            }
            else
            {
                HasReceivedGrid.ItemsSource = this.hasReceviedList;
            }
        }

        void HasReceivedLoad_Completed(object sender, EventArgs e)
        {
            LoadOperation<Fina_HasReceived> lo = sender as LoadOperation<Fina_HasReceived>;
            if(lo.IsComplete)
            {
                hasReceviedList.Clear();
                IEnumerator<Fina_HasReceived> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    hasReceviedList.Add(ie.Current);
                }
                HasReceivedGrid.ItemsSource = hasReceviedList;
            }
        }
        public void CreateData()
        {
            myFileBox.IsEnabled = false;
            //如果当前是空数据则直接创建新数据项
            if (RealCollectionInfoDataForm.CurrentItem != null)
            {
                //如果还在创建中则不需要再新创建对象
                if ((RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RealCollectionID != 0)
                {
                    RealCollectionInfoDataForm.CurrentItem = new Fina_RealCollection();
                }
            }
            else
            {
                RealCollectionInfoDataForm.CurrentItem = new Fina_RealCollection();
            }
            (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).CreateTime = DateTime.Now;
            (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).CreateUserID = WebContext.Current.User.UserID;
            (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RelationID = Guid.NewGuid().ToString();
            relationID = (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).RelationID;
            this.RealCollectionToolbar.DeleteButton.IsEnabled = false;
            this.RealCollectionToolbar.ModifyButton.IsEnabled = false;
            this.RealCollectionToolbar.CancelButton.Visibility = Visibility.Visible;
            this.RealCollectionToolbar.CancelButton.IsEnabled = true;
            this.RealCollectionToolbar.SaveButton.IsEnabled = true;
            RealCollectionInfoDataForm.BeginEdit();
        }
        #endregion 
        
        //子项删除操作
        private void Image_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        { 
            if (HasReceivedGrid.SelectedItem != null)
            {
                Fina_HasReceived fh = HasReceivedGrid.SelectedItem as Fina_HasReceived;
                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.HasPayableListPage_DeletingItem, fh.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                if (result == MessageBoxResult.OK)
                {
                    DeleteHas.Add(fh);
                    hasReceviedList.Remove(fh);
                }
            }
        }
        private void EditImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            this._realCollectionAmmout = (RealCollectionInfoDataForm.CurrentItem as Fina_RealCollection).Amount;
            Fina_HasReceived selectItem = HasReceivedGrid.SelectedItem as Fina_HasReceived;
            HasReceivedWindow childwidown = new HasReceivedWindow(ModuleID, string.Empty, FinanceModulePath, AllowOpen, selectItem, this.realCollectionID, this._realCollectionAmmout ?? 0, this.hasReceviedList.ToList(),this.ContractID, relationID);
            childwidown.Unloaded += childwidown_Unloaded;
            childwidown.Show();
        }
        #region 实收金额与已收金额校验匹配
        private void ReceiveableValidate()
        {
            DataGrid tempDataGrid = this.HasReceivedGrid;
            decimal totalMoney = 0;
            if (tempDataGrid.ItemsSource != null)
            {
                foreach (Fina_HasReceived temp in tempDataGrid.ItemsSource)
                {
                    decimal money = temp.Amount ?? 0;
                    totalMoney = money + totalMoney;
                }
            }
            if (this.RealCollectionInfoDataForm.CurrentItem != null)
            {
                Fina_RealCollection tempFR = (Fina_RealCollection)this.RealCollectionInfoDataForm.CurrentItem;
                _realCollectionAmmout = tempFR.Amount;
            }
            TextBlock tbWarning = WarningDataform.FindNameInContent("tbWarning") as TextBlock;
            if (totalMoney != _realCollectionAmmout)
            {
                if (tbWarning != null)
                {
                    tbWarning.Text = PageStrings.ReceiveablePage_RealCollectionAmountWaring;
                }
            }
            else
            {
                if (tbWarning != null)
                {
                    tbWarning.Text = null;
                }
            }
        }
        #endregion
    } 
}

