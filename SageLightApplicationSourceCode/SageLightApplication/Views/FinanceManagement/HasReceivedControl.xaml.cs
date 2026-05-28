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
    public partial class HasReceivedControl : UserControl, IFinanceControl
    {
        #region 属性设置
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        public CollectionInfoPage ParentPage { get; set; }
        public PagedCollectionView HasReceivedCollectionView { get; set; }
        public ObservableCollection<Fina_HasReceived> _receivedInfoList =
            new ObservableCollection<Fina_HasReceived>();
        private string _moduleName;
        private string _modulePath;
        private bool _allowOpen;
        #endregion 

        #region 接口实现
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
            Fina_HasReceived received = new Fina_HasReceived();
            _receivedInfoList.Add(received);
            HasReceivedDataForm.CurrentIndex = _receivedInfoList.Count - 1;
            HasReceivedDataForm.CurrentItem = received;
            ParentPage.FinanceToolbar.DeleteButton.IsEnabled = false;
            HasReceivedDataForm.BeginEdit();
        }

        public void ModifyData()
        {
            if (HasReceivedDataForm.CurrentItem != null)
            {
                HasReceivedDataForm.BeginEdit();
            }
        }

        public void SaveData()
        {
            ParentPage.FinanceBusyIndicator.IsBusy = true;
            if ((HasReceivedDataForm.CurrentItem as Fina_HasReceived).HasReceivedID == 0)
            {
                //新增基本信息
                (HasReceivedDataForm.CurrentItem as Fina_HasReceived).CreateTime = DateTime.Now;
                (HasReceivedDataForm.CurrentItem as Fina_HasReceived).CreateUserID = WebContext.Current.User.UserID;
                (HasReceivedDataForm.CurrentItem as Fina_HasReceived).RealCollectionID = _realCollectionID;
                if (HasReceivedDataForm.ValidateItem())
                {
                    _financeContext.Fina_HasReceiveds.Add(HasReceivedDataForm.CurrentItem as Fina_HasReceived);
                }
            }
            this.HasReceivedDataForm.CommitEdit();
            if (HasReceivedDataForm.ValidateItem())
            {
                _financeContext.SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        ParentPage.FinanceBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.FinancePage_SaveBasicInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        ParentPage.FinanceToolbar.DeleteButton.IsEnabled = true;
                        myFileBox.Visibility = Visibility.Visible;
                        myFileBox.Directory = Path.Combine(this._modulePath, (HasReceivedDataForm.CurrentItem as Fina_HasReceived).HasReceivedID.ToString());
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
            if ((HasReceivedDataForm.CurrentItem as Fina_HasReceived) != null)
            {
                if ((HasReceivedDataForm.CurrentItem as Fina_HasReceived).HasReceivedID != 0)
                {
                    MessageBoxResult result = MessageBox.Show(PageStrings.RealCollectionInfoPage_DeleteHasReceiveInfo, OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        _financeContext.Fina_HasReceiveds.Remove(HasReceivedDataForm.CurrentItem as Fina_HasReceived);
                        _financeContext.SubmitChanges(c =>
                            {
                                if (c.IsComplete)
                                {
                                    _receivedInfoList.Remove(HasReceivedDataForm.CurrentItem as Fina_HasReceived);
                                }
                            }, null);
                    }
                }
            }
            return isDeleted;
        }

        public void RefreshData()
        {
         //  var query=this._financeContext.Load()
            var query = _financeContext.Load(this._financeContext.GetFina_HasReceivedByRealCollectionIDQuery(_realCollectionID));
            query.Completed += new System.EventHandler(HasReceivedQuery_Completed);
           
        }

        public void Release()
        {
            throw new NotImplementedException();
        }
        public void Cancel()
        {
            throw new NotImplementedException();
        }
        #endregion

        #region 数据和页面初始化

        public HasReceivedControl()
        {
            InitializeComponent();
        }

        private void SetInitData()
        {
            //合同列表
            ComboBox contractComboBox = (ComboBox)HasReceivedDataForm.FindNameInContent("ContractComboBox");
            contractComboBox.ItemsSource = CommonDataModel.Instance.Contract; 
        }

        private void SetModulePath()
        {
            Sys_Module sm = GetSystemModule.GetModuleByModuleID(this.ParentPage.ModuleID + this._moduleSubID);
            if (sm != null)
            {
                this._modulePath = sm.FilePath;
            }
        }
        #endregion

        #region 事件处理
        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            
            _realCollectionID = ParentPage.RealCollectionID;
            var query = _financeContext.Load(this._financeContext.GetFina_HasReceivedByRealCollectionIDQuery(_realCollectionID));
            query.Completed += new System.EventHandler(HasReceivedQuery_Completed);
            //设置模块文件路径
            SetModulePath();
        }

        private void HasReceivedQuery_Completed(object sender, EventArgs e)
        {
            
            LoadOperation<Fina_HasReceived> result = (LoadOperation<Fina_HasReceived>)sender;
            if (result.IsComplete)
            {
                _receivedInfoList.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    foreach (Fina_HasReceived report in result.Entities)
                    {
                        _receivedInfoList.Add(report);
                    }
                }
                HasReceivedCollectionView = new PagedCollectionView(_receivedInfoList);
                this.DataContext = HasReceivedCollectionView;
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }

        private void HasReceivedDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

        }

        private void HasReceivedDataForm_EditEnded(object sender, DataFormEditEndedEventArgs e)
        {

        }

        //dataform数据加载事件
        private void HasReceivedDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            //初始化数据
            SetInitData();
        }
        #endregion

    }
}
