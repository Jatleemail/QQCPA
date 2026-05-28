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

namespace SageLightApplication.Views.PersonnelManagement
{
    public partial class ReportListPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;           
        private SystemDomainContext _sdc = new SystemDomainContext();
        private PersonnelModel _um { get; set; }

        #region 初始化页面
        public ReportListPage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            this._um = null;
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
            SetPageData();
        }

        private void myDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetDataFieldData();
            //myDataForm.AutoEdit = false;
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
            }
            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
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
            var query = this._sdc.Load(_sdc.GetSys_UserQuery());
            query.Completed += new EventHandler(Query_Completed);
        }

        /// <summary>
        /// 设置数据
        /// </summary>
        private void SetDataFieldData()
        {
            TreeView attendanceDateTreeView = (TreeView)myDataForm.FindNameInContent("DateTreeView");

            List<DateTree> tempdts = new List<DateTree>();
            DateTime tempdate = DateTime.Parse("2010-1-1");
            DateTime expdate = DateTime.Parse("2011-12-24");// DateTime.Now;
            List<DateTree> expitems = new List<DateTree>();

            for (int i = 2010; i <= DateTime.Now.Year; i++)
            {
                DateTree tempypdt = new DateTree();
                tempypdt.Caption = i.ToString() + "年";
                tempypdt.Children = new List<DateTree>();

                for (int u = 1; u <= 12; u++)
                {
                    DateTree tempmpdt = new DateTree();
                    tempmpdt.Caption = u.ToString() + "月";
                    tempmpdt.Children = new List<DateTree>();
                    int tempdatem = tempdate.Month;
                    for (int k = 1; k <= 31; k++)
                    {
                        DateTree tempddt = new DateTree();
                        tempddt.Date = DateTime.Parse(string.Format("{0}/{1}/{2}", i, u, k));
                        tempddt.Caption = tempdate.Day.ToString() + "日";
                        tempmpdt.Children.Add(tempddt);

                        tempdate = tempdate.AddDays(1);

                        if (i == expdate.Year && u == expdate.Month && k == expdate.Day)
                        {
                            expitems.Add(tempddt);
                        }

                        if (tempdatem < tempdate.Month || tempdate > DateTime.Now)
                        {
                            break;
                        }
                    }
                    tempypdt.Children.Add(tempmpdt);

                    if (i == expdate.Year && u == expdate.Month)
                    {
                        expitems.Add(tempmpdt);
                    }

                    if (i == DateTime.Now.Year && u >= DateTime.Now.Month)
                    {
                        break;
                    }
                }
                tempdts.Add(tempypdt);
                if (i == expdate.Year)
                {
                    expitems.Add(tempypdt);
                }
            } 
            attendanceDateTreeView.ItemsSource = tempdts;

            //展开到想展开的时间
            attendanceDateTreeView.UpdateLayout();
            expitems.Reverse();
            attendanceDateTreeView.ExpandPath(expitems);
            attendanceDateTreeView.UpdateLayout();
            attendanceDateTreeView.SelectItem(expitems[expitems.Count - 1]);
            
        }
        #endregion

        #region 页面事件响应
        /// <summary>
        /// 用户树选择方法
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            //myDataForm.AutoEdit = true;
            SetButtonStatus();
            SetDataForm();
        }

        /// <summary>
        /// 日期树选择方法
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void DateTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            TreeView dateTreeView = (TreeView)sender;
            if (dateTreeView != null)
            {
                if (dateTreeView.SelectedItem != null)
                {
                    DataGrid dayReportGrid = (DataGrid)myDataForm.FindNameInContent("DayReportGrid");
                    List<DateTree> tempdts = new List<DateTree>();
                    tempdts.Add(dateTreeView.SelectedValue as DateTree);
                    dayReportGrid.ItemsSource = tempdts;
                }
            }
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
                this._um = new Models.PersonnelModel();
                this._um.UserInf = new Sys_User();
                this._um.UserInf.UserID = -1;
                this._um.UserInf.UserGUID = Guid.NewGuid().ToString();
                this._um.UserInf.CreateUserID = WebContext.Current.User.UserID; 
                this._um.UserInf.EncryptPassword = "SageLight";
                this._um.UserInf.Sex = "男";
                this.myDataForm.CurrentItem = this._um.UserInf;
                myDataForm.BeginEdit();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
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
                    Sys_User um = myDataForm.CurrentItem as Sys_User;
                    this._sdc.HasSameNameItem("user", um.Name, um.UserID.ToString(), c =>
                        {
                            if (c.Value)
                            {
                                myBusyIndicator.IsBusy = false;
                                MessageBox.Show(PageStrings.UserEditPage_ReduplicateName, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            }
                            else
                            {
                                SaveData(um);
                            }
                        }, null);
                }                
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (this.myTreeView.SelectedItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.UserEditPage_DeleteingItem, (this.myTreeView.SelectedItem as PersonnelModel).UserInf.Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        Sys_User so = (myTreeView.SelectedItem as PersonnelModel).UserInf;
                        so.Status = 29;
                        this._sdc.SubmitChanges(DeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {                
                myDataForm.CancelEdit();
                myToolbar.CancelButton.IsEnabled = false;
            }
        }        
        #endregion

        #region 页面处理方法
        /// <summary>
        /// 对用户信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Sys_User> result = (LoadOperation<Sys_User>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        ObservableCollection<PersonnelModel> tempsu;
                        tempsu = new PersonnelModel().InitPersonnelData(result.Entities.ToList<Sys_User>());
                        myTreeView.ItemsSource = tempsu;
                        myTreeView.UpdateLayout();
                        TreeViewItem root = myTreeView.ItemContainerGenerator.ContainerFromIndex(0) as TreeViewItem;
                        if (root != null)
                        {
                            root.IsExpanded = true;
                            //root.IsSelected = true;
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
        /// 设置选择的用户数据
        /// </summary>
        private void SetDataForm()
        {
            if (myTreeView.SelectedItem != null)
            {
                myDataForm.CurrentItem = (myTreeView.SelectedValue as PersonnelModel).UserInf;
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
                    if (submitOperation.HasError)
                    {
                        MessageBox.Show(submitOperation.Error.Message, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.UserEditPage_SaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        SetPageData();
                    }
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
                    if (submitOperation.HasError)
                    {
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.UserEditPage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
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
        /// 保存用户信息
        /// </summary>
        /// <param name="currentUM"></param>
        private void SaveData(Sys_User currentUM)
        {
            try
            {
                Sys_User su = new Sys_User();
                this.myDataForm.CommitEdit();
                if (currentUM.UserID == -1)
                {
                    //创建新用户
                    Sys_User parentUM = myTreeView.SelectedItem as Sys_User;
                    //生成用户代码
                    su = currentUM;

                    this._sdc.Sys_Users.Add(su);
                    this._sdc.SubmitChanges(SubmitCallback, null);
                }
                else
                {
                    //修改用户信息
                    this._sdc.SubmitChanges(SubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.myDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }            
        }
        #endregion       

    }
}
