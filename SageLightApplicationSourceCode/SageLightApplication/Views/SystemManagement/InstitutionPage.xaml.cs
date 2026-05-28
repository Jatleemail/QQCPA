using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Navigation;
using Microsoft.Windows.Data.DomainServices;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Helpers;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;

namespace SageLightApplication.Views.SystemManagement
{
    public partial class InstitutionPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private SystemDomainContext _sdc = new SystemDomainContext();        
        private EntityList<Sys_Institution> _siList;
        public EntityList<Sys_Institution> SIList
        {
            get
            {
                if (this._siList == null)
                {
                    this._siList = new EntityList<Sys_Institution>(
                        this._sdc.Sys_Institutions);
                }
                return this._siList;
            }
        }

        private ObservableCollection<BankAccount> _BankAccounts = new ObservableCollection<BankAccount>();
        private PagedCollectionView _bnkAccountCollectionView;
        public PagedCollectionView BankAccountCollectionView
        {
            get
            {
                if (_bnkAccountCollectionView == null)
                {
                    this._bnkAccountCollectionView = new PagedCollectionView(this._BankAccounts);
                }
                return _bnkAccountCollectionView;
            }
        }
        //记录tab在哪个页面
        private string _NowTab = "BaseInfoTabItem";
        #region 初始化页面
        public InstitutionPage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction +=new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            this.DataContext = this;
        }
        
        // 当用户导航到此页面时执行。
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            if (!WebContext.Current.User.IsAuthenticated)
            {
                //未经验证用户身份
                this.NavigationService.Navigate(new Uri("/Views/DefaultPage.xaml", UriKind.Relative));
            }
            else
            {
                //已验证用户身份
                if (this.NavigationContext.QueryString.ContainsKey("ID"))
                    this._moduleID = this.NavigationContext.QueryString["ID"];

                if (this.NavigationContext.QueryString.ContainsKey("Name"))
                    this.Title = this.NavigationContext.QueryString["Name"];

                if (this.NavigationContext.QueryString.ContainsKey("Path"))
                    this._modulePath = this.NavigationContext.QueryString["Path"];

                if(this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;                
            }
        }

        private void Page_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            SetToobar();
            SetFileBox();
            SetPageData();
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
        }
        #endregion

        #region 设置页面内容
        /// <summary>
        /// 控制菜单控件
        /// </summary>
        private void SetToobar()
        {
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions.Length > 0)
            {
                if (!_userPermissions[1])
                {
                    //无新增权限
                    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[2])
                {
                    //无修改权限
                    myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[3])
                {
                    //无删除权限
                    myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
                }

                if (!_userPermissions[1] && !_userPermissions[2])
                {
                    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }
            //隐藏操作按钮
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;

            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatus()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            myDataForm.AutoEdit = false;
            myBusyIndicator.IsBusy = false;
        }

        /// <summary>
        /// 设置文件控件
        /// </summary>
        private void SetFileBox()
        {
            myFileBox.ModuleID = this._moduleID;            
            myFileBox.AllowFileOpen = this._allowOpen;
        }
        
        /// <summary>
        /// 加载页面数据
        /// </summary>
        private void SetPageData()
        {
            var query = this._sdc.Load(_sdc.GetInstitutionQuery());
            query.Completed += new EventHandler(Query_Completed);
            
        }
        #endregion

        #region 触发页面事件
        /// <summary>
        /// 在列表中选择不同的机构
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            myDataForm.CancelEdit();
            if (myDataForm.IsItemValid)
            {
                SetButtonStatus();
                if (this.myList.SelectedItem != null)
                {
                    Sys_Institution sys_org = this.myList.SelectedItem as Sys_Institution;
                    myDataForm.CurrentItem = sys_org;
                    myFileBox.Directory = Path.Combine(this._modulePath, (this.myList.SelectedItem as Sys_Institution).InstitutionID.ToString());
                    #region 加载账户信息
                    _sdc.GetBankAccountsByOrgID(sys_org.InstitutionID, lo => {
                        if (lo.IsComplete)
                        {
                            _BankAccounts.Clear();
                            foreach (BankAccount bankaccount in lo.Value)
                            {
                                _BankAccounts.Add(bankaccount);
                            }
                            AccountGrid.ItemsSource = BankAccountCollectionView;
                            AccountDataForm.CurrentItem = BankAccountCollectionView;
                        }
                    }, null);
                    #endregion
                }
            }
            else
            {
                MessageBox.Show(PageStrings.InstitutionPage_ValidationMessage, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
            }
        }
        #endregion

        #region 事件处理方法
        /// <summary>
        /// 触发Toolbar事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            switch (_NowTab)
            {
                case "BaseInfoTabItem":
                    ToolBarInBaseInf(sender, e);
                    break;
                case "AccountTabItem":
                    ToolBarInAccountInfo(sender, e);
                    break;
            }
        }


        private void ToolBarInBaseInf(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                myDataForm.CancelEdit();
                myDataForm.BeginEdit();
                myDataForm.AutoEdit = true;
                myDataForm.CurrentItem = new Sys_Institution();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.DeleteButton.IsEnabled = false;
                myToolbar.ModifyButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                myDataForm.CancelEdit();
                myDataForm.BeginEdit();
                myDataForm.AutoEdit = true;
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (this.myDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    SaveData();
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (this.myList.SelectedItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.InstitutionPage_DeleteingItem, (this.myList.SelectedItem as Sys_Institution).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        myBusyIndicator.IsBusy = true;
                        this._siList.Remove(this.myList.SelectedItem as Sys_Institution);
                        this._sdc.SubmitChanges(DeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                myDataForm.CancelEdit();
                if (this._sdc.HasChanges) this._sdc.RejectChanges();
                SetButtonStatus();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myDataForm.CancelEdit();
                if (this._sdc.HasChanges) this._sdc.RejectChanges();
                SetPageData();
                SetButtonStatus();
            }
        }

        private void ToolBarInAccountInfo(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                AccountDataForm.CancelEdit();
                AccountDataForm.BeginEdit();
                AccountDataForm.AutoEdit = true;
                AccountDataForm.CurrentItem = new BankAccount();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.DeleteButton.IsEnabled = false;
                myToolbar.ModifyButton.IsEnabled = false;
                sampleExpander.IsExpanded = true;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                AccountDataForm.CancelEdit();
                AccountDataForm.BeginEdit();
                AccountDataForm.AutoEdit = true;
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                sampleExpander.IsExpanded = true;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (this.AccountDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    SaveBankAccountData();
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (this.myList.SelectedItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.InstitutionPage_DeleteingItem, (this.myList.SelectedItem as Sys_Institution).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        DeleteBankAccountData();
                        sampleExpander.IsExpanded = false;
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                AccountDataForm.CancelEdit();
                if (this._sdc.HasChanges) this._sdc.RejectChanges();
                SetButtonStatus();
                sampleExpander.IsExpanded = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                AccountDataForm.CancelEdit();
                if (this._sdc.HasChanges) this._sdc.RejectChanges();
                SetPageData();
                SetButtonStatus();
                sampleExpander.IsExpanded = false;
            }
        }
        private void DeleteBankAccountData()
        {
            BankAccount cc = AccountGrid.SelectedItem as BankAccount;
            myBusyIndicator.IsBusy = true;
            _sdc.BankAccounts.Remove(cc);
            _sdc.SubmitChanges();
        }
        private void SaveBankAccountData()
        {
            try
            {
                BankAccount currentItem = this.AccountDataForm.CurrentItem as BankAccount;
                if (this.myList.SelectedItem != null)
                {
                    Sys_Institution sys_org = this.myList.SelectedItem as Sys_Institution;
                    currentItem.InstitutionID = sys_org.InstitutionID;
                    currentItem.CreateTime = System.DateTime.Now;
                    currentItem.CreateUser = WebContext.Current.User.UserID;
                    currentItem.Status = 0;
                    AccountDataForm.CommitEdit();
                    _BankAccounts.Add(currentItem);
                    _sdc.BankAccounts.Add(currentItem);
                    _sdc.SubmitChanges();
                }
                myBusyIndicator.IsBusy = false; 
                MessageBox.Show(PageStrings.InstitutionPage_SaveSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                SetButtonStatus();
                AccountDataForm.CancelEdit();
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Sys_Institution> result = (LoadOperation<Sys_Institution>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        this._siList.Source = result.Entities;
                        myList.UpdateLayout();
                        myList.SelectedIndex = 0;
                    }
                }
                else if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        /// <summary>
        /// 保存提交的数据
        /// </summary>
        private void SaveData()
        {
            try
            {

                Sys_Institution currentItem = this.myDataForm.CurrentItem as Sys_Institution;
                this._sdc.HasSameNameItem("Institution", currentItem.Name.Trim(), currentItem.InstitutionID.ToString(), c =>
                {
                    if (c.Value)
                    {
                        myBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.InstitutionPage_ReduplicateName, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                    else
                    {
                        if (currentItem.InstitutionID == 0)
                        {
                            currentItem.CreateUserID = WebContext.Current.User.UserID;
                            this.myDataForm.CommitEdit();
                            this._siList.Add(currentItem);
                        }
                        else
                        {
                            myDataForm.CommitEdit();
                        }

                        if (_sdc.HasChanges)
                        {
                            this._sdc.SubmitChanges(SubmitCallback, null);
                        }
                        else
                        {
                            AccountDataForm.CancelEdit();
                            myBusyIndicator.IsBusy = false;
                        }
                    }
                }, null);
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }        

        /// <summary>
        /// 保存机构信息的返回信息
        /// </summary>
        /// <param name="submitOperation"></param>
        private void SubmitCallback(SubmitOperation submitOperation)
        {
            myBusyIndicator.IsBusy = false;
            if (submitOperation.IsComplete)
            {   
                MessageBox.Show(PageStrings.InstitutionPage_SaveSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                SetButtonStatus();
                myFileBox.Directory = Path.Combine(this._modulePath, (this.myList.SelectedItem as Sys_Institution).InstitutionID.ToString());
                AccountDataForm.CancelEdit();
            }
            else if (submitOperation.HasError)
            {                
                MessageBox.Show(submitOperation.Error.Message, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
            }
        }        

        /// <summary>
        /// 删除操作返回信息
        /// </summary>
        /// <param name="submitOperation"></param>
        private void DeleteCallback(SubmitOperation submitOperation)
        {
            if (submitOperation.IsComplete)
            {   
                MessageBox.Show(PageStrings.InstitutionPage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                if (myList.Items.Count >= 1)
                {
                    this.myList.SelectedIndex = 0;
                    myFileBox.Directory = Path.Combine(this._modulePath, (this.myList.SelectedItem as Sys_Institution).InstitutionID.ToString());
                }
            }
            else if (submitOperation.HasError)
            {
                ErrorWindow.CreateNew(submitOperation.Error.Message);
            }
        }
        #endregion

        private void EditStatus_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (this.AccountGrid.SelectedItem != null)
            {
                BankAccount bank = (BankAccount)this.AccountGrid.SelectedItem;
                if (bank.Status == 0)
                {
                    bank.Status = 1;
                }
                else if (bank.Status == 1)
                {
                    bank.Status = 0;
                }
                _sdc.CustomerUpdateBankAccount(bank, lo => {
                    if (lo.Value!=null && lo.IsComplete)
                    {
                        if (lo.Value == 0)
                        {
                            MessageBox.Show("未能保存更改！");
                        }
                        else
                        {
                            if (bank.Status == 0)
                            {
                                MessageBox.Show("该账户已禁用！");
                            }
                            else if (bank.Status == 1)
                            {
                                MessageBox.Show("该账户已启用！");
                            }
                        }
                    }
                }, null);
            }
        }

        private void ProjectTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            TabControl temptc = (TabControl)sender;
            if (temptc != null)
            {
                TabItem nowTabItem = (TabItem)temptc.SelectedItem;
                if (nowTabItem != null)
                {
                    MessageBoxResult result;
                    if (myToolbar != null)
                    {
                        if (myToolbar.SaveButton.IsEnabled == true)
                        {
                            result = MessageBox.Show(OtherStrings.TabChanged_NeedSave, OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                        }
                        else
                        {
                            result = MessageBoxResult.OK;
                        }
                        if (result == MessageBoxResult.OK)
                        {
                            _NowTab = nowTabItem.Name;
                            SetToobar();
                            //选项卡改变如正在修改数据放弃数据改动
                            myDataForm.CancelEdit();
                            AccountDataForm.CancelEdit();
                        }
                        else
                        {
                            foreach (TabItem temp in temptc.Items)
                            {
                                if (temp.Name.Equals(_NowTab))
                                {
                                    temp.IsSelected = true;
                                    break;
                                }
                            }
                        }
                    }
                }
                else
                {
                    return;
                }
            }
        }

        private void AccountGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            sampleExpander.IsExpanded = true;
        }
        ProcedureDomainContext pdc = new ProcedureDomainContext();
        private void Image_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (this.AccountGrid.SelectedItem != null)
            {
                BankAccount bank = (BankAccount)this.AccountGrid.SelectedItem;
                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.InstitutionPage_DeleteBankAccount, bank.AccountName), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                 if (result == MessageBoxResult.OK)
                 {
                     pdc.DeleteProcedure("BankAccount", bank.AccountID, " and AccountID=" + bank.AccountID, lo => {
                         if (lo.IsComplete)
                         {
                             if (lo.Value)
                             {
                                 BankAccountCollectionView.Remove(bank);
                                 MessageBox.Show(string.Format(PageStrings.InstitutionPage_AccountDeleteSuccess, bank.AccountName));
                             }
                             else
                             {
                                 MessageBox.Show(string.Format(PageStrings.InstitutionPage_AccountDeleteWaring, bank.AccountName));
                             }
                         }
                     }, null);
                 }
            }
        }
    }
}
