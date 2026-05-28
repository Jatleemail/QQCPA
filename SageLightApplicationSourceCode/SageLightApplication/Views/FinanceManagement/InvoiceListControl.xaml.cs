using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls;
using SageLightApplication.Helpers;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Views.ProjectManagement;
using System.IO;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class InvoiceListControl : UserControl,INinanceControl
    {
        #region 属性
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        public InvoiceInfoPage ParentPage { get; set; }
        public PagedCollectionView InvoiceDetailView{ get; set; }
        public ObservableCollection<Fina_InvoiceDetail> _inviceDetailList =
            new ObservableCollection<Fina_InvoiceDetail>();
        private INinanceControl _currentTabControl;
        private string _moduleName;
        private string _modulePath;
        private bool _allowOpen;
        #endregion
        public InvoiceListControl()
        {
            InitializeComponent();
        }

        private string _moduleSubID = "002";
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
            Fina_InvoiceDetail received = new Fina_InvoiceDetail();
            _inviceDetailList.Add(received);
            InvoiceDetailDataForm.CurrentIndex = _inviceDetailList.Count - 1;
            InvoiceDetailDataForm.CurrentItem = received;
            ParentPage.InvoiceToolbar.DeleteButton.IsEnabled = false;
            ParentPage.InvoiceItem.IsEnabled=false;
            InvoiceDetailDataForm.BeginEdit();
        }

        public void ModifyData()
        {
            if (InvoiceDetailDataForm.CurrentItem != null)
            {
                ParentPage.InvoiceToolbar.DeleteButton.IsEnabled = false;
                InvoiceDetailDataForm.BeginEdit();
            }
        }


        private void SetInitData()
        {
            //合同列表
            ComboBox contractComboBox = (ComboBox)InvoiceDetailDataForm.FindNameInContent("ContractComboBox");
            contractComboBox.ItemsSource = CommonDataModel.Instance.Contract;
            //开票人员           
            ComboBox CreateUserComboBox = (ComboBox)InvoiceDetailDataForm.FindNameInContent("CreateUserIDComboBox");
            CreateUserComboBox.ItemsSource = CommonDataModel.Instance.AllUser;
        }
        public void SaveData()
        {
            if (InvoiceDetailDataForm.CurrentItem != null)
            {
                DatePicker dateTime = (DatePicker)InvoiceDetailDataForm.FindNameInContent("CreateTime");
                ComboBox CreateUserComboBox = (ComboBox)InvoiceDetailDataForm.FindNameInContent("CreateUserIDComboBox");
                ParentPage.FinanceBusyIndicator.IsBusy = true;
                if ((InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail).InvoiceDetailID == 0)
                {
                    //新增基本信息
                    (InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail).InvoiceID = ParentPage.InvoiceID;
                    (InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail).CreateTime = dateTime.SelectedDate;
                    (InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail).CreateUserID = (int)CreateUserComboBox.SelectedValue;
                    if (InvoiceDetailDataForm.ValidateItem())
                    {
                        _financeContext.Fina_InvoiceDetails.Add(InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail);
                    }
                }
                this.InvoiceDetailDataForm.CommitEdit();
                if (InvoiceDetailDataForm.ValidateItem())
                {
                    _financeContext.SubmitChanges(c =>
                    {
                        if (c.IsComplete)
                        {
                            ParentPage.FinanceBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.FinancePage_SaveBasicInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            ParentPage.InvoiceToolbar.DeleteButton.IsEnabled = true;
                            ParentPage.InvoiceToolbar.CancelButton.IsEnabled = false;
                            myFileBox.Visibility = Visibility.Visible;
                            myFileBox.Directory = Path.Combine(this._modulePath, (InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail).InvoiceDetailID.ToString());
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
            if ((InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail) != null)
            {
                if ((InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail).InvoiceDetailID != 0)
                {
                    Fina_InvoiceDetail select = InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail;
                    _financeContext.Fina_InvoiceDetails.Remove(InvoiceDetailDataForm.CurrentItem as Fina_InvoiceDetail);
                    _financeContext.SubmitChanges(c =>
                    {
                        if (c.IsComplete)
                        {
                            isDeleted = true;
                            InvoiceDetailView.Remove(select);
                        }
                    }, null);
                }
            }
            return isDeleted;
        }

        public void RefreshData()
        {
            var query = _financeContext.Load(this._financeContext.GetFina_InvoiceListByInvoiceIDQuery(ParentPage.InvoiceID));
            query.Completed += new EventHandler(InvoiceDetailQuery_Completed);
            
        }
        public void Cancel()
        {
            throw new NotImplementedException();
        }
        public void Release()
        {
            throw new NotImplementedException();
        }
        public void StartProject()
        {
            _currentTabControl.StartProject();
        }

        public void SetFlowProject()
        {
            _currentTabControl.SetFlowProject();
        }
        #region 事件处理
        private void InvoiceDetailQuery_Completed(object sender, EventArgs e)
        {

            LoadOperation<Fina_InvoiceDetail> result = (LoadOperation<Fina_InvoiceDetail>)sender;
            if (result.IsComplete)
            {
                _inviceDetailList.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    foreach (Fina_InvoiceDetail report in result.Entities)
                    {
                        _inviceDetailList.Add(report);
                    }
                }
                InvoiceDetailView = new PagedCollectionView(_inviceDetailList);
                this.DataContext = InvoiceDetailView;
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }
        #endregion

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            _realCollectionID = ParentPage.InvoiceID;
            //设置模块文件路径
            SetModulePath();
        }

        private void SetModulePath()
        {
            Sys_Module sm = GetSystemModule.GetModuleByModuleID(this.ParentPage.ModuleID + this._moduleSubID);
            if (sm != null)
            {
                this._modulePath = sm.FilePath;
            }
        }

        private void InvoiceDetailDataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshData();
            ParentPage.InvoiceToolbar.CreateButton.IsEnabled = true;
            ParentPage.InvoiceToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
        }

        private void InvoiceDetailDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetInitData();
        }


       
       
    }
}
