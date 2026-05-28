using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Helpers;
using Microsoft.Windows.Data.DomainServices;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Models;

namespace SageLightApplication.Views.SystemManagement
{
    public partial class RolePage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private SystemDomainContext _sdc = new SystemDomainContext();
        private EntityList<Sys_Role> _soList;
        public EntityList<Sys_Role> SOList
        {
            get
            {
                if (this._soList == null)
                {
                    this._soList = new EntityList<Sys_Role>(
                        this._sdc.Sys_Roles);
                }
                return this._soList;
            }
        }

        #region 初始化页面
        public RolePage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            this.DataContext = this;
        }
        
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

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;
            }
        }
        
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();            
            SetPageData();
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
        }

        private void myDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            ComboBox _categoryCB = (ComboBox)myDataForm.FindNameInContent("categoryComboBox");
            _categoryCB.ItemsSource = DictionaryModel.Instance.RoleCategory;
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
        /// 加载页面数据
        /// </summary>
        private void SetPageData()
        {
            var query = this._sdc.Load(_sdc.GetSys_RoleQuery());
            query.Completed += new EventHandler(Query_Completed);            
        }
        #endregion

        #region 触发页面事件
        /// <summary>
        /// 触发Toolbar事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                if (myDataForm.IsItemChanged) myDataForm.CancelEdit();
                myDataForm.BeginEdit();
                myDataForm.AutoEdit = true;
                myDataForm.CurrentItem = new Sys_Role();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.DeleteButton.IsEnabled = false;
                myToolbar.ModifyButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (myDataForm.IsItemChanged) myDataForm.CancelEdit();
                myDataForm.BeginEdit();
                myDataForm.AutoEdit = true;
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.DeleteButton.IsEnabled = false;
                myToolbar.CreateButton.IsEnabled = false;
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
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.RolePage_DeleteingItem, (this.myList.SelectedItem as Sys_Role).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        myBusyIndicator.IsBusy = true;
                        this._soList.Remove(this.myList.SelectedItem as Sys_Role);
                        this._sdc.SubmitChanges(DeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                if (myDataForm.IsItemChanged) myDataForm.CancelEdit();
                if (this._sdc.HasChanges) this._sdc.RejectChanges();
                SetButtonStatus();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                if (myDataForm.IsItemChanged) myDataForm.CancelEdit();
                if (this._sdc.HasChanges) this._sdc.RejectChanges();
                SetPageData();
                SetButtonStatus();
            }
        }       

        /// <summary>
        /// 在列表中选择不同的机构
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            SetButtonStatus();

            if (this.myList.SelectedItem != null)
            {
                myDataForm.CurrentItem = this.myList.SelectedItem as Sys_Role;                
            }
        }
        #endregion

        #region 页面方法处理
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Sys_Role> result = (LoadOperation<Sys_Role>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        this._soList.Source = result.Entities;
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
                Sys_Role currentItem = this.myDataForm.CurrentItem as Sys_Role;
                this._sdc.HasSameNameItem("Role", currentItem.Name.Trim(), currentItem.RoleID.ToString(), c =>
                {
                    if (c.Value)
                    {
                        myBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.InstitutionPage_ReduplicateName, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                    else
                    {
                        if (currentItem.RoleID == 0)
                        {
                            currentItem.CreateUserID = WebContext.Current.User.UserID;
                            this.myDataForm.CommitEdit();
                            this._soList.Add(currentItem);
                        }
                        else
                        {
                            myDataForm.CommitEdit();
                        }

                        if (_sdc.HasChanges)
                            this._sdc.SubmitChanges(SubmitCallback, null);
                        else
                            myBusyIndicator.IsBusy = false;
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
                MessageBox.Show(PageStrings.RolePage_SaveSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                SetButtonStatus();                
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
                MessageBox.Show(PageStrings.RolePage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                if (myList.Items.Count >= 1)
                {
                    this.myList.SelectedIndex = 0;                    
                }
            }
            else if (submitOperation.HasError)
            {
                ErrorWindow.CreateNew(submitOperation.Error.Message);
            }
        }
        #endregion
    }
}
