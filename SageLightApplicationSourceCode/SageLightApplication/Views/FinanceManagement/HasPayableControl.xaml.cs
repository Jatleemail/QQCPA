using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Helpers;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using System.ComponentModel;
using System.ServiceModel.DomainServices.Client;
using System.Collections;
using System.Windows.Data;
using System.Collections.ObjectModel;
using SageLightApplication.Assets.Resources;
using System.IO;
using SageLightApplication.Models;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class HasPayableControl : UserControl,INinanceControl
    {
        #region 属性
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        public PayableInfoPage ParentPage { get; set; }
        public PagedCollectionView HasPayableView { get; set; }
        public ObservableCollection<Fina_HasPayable> _hasPayableInfoList =
            new ObservableCollection<Fina_HasPayable>();
        public ObservableCollection<Fina_RealPayable> _realPayableInfoList =
            new ObservableCollection<Fina_RealPayable>();
        private string _moduleName;
        private string _modulePath;
        private bool _allowOpen;
        private bool _isInitialed = false;
        private ComboBox _realTypeComboBox;
        #endregion
        #region 接口实现              
        private string _moduleSubID = "003";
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
            Fina_HasPayable hasPay = new Fina_HasPayable();
            _hasPayableInfoList.Add(hasPay);
            HasPayableDataForm.CurrentIndex = _hasPayableInfoList.Count - 1;
            HasPayableDataForm.CurrentItem = hasPay;
            ParentPage.FinanceToolbar.DeleteButton.IsEnabled = false;
            HasPayableDataForm.BeginEdit();
            ParentPage.FinanceToolbar.CancelButton.Visibility = Visibility.Visible;
            ParentPage.FinanceToolbar.CancelButton.IsEnabled = true;
            ParentPage.RealPayableItem.IsEnabled = false;
            ParentPage.PayableItem.IsEnabled = false;
        }

        public void ModifyData()
        {
            if (HasPayableDataForm.CurrentItem != null)
            {
                HasPayableDataForm.BeginEdit();
                ParentPage.FinanceToolbar.DeleteButton.IsEnabled = false;
                ParentPage.FinanceToolbar.ModifyButton.IsEnabled = false;
                ParentPage.FinanceToolbar.CancelButton.Visibility = Visibility.Visible;
                ParentPage.FinanceToolbar.CancelButton.IsEnabled = true;
                ParentPage.RealPayableItem.IsEnabled = false;
                ParentPage.PayableItem.IsEnabled = false;
            }
            
        }

        public void SaveData()
        {
            ParentPage.FinanceBusyIndicator.IsBusy = true;
            if ((HasPayableDataForm.CurrentItem as Fina_HasPayable).HasPayableID == 0)
            {
                //新增基本信息(HasPayableDataForm.CurrentItem as Fina_HasPayable).RealPayableID = 1
                //获取实付ID
                //ComboBox cmbRealID = HasPayableDataForm.FindNameInContent("RealPayableInfoComboBox") as ComboBox;
                //int RID=Convert.ToInt32( cmbRealID.SelectedValue);
                //(HasPayableDataForm.CurrentItem as Fina_HasPayable).RealPayableID = RID;
                (HasPayableDataForm.CurrentItem as Fina_HasPayable).CreateTime = DateTime.Now;
                (HasPayableDataForm.CurrentItem as Fina_HasPayable).CreateUserID = WebContext.Current.User.UserID;
                //(HasPayableDataForm.CurrentItem as Fina_HasPayable).RealPayableID = _realCollectionID;      
                if (HasPayableDataForm.ValidateItem())
                {
                    _financeContext.Fina_HasPayables.Add(HasPayableDataForm.CurrentItem as Fina_HasPayable);
                }
                else 
                {
                    ParentPage.FinanceBusyIndicator.IsBusy = false;
                }
            }
            this.HasPayableDataForm.CommitEdit();
            if (HasPayableDataForm.ValidateItem())
            {
                _financeContext.SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        ParentPage.FinanceBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.FinancePage_SaveHasPayableInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        ParentPage.FinanceToolbar.DeleteButton.IsEnabled = true;
                        myFileBox.Visibility = Visibility.Visible;
                        ParentPage.FinanceToolbar.CancelButton.IsEnabled = false;
                        myFileBox.Directory = Path.Combine(this._modulePath, (HasPayableDataForm.CurrentItem as Fina_HasPayable).HasPayableID.ToString());
                        ParentPage.RealPayableItem.IsEnabled = true;
                        ParentPage.PayableItem.IsEnabled = true;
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
            if ((HasPayableDataForm.CurrentItem as Fina_HasPayable) != null)
            {
                Fina_HasPayable selectedItem =HasPayableDataForm.CurrentItem as Fina_HasPayable;
                if ((HasPayableDataForm.CurrentItem as Fina_HasPayable).HasPayableID != 0)
                {
                    LoadOperation<Fina_HasPayable> lo = _financeContext.Load(_financeContext.GetFina_HasPayableByRealCollectionIDQuery(selectedItem.HasPayableID));
                    lo.Completed+=(s,ev)=>
                    {
                        if (lo.Entities.Count() > 0)
                        {
                            MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.HasPayableListPage_DeletingItem, selectedItem.HasPayableID), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                            if (result == MessageBoxResult.OK)
                            {
                                _financeContext.Fina_HasPayables.Remove(selectedItem);

                                _financeContext.SubmitChanges(c =>
                                {
                                    if (c.IsComplete)
                                    {
                                        _hasPayableInfoList.Remove(selectedItem);
                                        isDeleted = true;
                                    }
                                }, null);
                            }
                        }
                        else 
                        {
                            MessageBox.Show("系统繁忙！请稍候再试...",OtherStrings.MessageBox_Title,MessageBoxButton.OK);
                        }
                       
                    };               
                }
            }
            return isDeleted; 
        }

        public void RefreshData()
        {
            //var query = _financeContext.Load(this._financeContext.GetFina_HasReceivedByRealCollectionIDQuery(_realCollectionID));
            //query.Completed += new System.EventHandler(HasPayableQuery_Completed); 
        }

        public void Release()
        {
            throw new NotImplementedException();
        }
        public void Cancel()
        {
            HasPayableDataForm.CancelEdit();
            ParentPage.FinanceToolbar.CancelButton.IsEnabled = false;
            ParentPage.FinanceToolbar.CreateButton.IsEnabled = true;
            ParentPage.FinanceToolbar.DeleteButton.IsEnabled = true;
            ParentPage.FinanceToolbar.SaveButton.IsEnabled = false;
            ParentPage.FinanceToolbar.ModifyButton.IsEnabled = true;
            ParentPage.RealPayableItem.IsEnabled = true;
            ParentPage.PayableItem.IsEnabled = true;
           
        }
        private void HasReceivedDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
           
        }
        #endregion
        #region 数据和页面初始化
        public HasPayableControl()
        {
            InitializeComponent();
            CommonDataModel.Instance.InitRealPayableData();
           
        }       
        private void SetModulePath()
        {
            Sys_Module sm = GetSystemModule.GetModuleByModuleID(this.ParentPage.ModuleID + this._moduleSubID);
            if (sm != null)
            {
                this._modulePath = sm.FilePath;
            }
        }

        private void SetInitData()
        {
            //合同列表
            ComboBox contractComboBox = (ComboBox)HasPayableDataForm.FindNameInContent("ContractComboBox");
            contractComboBox.ItemsSource = CommonDataModel.Instance.Contract;
        }
        #endregion
        #region 事件处理
        private void HasPayableQuery_Completed(object sender, EventArgs e)
        {

            LoadOperation<Fina_HasPayable> result = (LoadOperation<Fina_HasPayable>)sender;
            if (result.IsComplete)
            {
                _hasPayableInfoList.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    foreach (Fina_HasPayable report in result.Entities)
                    {
                        _hasPayableInfoList.Add(report);
                    }
                }
                HasPayableView = new PagedCollectionView(_hasPayableInfoList);
                this.DataContext = HasPayableView;
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }
        //查询实付信息事件
        private void RealPayableQuery_Completed(object sender, EventArgs e)
        {

            LoadOperation<Fina_RealPayable> result = (LoadOperation<Fina_RealPayable>)sender;
            if (result.IsComplete)
            {
                _realPayableInfoList.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    foreach (Fina_RealPayable real in result.Entities)
                    {
                        _realPayableInfoList.Add(real);
                    }

                    if (_realTypeComboBox != null)
                    {
                        _realTypeComboBox.ItemsSource = _realPayableInfoList;
                        Binding tempBinding = new Binding();
                        tempBinding.Path = new PropertyPath("RealPayableID");
                        tempBinding.Mode = BindingMode.TwoWay;
                        _realTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                    }
                }
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }    
        private void HasPayableDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

        }
        //dataform数据加载事件
        private void HasPayableDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            //初始化数据
            SetInitData();
            SetListBoxData();
        }
        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (!_isInitialed)
            {
                _realCollectionID = ParentPage.RealCollectionID;
                var query = _financeContext.Load(this._financeContext.GetFina_HasPayableByIDQuery(_realCollectionID));
                query.Completed += new System.EventHandler(HasPayableQuery_Completed);

                LoadOperation<Fina_RealPayable> lo = _financeContext.Load(_financeContext.GetFina_RealPayableByRealCollectionIDQuery(_realCollectionID));
                lo.Completed += new EventHandler(RealPayableQuery_Completed);
                //设置模块文件路径
                SetModulePath();
                _isInitialed = true;
            }
        }
        #endregion

        #region 公共方法

        private void SetListBoxData()
        {
            Binding tempBinding;
            //付款方式
            ComboBox PayableTypeComboBox = (ComboBox)HasPayableDataForm.FindNameInContent("PayableTypeComboBox");
            PayableTypeComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("HasPayableType");
            tempBinding.Mode = BindingMode.TwoWay;
            PayableTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //付款人
            ComboBox cboPayer =(ComboBox)HasPayableDataForm.FindNameInContent("PayerComboBox");
            cboPayer.ItemsSource = CommonDataModel.Instance.AllUser;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("HasPayableToUser");
            tempBinding.Mode = BindingMode.TwoWay;
            cboPayer.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
          
            //实付Combox
            ComboBox RealTypeComboBox = (ComboBox)HasPayableDataForm.FindNameInContent("RealPayableInfoComboBox");

            if (_realPayableInfoList.Count == 0)
            {
                _realTypeComboBox = RealTypeComboBox;

            }
            else
            {
                RealTypeComboBox.ItemsSource = _realPayableInfoList;
                tempBinding = new Binding();
                tempBinding.Path = new PropertyPath("RealPayableID");
                tempBinding.Mode = BindingMode.TwoWay;
                RealTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            }
             
        }
        #endregion


        public void StartProject()
        {
            throw new NotImplementedException();
        }

        public void SetFlowProject()
        {
            throw new NotImplementedException();
        }

    }
}
