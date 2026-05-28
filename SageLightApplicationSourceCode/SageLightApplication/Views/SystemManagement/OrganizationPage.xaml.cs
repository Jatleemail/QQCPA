using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Web.Services;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Helpers;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Web.Models;
using SageLightApplication.Models;
using SageLightApplication.Assets.Resources;
using System.ComponentModel;
using System.Windows.Data;
using System.IO;
using SageLightApplication.Windows;
using SageLightApplication.Lib.Definitions;
using System.Collections.ObjectModel;
using System.Collections.Generic;

namespace SageLightApplication.Views.SystemManagement
{
    public partial class OrganizationPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;           
        private SystemDomainContext _sdc = new SystemDomainContext();
        private OrganizationModel _om { get; set; }

        #region 初始化页面
        public OrganizationPage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            this._om = null;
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

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
            SetFileBox();
            SetPageData();
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
        }

        private void myDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetComboBoxData();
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
        /// 设置文件控件
        /// </summary>
        private void SetFileBox()
        {
            myFileBox.ModuleID = this._moduleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatus()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            myToolbar.CancelButton.IsEnabled = false;
            if (this._sdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }

        /// <summary>
        /// 设置页面级数据
        /// </summary>
        private void SetPageData()
        {
            var query = this._sdc.Load(_sdc.GetOrganizationQuery());
            query.Completed += new EventHandler(Query_Completed);
        }

        /// <summary>
        /// 设置下拉框数据
        /// </summary>
        private void SetComboBoxData()
        {
            ComboBox _typeCB = (ComboBox)myDataForm.FindNameInContent("typeComboBox");
            _typeCB.ItemsSource = DictionaryModel.Instance.OrganizationType;
            ComboBox _institutionCB = (ComboBox)myDataForm.FindNameInContent("institutionComboBox");
            _institutionCB.ItemsSource = CommonDataModel.Instance.Institution;
        }
        #endregion

        #region 页面事件响应
        /// <summary>
        /// 组织树选择方法
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            SetButtonStatus();
            SetDataForm();
        }

        /// <summary>
        /// 触发Toolbar事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                this._om = new Models.OrganizationModel();
                this.myDataForm.CurrentItem = this._om;
                myDataForm.BeginEdit();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.DeleteButton.IsEnabled = false;
                myToolbar.CreateButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (myDataForm.CurrentItem != null)
                {
                    myDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (myDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    OrganizationModel om = myDataForm.CurrentItem as OrganizationModel;
                    this._sdc.HasSameNameItem("organization", om.Name, om.OrganizationID, c =>
                        {
                            if (c.Value)
                            {
                                myBusyIndicator.IsBusy = false;
                                MessageBox.Show(PageStrings.OrganizationPage_ReduplicateName, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            }
                            else
                            {
                                SaveData(om);
                            }
                        }, null);
                }                
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (this.myTreeView.SelectedItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.OrganizationPage_DeleteingItem, (this.myTreeView.SelectedItem as OrganizationModel).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        Sys_Organization so = this._sdc.Sys_Organizations.Single(c => c.OrganizationID == (myTreeView.SelectedItem as OrganizationModel).OrganizationID);
                        this._sdc.Sys_Organizations.Remove(so);
                        this._sdc.SubmitChanges(DeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                myDataForm.CancelEdit();
                SetButtonStatus();
            }
        }        
        #endregion

        #region 页面处理方法
        /// <summary>
        /// 对组织信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Sys_Organization> result = (LoadOperation<Sys_Organization>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        myTreeView.ItemsSource = new Models.OrganizationModel().InitOrganizationData(result.Entities.ToList<Sys_Organization>());
                        myTreeView.UpdateLayout();
                        TreeViewItem root = myTreeView.ItemContainerGenerator.ContainerFromIndex(0) as TreeViewItem;
                        if (root != null)
                        {
                            root.IsExpanded = true;
                            root.IsSelected = true;
                        }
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
        /// 设置选择的组织项数据
        /// </summary>
        private void SetDataForm()
        {
            if (myTreeView.SelectedItem != null)
            {
                myDataForm.CancelEdit();
                myDataForm.CurrentItem = myTreeView.SelectedValue as OrganizationModel;
                myFileBox.Directory = Path.Combine(this._modulePath, (this.myDataForm.CurrentItem as OrganizationModel).OrganizationID.ToString());
            }
        }

        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void SubmitCallback(SubmitOperation submitOperation)
        {
            myBusyIndicator.IsBusy = false;
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {                    
                    MessageBox.Show(PageStrings.OrganizationPage_SaveCompleted,OtherStrings.MessageBox_Title,MessageBoxButton.OK);
                    SetPageData();
                }
                else if (submitOperation.HasError)
                {                    
                    MessageBox.Show(submitOperation.Error.Message, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
            }
        }

        /// <summary>
        /// 删除返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void DeleteCallback(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {                    
                    MessageBox.Show(PageStrings.OrganizationPage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    SetPageData();
                }
                else if (submitOperation.HasError)
                {
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        /// <summary>
        /// 保存组织信息
        /// </summary>
        /// <param name="currentOM"></param>
        private void SaveData(OrganizationModel currentOM)
        {
            try
            {
                Sys_Organization so = new Sys_Organization();
                this.myDataForm.CommitEdit();
                if (string.IsNullOrEmpty(currentOM.OrganizationID))
                {
                    //创建新组织
                    OrganizationModel parentOM = myTreeView.SelectedItem as OrganizationModel;
                    //生成组织代码
                    this._sdc.CreateOrganizatoinID(parentOM.OrganizationID, c =>
                        {
                            so.OrganizationID = c.Value;
                            so.Name = currentOM.Name;
                            so.ShortName = currentOM.ShortName;
                            so.InstitutionID = currentOM.InstitutionID;
                            so.Type = currentOM.Type;
                            so.Leader = currentOM.Leader;
                            so.CreateOrganizationTime = currentOM.CreateOrganizationTime.Date;
                            so.ConnetPerson = currentOM.ConnetPerson;
                            so.Phone = currentOM.Phone;
                            so.Fax = currentOM.Fax;
                            so.ZipCode = currentOM.ZipCode;
                            so.Address = currentOM.Address;
                            so.Description = currentOM.Description;
                            so.Sort = currentOM.Sort;
                            so.ParentOrganizationID = parentOM.OrganizationID;
                            so.CreateUserID = WebContext.Current.User.UserID;

                            this._sdc.Sys_Organizations.Add(so);
                            this._sdc.SubmitChanges(SubmitCallback, null);
                        }, null);
                   
                }
                else
                {
                    //修改组织信息
                    so = this._sdc.Sys_Organizations.Single(c => c.OrganizationID == currentOM.OrganizationID);
                    so.Name = currentOM.Name;
                    so.ShortName = currentOM.ShortName;
                    so.InstitutionID = currentOM.InstitutionID;
                    so.Type = currentOM.Type;
                    so.Leader = currentOM.Leader;
                    so.CreateOrganizationTime = currentOM.CreateOrganizationTime.Date;
                    so.ConnetPerson = currentOM.ConnetPerson;
                    so.Phone = currentOM.Phone;
                    so.Fax = currentOM.Fax;
                    so.ZipCode = currentOM.ZipCode;
                    so.Address = currentOM.Address;
                    so.Description = currentOM.Description;
                    so.Sort = currentOM.Sort;
                    this._sdc.SubmitChanges(SubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.myDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }            
        }

        private void SelectedButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            OrganizationModel tempOrg = myDataForm.CurrentItem as OrganizationModel;
            if (tempOrg.Leader != null)
            {
                string[] ids = tempOrg.Leader.Split(',');
                object[] idsint = StringArrayToIntArray(ids);
                userMSW = new MultiSelectWindow(idsint, Constants.MultiSelectItemType.UserByOrganization);
            }
            else
            {
                userMSW = new MultiSelectWindow(Constants.MultiSelectItemType.UserByOrganization, false);
            }

            userMSW.Unloaded += (s, te) =>
            {
                MultiSelectWindow tempmsw = s as MultiSelectWindow;
                if (tempmsw.DialogResult == true)
                {
                    (myDataForm.CurrentItem as OrganizationModel).Leader = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                }
            };
            userMSW.Show();
        }
        #endregion  
     
        #region 数据列表转换逗号分隔字符串
        private object[] StringArrayToIntArray(string[] stringArray)
        {
            List<object> idslist = new List<object>();
            object[] idsint;
            for (int i = 0; i < stringArray.Length; i++)
            {
                int id = 0;
                int.TryParse(stringArray[i], out id);
                idslist.Add(id);
            }

            idsint = idslist.ToArray();
            return idsint;
        }

        private string ItemsToString(ObservableCollection<MultiSelectItemStatus> items, bool isGetName, string result = "")
        {
            foreach (MultiSelectItemStatus tempis in items)
            {
                if (tempis.Children != null)
                {
                    if (tempis.Children.Count > 0)
                    {
                        result = ItemsToString(tempis.Children, isGetName);
                    }
                }
                if (tempis.IsSelected == true)
                {
                    //判断是否需要转换用户名还是用户ID
                    string tempstr = string.Empty;
                    if (isGetName)
                    {
                        tempstr = tempis.Name;
                    }
                    else
                    {
                        tempstr = tempis.ID.ToString();
                    }
                    if (!result.Equals(""))
                    {
                        result = result + "," + tempstr.ToString();
                    }
                    else
                    {
                        result = tempstr.ToString();
                    }
                }
            }
            return result;
        }
        #endregion
    }
}
