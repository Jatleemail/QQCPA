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
    public partial class RealCollectionControl : UserControl,IFinanceControl
    {
        #region 属性
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        public CollectionInfoPage ParentPage { get; set; }
        private string _moduleName;
        private string _modulePath;
        private bool _allowOpen;
        #endregion

        #region 初始化

        public RealCollectionControl()
        {
            InitializeComponent();
            this.DataContext = this;
        }
        private void SetListBoxData()
        {
            Binding tempBinding;
            //收款方式
            ComboBox receiveTypeComboBox = (ComboBox)RealCollectionDataForm.FindNameInContent("ReceiveTypeComboBox");
            receiveTypeComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("RealCollectionType");
            tempBinding.Mode = BindingMode.TwoWay;
            receiveTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //客户列表
            ComboBox custComboBox = (ComboBox)RealCollectionDataForm.FindNameInContent("CustComboBox");
            custComboBox.ItemsSource = CommonDataModel.Instance.Customer;
            //机构列表            
            ComboBox institutionComboBox = (ComboBox)RealCollectionDataForm.FindNameInContent("InstitutionComboBox");
            institutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;           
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
                    if ((RealCollectionDataForm.CurrentItem as Fina_RealCollection).RealCollectionID != 0)
                        myFileBox.Directory = Path.Combine(this._modulePath, (RealCollectionDataForm.CurrentItem as Fina_RealCollection).RealCollectionID.ToString());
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
            if (RealCollectionDataForm.CurrentItem != null)
            {
                //如果还在创建中则不需要再新创建对象
                if ((RealCollectionDataForm.CurrentItem as Fina_RealCollection).RealCollectionID != 0)
                {
                    RealCollectionDataForm.CurrentItem = new Fina_RealCollection();
                }
            }
            else
            {
                RealCollectionDataForm.CurrentItem = new Fina_RealCollection();
            }
            ParentPage.FinanceToolbar.DeleteButton.IsEnabled = false;
            ParentPage.FinanceToolbar.ModifyButton.IsEnabled = false;
            RealCollectionDataForm.BeginEdit();
        }

        public void ModifyData()
        {
            if (RealCollectionDataForm.CurrentItem != null)
            {
                RealCollectionDataForm.BeginEdit();
                
            }
        }

        public void SaveData()
        {
            ParentPage.FinanceBusyIndicator.IsBusy = true;
            if ((RealCollectionDataForm.CurrentItem as Fina_RealCollection).RealCollectionID == 0)
            {
                //新增基本信息
                (RealCollectionDataForm.CurrentItem as Fina_RealCollection).CreateTime = DateTime.Now;
                (RealCollectionDataForm.CurrentItem as Fina_RealCollection).CreateUserID = WebContext.Current.User.UserID;
                if (RealCollectionDataForm.ValidateItem())
                {
                    _financeContext.Fina_RealCollections.Add(RealCollectionDataForm.CurrentItem as Fina_RealCollection);
                }
            }
            this.RealCollectionDataForm.CommitEdit();
            if (RealCollectionDataForm.ValidateItem())
            {
                _financeContext.SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        ParentPage.FinanceBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.FinancePage_SaveBasicInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        ParentPage.FinanceToolbar.DeleteButton.IsEnabled = true;
                        myFileBox.Visibility = Visibility.Visible;
                        myFileBox.Directory = Path.Combine(this._modulePath, (RealCollectionDataForm.CurrentItem as Fina_RealCollection).RealCollectionID.ToString());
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
            if ((RealCollectionDataForm.CurrentItem as Fina_RealCollection) != null)
            {
                Fina_RealCollection selectItem = RealCollectionDataForm.CurrentItem as Fina_RealCollection;
                this._financeContext.HasFina_HasReceiveds(selectItem.RealCollectionID, h =>
                {
                    if (h.IsComplete && !h.Value)
                    {
                        MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.RealCollectionInfoPage_DeleteInfo, selectItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                        if (result == MessageBoxResult.OK)
                        {
                            _financeContext.Fina_RealCollections.Remove(selectItem);
                            _financeContext.SubmitChanges(c =>
                            {
                                if (c.IsComplete)
                                {
                                    isDeleted = true;
                                    string strUri = string.Format("/Views/FinanceManagement/RealCollectionListPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}", ParentPage.ModuleID, ParentPage.Title, ParentPage.FinanceModulePath, ParentPage.AllowOpen);
                                    ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                                }
                            }, null);
                        }
                    }
                }, null);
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

        private void RealCollectionDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetListBoxData();
            SetFileBoxData();
        }
        #endregion

        #region 公共方法 

        private void SetControlData()
        {
            LoadOperation<Fina_RealCollection> lo = _financeContext.Load(this._financeContext.GetFina_RealCollectionByRealCollectionIDQuery(_realCollectionID));
           
            lo.Completed += (s, ev) =>
            {
                IEnumerator<Fina_RealCollection> ie = lo.Entities.GetEnumerator();
                if (lo.Entities.Count() > 0)
                {
                    RealCollectionDataForm.CurrentItem = lo.Entities.FirstOrDefault();
                    if (RealCollectionDataForm.CurrentItem != null && _modulePath != null)
                        myFileBox.Directory = Path.Combine(this._modulePath, (RealCollectionDataForm.CurrentItem as Fina_RealCollection).RealCollectionID.ToString());
                }
            };
        }
        #endregion

    }
}
