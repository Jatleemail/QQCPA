using System;
using System.Linq;
using System.Collections.Generic;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Helpers;
using SageLightApplication.Controls;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Assets.Resources;
using System.Windows.Data;
using System.IO;
using SageLightApplication.Windows;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class PayableControl : UserControl,INinanceControl
    {
        #region 属性
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        private FlowDomainContext _flowContext = new FlowDomainContext();
        public PayableInfoPage ParentPage { get; set; }
        private string _moduleName;
        private string _modulePath;
        private bool _allowOpen;
        private FlowWindow payableWindow;
        private bool _isNewInvoice = false;
        #endregion

        #region 初始化
        public PayableControl()
        {
            InitializeComponent();
            
            this.DataContext = this;
        }
        private void SetListBoxData()
        {
            Binding tempBinding;
            //付款方式
           
            ComboBox payableTypeComboBox = (ComboBox)PayableDataForm.FindNameInContent("PayableTypeComboBox");
            payableTypeComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("AccountPayableType");
            tempBinding.Mode = BindingMode.TwoWay;
            payableTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //客户列表
           // ComboBox custComboBox = (ComboBox)PayableDataForm.FindNameInContent("CustComboBox");
            //custComboBox.ItemsSource = CommonDataModel.Instance.Customer;
            //机构列表            
            ComboBox institutionComboBox = (ComboBox)PayableDataForm.FindNameInContent("InstitutionComboBox");
            institutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("InstitutionID");
            tempBinding.Mode = BindingMode.TwoWay;
            institutionComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
        }

        private void SetFileBoxData()
        {
            if (ParentPage != null)
            {
                Sys_Module sm = GetSystemModule.GetModuleByModuleID(this.ParentPage.ModuleID + this._moduleSubID);
                if (sm != null)
                {
                    this._moduleName = sm.ModuleName;
                    this._modulePath = sm.FilePath;
                    this._allowOpen = (bool)sm.isRemoteOpen;
                    if ((PayableDataForm.CurrentItem as Fina_Payable).PayableID != 0)
                        myFileBox.Directory = Path.Combine(this._modulePath, (PayableDataForm.CurrentItem as Fina_Payable).PayableID.ToString());
                }
            }
        }
        #endregion

        #region 实现IProjectControl接口
        private string _moduleSubID = "001";
        public string ModuleSubID
        {
            get { return _moduleSubID; }
        }

        private int _realCollectionID;
        public int RealCollectionID
        {
            get { return _realCollectionID; }
            set { _realCollectionID = value; }
        }


        public void CreateData()
        {
            myFileBox.Visibility = Visibility.Collapsed;
            //如果当前是空数据则直接创建新数据项
            if (PayableDataForm.CurrentItem != null)
            {
                //如果还在创建中则不需要再新创建对象
                if ((PayableDataForm.CurrentItem as Fina_Payable).PayableID != 0)
                {
                    PayableDataForm.CurrentItem = new Fina_Payable();
                }
            }
            else
            {
                PayableDataForm.CurrentItem = new Fina_Payable();
            }
            (PayableDataForm.CurrentItem as Fina_Payable).CreateTime = DateTime.Now;
            (PayableDataForm.CurrentItem as Fina_Payable).CreateUserID = WebContext.Current.User.UserID;
             ParentPage.FinanceToolbar.DeleteButton.IsEnabled = false;
             ParentPage.FinanceToolbar.ModifyButton.IsEnabled = false;
             ParentPage.RealPayableItem.IsEnabled = false;
             ParentPage.HasPayableItem.IsEnabled = false;
             ParentPage.FinanceToolbar.CancelButton.Visibility = Visibility.Visible;
             ParentPage.FinanceToolbar.CancelButton.IsEnabled = true;
             ParentPage.FinanceToolbar.SaveButton.IsEnabled = true;
             PayableDataForm.BeginEdit();
        }

        public void ModifyData()
        {
            if (PayableDataForm.CurrentItem != null)
            {
                PayableDataForm.BeginEdit();
                ParentPage.FinanceToolbar.DeleteButton.IsEnabled = false;
                ParentPage.FinanceToolbar.ModifyButton.IsEnabled = false;
                ParentPage.FinanceToolbar.CancelButton.Visibility = Visibility.Visible;
                ParentPage.FinanceToolbar.CancelButton.IsEnabled = true;
            }
        }

        public void SaveData()
        {
            ParentPage.FinanceBusyIndicator.IsBusy = true;
            if ((PayableDataForm.CurrentItem as Fina_Payable).PayableID == 0)
            {
                //新增基本信息
                (PayableDataForm.CurrentItem as Fina_Payable).TransationGUID = Guid.NewGuid().ToString();
                (PayableDataForm.CurrentItem as Fina_Payable).CreateTime = DateTime.Now;
                (PayableDataForm.CurrentItem as Fina_Payable).CreateUserID = WebContext.Current.User.UserID;
                if (PayableDataForm.ValidateItem())
                {
                    _financeContext.Fina_Payables.Add(PayableDataForm.CurrentItem as Fina_Payable);
                }
                else
                {
                    ParentPage.FinanceBusyIndicator.IsBusy = false;
                }   
            }
            this.PayableDataForm.CommitEdit();
            if (PayableDataForm.ValidateItem())
            {
                _financeContext.SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        ParentPage.FinanceBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.FinancePage_SavePayableInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        ParentPage.FinanceToolbar.DeleteButton.IsEnabled = true;
                        myFileBox.Visibility = Visibility.Visible;
                        myFileBox.Directory = Path.Combine(this._modulePath, (PayableDataForm.CurrentItem as Fina_Payable).PayableID.ToString());
                        //保存按钮禁用
                        ParentPage.FinanceToolbar.SaveButton.IsEnabled = false;
                        ParentPage.FinanceToolbar.CancelButton.IsEnabled = false;
                        ParentPage.FinanceToolbar.ModifyButton.IsEnabled = true;
                        //启用实付TabItem
                        ParentPage.RealPayableItem.IsEnabled = true;
                        _realCollectionID = (PayableDataForm.CurrentItem as Fina_Payable).PayableID;
                        this.ParentPage.RealCollectionID = _realCollectionID;
                    }
                    else if (c.HasError)
                    {
                        ParentPage.FinanceBusyIndicator.IsBusy = false;
                        ErrorWindow.CreateNew(c.Error.InnerException);
                    }
                }, null);
            }
        }

        public bool DeleteData()
        {
            bool isDeleted = false;
            if ((PayableDataForm.CurrentItem as Fina_Payable) != null)
            {
                Fina_Payable selectItem = PayableDataForm.CurrentItem as Fina_Payable;             
                LoadOperation<Fina_RealPayable> lo = _financeContext.Load(this._financeContext.GetFina_RealPayableByRealCollectionIDQuery(selectItem.PayableID));
                lo.Completed += (s, ev) =>
                {
                    if (lo.Entities.Count() == 0)
                    {
                        MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.FinancePayable_DeleteingItem, selectItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                        if (result == MessageBoxResult.OK)
                        {
                            //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                            _financeContext.Fina_Payables.Remove(selectItem);
                            _financeContext.SubmitChanges(c =>
                            {
                                if (c.IsComplete)
                                {
                                    isDeleted = true;
                                    string strUri = string.Format("/Views/FinanceManagement/PayableListPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}", ParentPage.ModuleID, ParentPage.Title, ParentPage.FinanceModulePath, ParentPage.AllowOpen);
                                    ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));

                                }
                            }, null);
                        }
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.FinancePage_DeletePayableInfo,OtherStrings.MessageBox_Title,MessageBoxButton.OK);
                    }
                };
            }
            return isDeleted;
        }

        public void RefreshData()
        {
           SetControlData();
        }

        public void Release()
        {
            throw new NotImplementedException();
        }
        public void Cancel()
        {
            PayableDataForm.CancelEdit();
            ParentPage.FinanceToolbar.CancelButton.IsEnabled = false;
            ParentPage.FinanceToolbar.CreateButton.IsEnabled = true;
            ParentPage.FinanceToolbar.DeleteButton.IsEnabled = true;
            ParentPage.FinanceToolbar.ModifyButton.IsEnabled = true;
            ParentPage.RealPayableItem.IsEnabled = true;
            ParentPage.HasPayableItem.IsEnabled = true;
        }

        public void StartProject()
        {
            //流程控制窗口
            payableWindow = new FlowWindow(ParentPage.ModuleID + _moduleSubID, true, (PayableDataForm.CurrentItem as Fina_Payable));
            payableWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            payableWindow.Show();
        }

        public void SetFlowProject()
        {
            //流程控制窗口
            payableWindow = new FlowWindow(ParentPage.ModuleID + _moduleSubID, false, (PayableDataForm.CurrentItem as Fina_Payable));
            payableWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            payableWindow.Show();
        }
        #endregion

        #region 事件处理
        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (_realCollectionID == 0)
            {
                //显示创建
                CreateData();
            }
            else
            {
                SetControlData();      
            }
        }
        //应付列表加载数据
        private void PayableDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        { 
            
            SetListBoxData();
            SetFileBoxData();
            ParentPage.SetPayableByTransationGUID((PayableDataForm.CurrentItem as Fina_Payable).TransationGUID);
            SetCurrentFlowControl();
        }

        #endregion

        #region 公共方法

        private void SetControlData()
        {
            LoadOperation<Fina_Payable> lo = _financeContext.Load(this._financeContext.GetFina_PayableByIDQuery(_realCollectionID));

            lo.Completed += (s, ev) =>
            {
                IEnumerator<Fina_Payable> ie = lo.Entities.GetEnumerator();
                if (lo.Entities.Count() > 0)
                {
                    PayableDataForm.CurrentItem = lo.Entities.FirstOrDefault();
                    if (PayableDataForm.CurrentItem != null && _modulePath != null)
                        myFileBox.Directory = Path.Combine(this._modulePath, (PayableDataForm.CurrentItem as Fina_Payable).PayableID.ToString());
                }
            };
        }

        private void FlowWin_Unloaded(object sender, RoutedEventArgs e)
        {
            if ((sender as FlowWindow).IsSuccessStart)
            {
                ParentPage.FinanceToolbar.StartButton.Visibility=Visibility.Collapsed;
                ParentPage.FinanceToolbar.StartButton.Visibility = Visibility.Collapsed;
                ParentPage.RealCollectionFlowControl.Visibility = Visibility.Visible;
                //启动后更新项目编码和项目名称
                ParentPage.SetPayableByTransationGUID((PayableDataForm.CurrentItem as Fina_Payable).TransationGUID);
                _isNewInvoice = false;
                SetCurrentFlowControl();
                //当启动成功，开启其他功能tab页面功能
            }
            else if ((sender as FlowWindow).IsSuccessGoto)
            {
                ParentPage.FinanceToolbar.GotoButton.Visibility = Visibility.Collapsed;
                ParentPage.SetPayableByTransationGUID((PayableDataForm.CurrentItem as Fina_Payable).TransationGUID);
                SetCurrentFlowControl();
            }
            else if ((sender as FlowWindow).IsSuccessBack)
            {
                ParentPage.FinanceToolbar.GotoButton.Visibility = Visibility.Collapsed;
                ParentPage.SetPayableByTransationGUID((PayableDataForm.CurrentItem as Fina_Payable).TransationGUID);
                SetCurrentFlowControl();
            }
        }

        //设置当前流程控制
        private void SetCurrentFlowControl()
        {
            _flowContext.GetDealFlowByTransationGUID((PayableDataForm.CurrentItem as Fina_Payable).TransationGUID,
                 c =>
                 {
                     string currentUser = WebContext.Current.User.UserID + ",";
                     string dealUser = string.Empty;
                     if (c.Value != null)
                     {
                         dealUser = c.Value.ToDoUser + ",";
                     }
                     if (dealUser.Contains(currentUser) || dealUser == ",")
                     {
                         ParentPage.FinanceToolbar.GotoButton.Visibility = Visibility.Visible;
                         myFileBox.Visibility = Visibility.Visible;
                     }
                 }, null);
        }
        #endregion

    }
}
