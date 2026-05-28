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
    public partial class RealPayableControl : UserControl,INinanceControl
    {
        #region 属性
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        public PayableInfoPage ParentPage { get; set; }
        public PagedCollectionView RealPayableView { get; set; }
        public ObservableCollection<Fina_RealPayable> _realPayableInfoList =
            new ObservableCollection<Fina_RealPayable>();
        private string _moduleName;
        private string _modulePath;
        private bool _allowOpen;
        private FlowWindow _realPaybleWindow;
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
            Fina_RealPayable realPay = new Fina_RealPayable();
            _realPayableInfoList.Add(realPay);
            RealPayableDataForm.CurrentIndex = _realPayableInfoList.Count - 1;
            RealPayableDataForm.CurrentItem = realPay;
            ParentPage.FinanceToolbar.DeleteButton.IsEnabled = false;
            RealPayableDataForm.BeginEdit();
            ParentPage.FinanceToolbar.CancelButton.Visibility = Visibility.Visible;
            ParentPage.FinanceToolbar.CancelButton.IsEnabled = true;
            ParentPage.FinanceToolbar.CreateButton.IsEnabled = false;
            ParentPage.FinanceToolbar.SaveButton.IsEnabled = true;
            ParentPage.PayableItem.IsEnabled = false;
            ParentPage.HasPayableItem.IsEnabled = false;
        }       
        public void SaveData()
        {
            ParentPage.FinanceBusyIndicator.IsBusy = true;
            if ((RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID == 0)
            {
                //新增基本信息
                (RealPayableDataForm.CurrentItem as Fina_RealPayable).CreateTime = DateTime.Now;
                (RealPayableDataForm.CurrentItem as Fina_RealPayable).CreateUserID = WebContext.Current.User.UserID;
                (RealPayableDataForm.CurrentItem as Fina_RealPayable).PayableID = _realCollectionID;
                if (RealPayableDataForm.ValidateItem())
                {
                    _financeContext.Fina_RealPayables.Add(RealPayableDataForm.CurrentItem as Fina_RealPayable);
                }
            }
            else
            {
                ParentPage.FinanceBusyIndicator.IsBusy = false;
            }
            this.RealPayableDataForm.CommitEdit();
            if (RealPayableDataForm.ValidateItem())
            {
                _financeContext.SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        ParentPage.FinanceBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.FinancePage_SaveRealPayableInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        ParentPage.FinanceToolbar.DeleteButton.IsEnabled = true;
                        myFileBox.Visibility = Visibility.Visible;
                        myFileBox.Directory = Path.Combine(this._modulePath, (RealPayableDataForm.CurrentItem as Fina_RealPayable).PayableID.ToString());
                        //保存按钮、取消、禁用
                        ParentPage.FinanceToolbar.SaveButton.IsEnabled = false;
                        ParentPage.FinanceToolbar.CancelButton.IsEnabled = false;
                        //新建、修改、
                        ParentPage.FinanceToolbar.CreateButton.IsEnabled = true;
                        ParentPage.FinanceToolbar.ModifyButton.IsEnabled = true;
                        //启用已付TabItem
                        ParentPage.HasPayableItem.IsEnabled = true;
                        _realCollectionID = (RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID;
                        //this.ParentPage.RealCollectionID = _realCollectionID;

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
            if ((RealPayableDataForm.CurrentItem as Fina_RealPayable) != null)
            {
                if ((RealPayableDataForm.CurrentItem as Fina_RealPayable).PayableID != 0)
                {
                    Fina_RealPayable selected = RealPayableDataForm.CurrentItem as Fina_RealPayable;
                    LoadOperation<Fina_HasPayable> lo = _financeContext.Load(_financeContext.GetFina_HasPayableByRealPayable_realPayableIDQuery(selected.RealPayableID));
                    lo.Completed += (s, ev) =>
                    {
                        if (lo.Entities.Count() == 0)
                        {
                            MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.RealPayableListPage_DeletingItem, selected.RealPayableID), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                            if (result == MessageBoxResult.OK)
                            {
                                _financeContext.Fina_RealPayables.Remove(RealPayableDataForm.CurrentItem as Fina_RealPayable);

                                _financeContext.SubmitChanges(c =>
                                {
                                    if (c.IsComplete)
                                    {
                                        _realPayableInfoList.Remove(selected);
                                        isDeleted = true;
                                    }
                                }, null);
                            }
                        }
                        else
                        {
                            MessageBox.Show(PageStrings.FinancePage_DeleteRealPayableInfo, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                    };
                }
                
            }
            return isDeleted;
        }
        public void ModifyData()
        {
            if (RealPayableDataForm.CurrentItem != null)
            {
                RealPayableDataForm.BeginEdit();
                ParentPage.FinanceToolbar.DeleteButton.IsEnabled = false;
                ParentPage.FinanceToolbar.ModifyButton.IsEnabled = false;
                ParentPage.FinanceToolbar.CancelButton.Visibility = Visibility.Visible;
                ParentPage.FinanceToolbar.CancelButton.IsEnabled = true;
                ParentPage.FinanceToolbar.SaveButton.IsEnabled = true;
                ParentPage.PayableItem.IsEnabled = false;
                ParentPage.HasPayableItem.IsEnabled = false;
            }
        }
        public void RefreshData()
        {
            var query = _financeContext.Load(this._financeContext.GetFina_RealPayableByRealCollectionIDQuery(_realCollectionID));
            query.Completed += new System.EventHandler(RealPayableQuery_Completed);
        }

        public void Release()
        {
            throw new NotImplementedException();
        }
        public void Cancel()
        {
            RealPayableDataForm.CancelEdit();
            ParentPage.FinanceToolbar.CancelButton.IsEnabled = false;
            ParentPage.FinanceToolbar.CreateButton.IsEnabled = true;
            ParentPage.FinanceToolbar.DeleteButton.IsEnabled = true;
            ParentPage.FinanceToolbar.ModifyButton.IsEnabled = true;
            ParentPage.PayableItem.IsEnabled = true;
            ParentPage.HasPayableItem.IsEnabled = true;
        }
        #endregion
        #region 数据和页面初始化
        public RealPayableControl()
        {
            InitializeComponent();
            //CommonDataModel.Instance.InitInstitutionData();
        }
        private void SetInitData()
        {
            //机构列表
            ComboBox institutionComBox = (ComboBox)RealPayableDataForm.FindNameInContent("InstitutionComBox");
            institutionComBox.ItemsSource = CommonDataModel.Instance.Institution;
        }
        private void SetListBoxData()
        {
            Binding tempBinding;
            //收款方式
            ComboBox PayableTypeComboBox = (ComboBox)RealPayableDataForm.FindNameInContent("PayableTypeComboBox");
            PayableTypeComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("RealPayableType");
            tempBinding.Mode = BindingMode.TwoWay;
            PayableTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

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
            var query = _financeContext.Load(this._financeContext.GetFina_RealPayableByRealCollectionIDQuery(_realCollectionID));
            query.Completed += new System.EventHandler(RealPayableQuery_Completed);
            //设置模块文件路径
            SetModulePath();
        }
        private void RealPayableQuery_Completed(object sender, EventArgs e)
        {

            LoadOperation<Fina_RealPayable> result = (LoadOperation<Fina_RealPayable>)sender;
            if (result.IsComplete)
            {
                _realPayableInfoList.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    foreach (Fina_RealPayable report in result.Entities)
                    {
                        _realPayableInfoList.Add(report);
                    }
                }
                RealPayableView = new PagedCollectionView(_realPayableInfoList);
                this.DataContext = RealPayableView;
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }
        private void RealPayableDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetInitData();
            SetListBoxData();
        }
        private void RealPayableDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

        }
        private void RealPayableDataForm_EditEnded(object sender, DataFormEditEndedEventArgs e)
        {

        }
        #endregion
        #region 公共方法
        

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
