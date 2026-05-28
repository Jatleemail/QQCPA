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
using System.Collections.ObjectModel;
using SageLightApplication.Views.ProjectManagement;
using System.Collections;
using System.ComponentModel;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class InvoiceInfoControl : UserControl,INinanceControl
    {
        #region 属性
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        public InvoiceInfoPage ParentPage { set; get; }
        public ObservableCollection<Fina_Invoice> _invoiceInfoList =
            new ObservableCollection<Fina_Invoice>();
        public PagedCollectionView InvoiceCollectionView { get; set; }
        private FlowDomainContext _flowContext = new FlowDomainContext();
        private string _moduleName;
        private string _modulePath;
        private bool _allowOpen;
        private FlowWindow _invoiceWindow;
        private bool _isNewInvoice = false;
        private string _title;

        
        #endregion

        #region 初始化

        public InvoiceInfoControl()
        {
            InitializeComponent();
            this.DataContext = this;
        }
        private void SetListBoxData()
        {
            Binding tempBinding;

            tempBinding = new Binding();
            //开票时间
            DatePicker CreateDateTime = (DatePicker)InvoiceInfoDataForm.FindNameInContent("CreateDataTime");
            tempBinding.Path = new PropertyPath("CreateTime");
            tempBinding.Mode = BindingMode.TwoWay;
            CreateDateTime.SetBinding(DatePicker.SelectedDateProperty, tempBinding);
            //开票人
            ComboBox CreateUserID = (ComboBox)InvoiceInfoDataForm.FindNameInContent("CreateUserComboBox");
            CreateUserID.ItemsSource = CommonDataModel.Instance.AllUser;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("CreateUserID");
            tempBinding.Mode = BindingMode.TwoWay;
            CreateUserID.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //收款单位
            ComboBox InstitutionID = (ComboBox)InvoiceInfoDataForm.FindNameInContent("InstitutionComboBox");
            InstitutionID.ItemsSource = CommonDataModel.Instance.Institution;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("InstitutionID");
            tempBinding.Mode = BindingMode.TwoWay;
            InstitutionID.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
      
            //状态
            ComboBox Status = (ComboBox)InvoiceInfoDataForm.FindNameInContent("StatusComboBox");
            Status.ItemsSource = DictionaryModel.Instance.ProjectStatus;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Status");
            tempBinding.Mode = BindingMode.TwoWay;
            Status.SetBinding(ComboBox.SelectedValueProperty,tempBinding);
            //付款单位
            ComboBox PaybleInstitution = (ComboBox)InvoiceInfoDataForm.FindNameInContent("PaybleInstitutionComboBox");
            PaybleInstitution.ItemsSource = CommonDataModel.Instance.Customer;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("PayableInstitutionID");
            tempBinding.Mode = BindingMode.TwoWay;
            PaybleInstitution.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            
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
                    if ((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID != 0)
                        myFileBox.Directory = Path.Combine(this._modulePath, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID.ToString());
                }
            }
        }

        #endregion

        #region 实现IFinanceControl接口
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
            ParentPage.InvoiceDetailItem.IsEnabled = false;
            //如果当前是空数据则直接创建新数据项
            if (InvoiceInfoDataForm.CurrentItem != null)
            {
                //如果还在创建中则不需要再新创建对象
                if ((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID != 0)
                {
                    InvoiceInfoDataForm.CurrentItem = new Fina_Invoice();
                }
            }
            else
            {
                InvoiceInfoDataForm.CurrentItem = new Fina_Invoice();
            }
            ParentPage.FinanceBusyIndicator.IsEnabled = false;
            ParentPage.InvoiceToolbar.DeleteButton.IsEnabled = false;
            ParentPage.InvoiceToolbar.ModifyButton.IsEnabled = false;
            ParentPage.InvoiceToolbar.SaveButton.IsEnabled = true;
            ParentPage.InvoiceToolbar.CreateButton.IsEnabled = false;
            ParentPage.InvoiceDetailItem.IsEnabled = false;
            ParentPage.InvoiceToolbar.CancelButton.IsEnabled = true;
            
            InvoiceInfoDataForm.BeginEdit();
        }

        public void ModifyData()
        {
            if (InvoiceInfoDataForm.CurrentItem != null)
            {
                ParentPage.InvoiceToolbar.DeleteButton.IsEnabled = false;
                ParentPage.InvoiceToolbar.CreateButton.IsEnabled = false;
                InvoiceInfoDataForm.BeginEdit();
            }
        }

        public void SaveData()
        {
            ParentPage.FinanceBusyIndicator.IsBusy = true;
            if (InvoiceInfoDataForm.CurrentItem == null)
            {
                ParentPage.InvoiceToolbar.SaveButton.IsEnabled = false;
            }
            else 
            {
                ParentPage.InvoiceToolbar.SaveButton.IsEnabled = true;
                
            }
            if (InvoiceInfoDataForm.CurrentItem != null)
            {
                (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID = Guid.NewGuid().ToString();
                if ((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID == 0)
                {
                    //新增基本信息

                    if (InvoiceInfoDataForm.ValidateItem())
                    {
                        _financeContext.Fina_Invoices.Add(InvoiceInfoDataForm.CurrentItem as Fina_Invoice);
                    }
                }
                this.InvoiceInfoDataForm.CommitEdit();
                if (InvoiceInfoDataForm.ValidateItem())
                {
                    _financeContext.SubmitChanges(c =>
                    {
                        
                        if (c.IsComplete)
                        {
                            ParentPage.FinanceBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.FinancePage_SaveBasicInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            ParentPage.InvoiceToolbar.DeleteButton.IsEnabled = false;
                            ParentPage.InvoiceToolbar.ModifyButton.IsEnabled = true;
                            myFileBox.Visibility = Visibility.Visible;
                            myFileBox.Directory = Path.Combine(this._modulePath, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID.ToString());
                            _realCollectionID = (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID;
                            ParentPage.InvoiceID = _realCollectionID;
                        }
                        else if (c.HasError)
                        {
                            ParentPage.FinanceBusyIndicator.IsBusy = false;
                            ErrorWindow.CreateNew(c.Error.InnerException);
                        }
                    }, null);
                }
            }
        }

        public bool DeleteData()
        {
            bool isDeleted = false;
            if (InvoiceInfoDataForm.CurrentItem != null)
            {
                Fina_Invoice selectItem = InvoiceInfoDataForm.CurrentItem as Fina_Invoice;
                LoadOperation<Fina_Invoice> lo = _financeContext.Load(this._financeContext.GetFina_InvoiceByIDQuery(selectItem.InvoiceID));
                lo.Completed += (s, ev) =>
                {
                    if (lo.Entities.Count() == 0)
                    {
                        MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.InvoiceListPage_DeleteingBaseInfoItem, selectItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                        if (result == MessageBoxResult.OK)
                        {
                            //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该
                            _financeContext.Fina_Invoices.Remove(selectItem);
                            _financeContext.SubmitChanges(c =>
                            {
                                if (c.IsComplete)
                                {
                                    isDeleted = true;
                                    //_invoiceInfoList.Remove(selectItem);
                                    string strUri = string.Format("/Views/FinanceManagement/InvoiceListPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}", ParentPage.ModuleID, ParentPage.Title, ParentPage.FinanceModulePath, ParentPage.AllowOpen);
                                    ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));

                                }
                            }, null);
                        }
                        else 
                        {
                            return;
                        }
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.InvoiceInfoListPage_BaseInfoReduplicate, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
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
            throw new NotImplementedException();
        }
        public void StartProject()
        {
            //流程控制窗口
            _invoiceWindow = new FlowWindow(ParentPage.ModuleID + _moduleSubID, true, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice));
            _invoiceWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            _invoiceWindow.Show();
        }

        public void SetFlowProject()
        {
            //流程控制窗口
            _invoiceWindow = new FlowWindow(ParentPage.ModuleID + _moduleSubID, false, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice));
            _invoiceWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            _invoiceWindow.Show();
        }
        #endregion



        

        private void InvoiceInfoQuery_Completed(object sender, EventArgs e)
        {

            LoadOperation<Fina_Invoice> result = (LoadOperation<Fina_Invoice>)sender;
            if (result.IsComplete)
            {
                _invoiceInfoList.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    foreach (Fina_Invoice report in result.Entities)
                    {
                        _invoiceInfoList.Add(report);
                    }
                }
                InvoiceCollectionView = new PagedCollectionView(_invoiceInfoList);
                this.DataContext = InvoiceCollectionView;
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }

            try
            {
                LoadOperation<Fina_Invoice> res = (LoadOperation<Fina_Invoice>)sender;
                if (result.IsComplete && result.TotalEntityCount > 0)
                {
                    InvoiceInfoDataForm.CurrentItem = result.Entities.FirstOrDefault();
                    ParentPage.SetInvoiceInfoByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID);
                    SetCurrentFlowControl();
                    if (InvoiceInfoDataForm.CurrentItem != null && _modulePath != null)
                        myFileBox.Directory = Path.Combine(this._modulePath, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID.ToString());
                    //项目为开始
                    if ((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).Status ==
                            (Int16)DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue &&
                        (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).CreateUserID ==
                            WebContext.Current.User.UserID)
                    { 
                        ParentPage.InvoiceToolbar.StartButton.Visibility = Visibility.Visible;
                    }
                }
                else if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex);
            }
        }
        #region 事件处理
        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {

            if (ParentPage.InvoiceID == 0)
            {
                //显示创建
                CreateData();
            }
            else
            {
                SetControlData();
            }       
            
        }
        private void InvoiceInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetListBoxData();
            SetFileBoxData();
            ParentPage.SetInvoiceInfoByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID);
            SetCurrentFlowControl();
            ParentPage.InvoiceToolbar.ModifyButton.IsEnabled = true;

        }
        #endregion

        #region 公共方法

        private void SetControlData()
        {
            LoadOperation<Fina_Invoice> lo = _financeContext.Load(this._financeContext.GetFina_InvoiceinfoByInvoiceIDQuery(_realCollectionID));

            lo.Completed += (s, ev) =>
            {
                IEnumerator<Fina_Invoice> ie = lo.Entities.GetEnumerator();
                if (lo.Entities.Count() > 0)
                {
                    InvoiceInfoDataForm.CurrentItem = lo.Entities.FirstOrDefault();
                    if (InvoiceInfoDataForm.CurrentItem != null && _modulePath != null) {
                        myFileBox.Directory = Path.Combine(this._modulePath, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID.ToString());
                    }
                }
            };

            _realCollectionID = ParentPage.InvoiceID;
            var query = _financeContext.Load(this._financeContext.GetFina_InvoiceinfoByInvoiceIDQuery(_realCollectionID));
            query.Completed += new EventHandler(InvoiceInfoQuery_Completed);
        }

       
        #endregion


        

        //设置当前流程控制
        private void SetCurrentFlowControl()
        {
            _flowContext.GetDealFlowByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID,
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
                         ParentPage.InvoiceToolbar.GotoButton.Visibility = Visibility.Visible;
                         myFileBox.Visibility = Visibility.Visible;
                     }
                 }, null);
        }


        private void FlowWin_Unloaded(object sender, RoutedEventArgs e)
        {
            if ((sender as FlowWindow).IsSuccessStart)
            {
                ParentPage.InvoiceToolbar.StartButton.Visibility = Visibility.Collapsed;
                ParentPage.InvoiceFlowControl.Visibility = Visibility.Visible;
                //启动后更新项目编码和项目名称
                ParentPage.SetInvoiceInfoByTransationGUID(( InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID);
                _isNewInvoice = false;
                SetCurrentFlowControl();
                //当启动成功，开启其他功能tab页面功能
                ParentPage.EnableTabItem();
                ParentPage.InvoiceToolbar.DeleteButton.IsEnabled = false;
            }
            else if ((sender as FlowWindow).IsSuccessGoto)
            {
                ParentPage.InvoiceToolbar.GotoButton.Visibility = Visibility.Collapsed;
                ParentPage.SetInvoiceInfoByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID);
                SetCurrentFlowControl();
            }
            else if ((sender as FlowWindow).IsSuccessBack)
            {
                ParentPage.InvoiceToolbar.GotoButton.Visibility = Visibility.Collapsed;
                ParentPage.SetInvoiceInfoByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID);
                SetCurrentFlowControl();
            }
        }

    }
}
