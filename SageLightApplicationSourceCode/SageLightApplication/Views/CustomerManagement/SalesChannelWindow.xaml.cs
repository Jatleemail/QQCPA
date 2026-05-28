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
using System.Collections.ObjectModel;
using System.Collections.Generic;
using SageLightApplication.Controls;
using SageLightApplication.Windows;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Views.CustomerManagement
{
    public partial class SalesChannelWindow : ChildWindow
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private SystemDomainContext _sdc = new SystemDomainContext();
        //记录是否初始化完成
        private bool _initialized = false;
        //记录tab在哪个页面
        private string _NowTab = "ChannelTabItem";
        private int _channelID = 0;

        private Visibility _menuVisibility = Visibility.Collapsed;
        /// <summary>
        /// 客户菜单显示选项
        /// </summary>
        public Visibility MenuVisibility
        {
            get { return _menuVisibility; }
            set
            {
                _menuVisibility = value;
                this.myToolbar.Visibility = value;
            }
        }
        private bool isEditor;
        /// <summary>
        /// 当前客户是否可编辑
        /// </summary>
        public bool IsEditor
        {
            get { return isEditor; }
            set { isEditor = value; }
        }
        #region 初始化页面
        public SalesChannelWindow(string moduleID, string name, string path, bool isOpen, int channelID)
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            _moduleID = moduleID;
            _modulePath = path;
            _channelID = channelID;
            _initialized = true;
        }
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
            SetFileBox();
            SetPageData();
            if (_channelID == -1)
            {
                myToolbar_ToolbarAction(myToolbar, new ToolbarEventArgs(Constants.ToolbarAction.Create, string.Empty));
            }
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
            RolosValidation(string.Empty);
        }
        private void RolosValidation(string module)
        {
            string moduleId = this._moduleID;
            var query = _sdc.Load(_sdc.GetSystemMenuQuery(WebContext.Current.User.UserRoles));
            query.Completed += (s, ev) =>
            {
                LoadOperation<Sys_Module> result = (LoadOperation<Sys_Module>)query;
                if (result.TotalEntityCount >= 1)
                {
                    List<Sys_Module> _allSystemModule = new List<Sys_Module>(result.Entities);
                    if (_allSystemModule.SingleOrDefault(it => it.ModuleID == moduleId) != null)
                    {
                        if (IsEditor)
                        {
                            MenuVisibility = System.Windows.Visibility.Visible;
                        }
                        else
                        {
                            MenuVisibility = System.Windows.Visibility.Collapsed;
                        }
                    }
                    else
                    {
                        MenuVisibility = System.Windows.Visibility.Collapsed;
                    }
                }
            };
        }
        private void ChannelDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetChannelDataFieldData();
        }
        #endregion

        #region 设置页面内容
        /// <summary>
        /// 控制菜单控件
        /// </summary>
        /// 
        private void SetToobar()
        {
            switch (_NowTab)
            {
                case "ChannelTabItem":
                    SetToobarInChannel();
                    break;
            }
        }

        private void SetButtonStatus()
        {
            switch (_NowTab)
            {
                case "ChannelTabItem":
                    SetButtonStatusInChannel();
                    break;
            }
        }


        #region 当TAB在渠道时
        private void SetToobarInChannel()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "001");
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
                else
                {
                }
                if (!_userPermissions[1] && !_userPermissions[2])
                {
                    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }

            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInChannel()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            if (this._cdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        /// <summary>
        /// 设置文件控件
        /// </summary>
        private void SetFileBox(string moduleID = null)
        {
            if (string.IsNullOrEmpty(moduleID))
            {
                moduleID = _moduleID;
            }
            myFileBox.ModuleID = moduleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }

        /// <summary>
        /// 设置页面级数据
        /// </summary>
        private void SetPageData()
        {
            if (_channelID != -1)
            {
                List<int> channelIDs = new List<int>();
                channelIDs.Add(_channelID);
                myFileBox.IsEnabled = true;
                var query = _cdc.Load(_cdc.GetCust_ChannelQuery().Where(it=>it.ChannelID==_channelID));
                query.Completed += query_Completed;
            }
            else
            {
                myFileBox.IsEnabled = false;
            }
        }

        void query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Cust_Channel> result = (LoadOperation<Cust_Channel>)sender;
                if (result.IsComplete)
                {
                    IEnumerator<Cust_Channel> ie = result.Entities.GetEnumerator();
                    if (ie.MoveNext())
                    {
                        ChannelDataForm.CurrentItem = ie.Current;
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


        private void SetChannelDataFieldData()
        {
            //设置文件控件初始路径
            Cust_Channel tempppc = (Cust_Channel)ChannelDataForm.CurrentItem;
            _channelID = tempppc.ChannelID;
            SetFileBoxPath(tempppc.ChannelID);

            Binding tempBinding;

            //状态
            ComboBox statusComboBox = (ComboBox)ChannelDataForm.FindNameInContent("statusComboBox");
            statusComboBox.ItemsSource = DictionaryModel.Instance.ChannelStatus;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Status");
            tempBinding.Mode = BindingMode.TwoWay;
            statusComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //组织形式
            ComboBox organizationTypeComboBox = (ComboBox)ChannelDataForm.FindNameInContent("OrganizationTypeComboBox");
            organizationTypeComboBox.ItemsSource = DictionaryModel.Instance.ChannelOrganizationType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("OrganizationType");
            tempBinding.Mode = BindingMode.TwoWay;
            organizationTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //来源
            ComboBox sourceComboBox = (ComboBox)ChannelDataForm.FindNameInContent("SourceComboBox");
            sourceComboBox.ItemsSource = DictionaryModel.Instance.ChannelSource;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Source");
            tempBinding.Mode = BindingMode.TwoWay;
            sourceComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
        }

        #endregion

        #region 页面事件响应

        #region 处理多选
        private void ModifyUserButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Cust_Channel tempCC = ChannelDataForm.CurrentItem as Cust_Channel;
            if (!string.IsNullOrEmpty(tempCC.Sales))
            {
                string[] ids = tempCC.Sales.Split(',');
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
                        tempCC.Sales = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                    }
                };
            userMSW.Show();
        }

        private void ModifyRoleButton_Click(object sender, RoutedEventArgs e)
        {
            //MultiSelectWindow MSW;
            //Cust_Channel tempCC = ChannelDataForm.CurrentItem as Cust_Channel;
            //if (!string.IsNullOrEmpty(tempCC.Role))
            //{
            //    string[] ids = tempCC.Role.Split(',');
            //    object[] idsint = StringArrayToIntArray(ids);
            //    MSW = new MultiSelectWindow(idsint, Constants.MultiSelectItemType.Role);
            //}
            //else
            //{
            //    MSW = new MultiSelectWindow(Constants.MultiSelectItemType.Role);
            //}

            //MSW.Unloaded += (s, te) =>
            //{
            //    MultiSelectWindow tempmsw = s as MultiSelectWindow;
            //    if (tempmsw.DialogResult == true)
            //    {
            //        tempCC.Role = ItemsToString(tempmsw.ItemStatusList);
            //    }
            //};
            //MSW.Show();
        }
        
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
        #endregion

        /// <summary>
        /// 选择了渠道变动的一项
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ChannelGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            DataGrid tempdg = (DataGrid)sender;
            ChannelDataForm.CurrentItem = tempdg.SelectedItem;
        }

        /// <summary>
        /// 触发Toolbar事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            switch (_NowTab)
            {
                case "ChannelTabItem":
                    ToolBarInCP(sender, e);
                    break;
            }
        }

        #region 当TAB在渠道时
        private void ToolBarInCP(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                Cust_Channel tempccp = new Cust_Channel();
                _channelID = -1;
                tempccp.ChannelID = -1;
                tempccp.CreateUserID = WebContext.Current.User.UserID;
                tempccp.CreateTime = DateTime.Now;
                ChannelDataForm.CurrentItem = tempccp;
                ChannelDataForm.BeginEdit();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.ModifyButton.IsEnabled = false;
                myToolbar.DeleteButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (ChannelDataForm.CurrentItem != null)
                {
                    ChannelDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (ChannelDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Cust_Channel tempcc = ChannelDataForm.CurrentItem as Cust_Channel;
                    ChannelSaveData(tempcc);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (ChannelDataForm.CurrentItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.SalesChannelListPage_DeleteingItem, (ChannelDataForm.CurrentItem as Cust_Channel).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        Cust_Channel cc = (ChannelDataForm.CurrentItem as Cust_Channel);
                        _cdc.HasSameNameItem("Cust_Channel", cc.ChannelID, c =>
                        {
                            //if (c.Value)
                            {
                                myBusyIndicator.IsBusy = false;
                                MessageBox.Show(PageStrings.SalesChannelListPage_Reduplicate, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            }
                            //else
                            {
                                //_cdc.Cust_Channels.Remove(cc);
                                //this._cdc.SubmitChanges(ChannelDeleteCallback, null);
                            }
                        }, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                ChannelDataForm.CancelEdit();
                myToolbar.CancelButton.IsEnabled = false;
                SetButtonStatus();
                myToolbar.SaveButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                SetPageData();
                SetButtonStatus();
            }
        }
        #endregion

        #endregion

        #region 页面处理方法

        /// <summary>
        /// 对联系人处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        //private void ChannelQuery_Completed(object sender, EventArgs e)
        //{
        //    try
        //    {
        //        InvokeOperation<List<Cust_Channel>> result = (InvokeOperation<List<Cust_Channel>>)sender;
        //        if (result.IsComplete)
        //        {
        //            ObservableCollection<Cust_Channel> tempppcs = new ObservableCollection<Cust_Channel>();
        //            if (result.Value.Count >= 1)
        //            {
        //                foreach (Cust_Channel tempppc in result.Value.ToList())
        //                {
        //                    tempppcs.Add(tempppc);
        //                }
        //            }
        //            ChannelGrid.ItemsSource = tempppcs;
        //            if (tempppcs.Count > 0)
        //            {
        //                ChannelDataForm.CurrentItem = tempppcs[0];
        //                ChannelGrid.SelectedIndex = 0;
        //            }
        //        }
        //        else if (result.HasError)
        //        {
        //            ErrorWindow.CreateNew(result.Error.InnerException);
        //        }
        //    }
        //    catch (Exception ex)
        //    {
        //        ErrorWindow.CreateNew(ex.InnerException);
        //    }
        //}

        /// <summary>
        /// 设置文件控件目录
        /// </summary>
        private void SetFileBoxPath(int pathID = 0)
        {
            switch (_NowTab)
            {
                case "ChannelTabItem":
                    SetFileBox(_moduleID + "001");
                    myFileBox.Directory = this._modulePath + "\\" + pathID.ToString();
                    break;
            }

        }

        #region 操作渠道方法
        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void ChannelSubmitCallback(SubmitOperation submitOperation)
        {
            myBusyIndicator.IsBusy = false;
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {
                    SetToobar();
                    if (submitOperation.HasError)
                    {
                        MessageBox.Show(submitOperation.Error.Message, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.SalesChannelListPage_SaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        myFileBox.IsEnabled = true;
                        SetPageData();
                    }
                }
            }
        }

        /// <summary>
        /// 删除返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void ChannelDeleteCallback(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {
                    SetToobar();
                    if (submitOperation.HasError)
                    {
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.SalesChannelListPage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        myFileBox.IsEnabled = false;
                        SetPageData();
                    }
                }
                else if (submitOperation.HasError)
                {
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }


        /// <summary>
        /// 保存渠道信息
        /// </summary>
        /// <param name="currentCC"></param>
        private void ChannelSaveData(Cust_Channel currentCC)
        {
            try
            {
                this.ChannelDataForm.CommitEdit();
                if (currentCC.ChannelID == -1)
                {
                    currentCC.CreateTime = DateTime.Now;
                    this._cdc.Cust_Channels.Add(currentCC);
                    this._cdc.SubmitChanges(ChannelSubmitCallback, null);
                }
                else
                {
                    //修改渠道信息
                    this._cdc.SubmitChanges(ChannelSubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.ChannelDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }
        }
        #endregion   

        #endregion
    }
}
