using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Helpers;

namespace SageLightApplication.Views.ProjectManagement
{
    public partial class ProjectDetailPage : Page
    {
        #region 属性信息
        public int ProjectID;
        //private ViewDomainContext _viewContext = new ViewDomainContext();
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        public List<Sys_Institution> InstitutionList;
        //服务体系一级
        public List<Sys_FileDictionary> ServiceFirstList;
        //客户
        public List<Cust_Organization> CustList;
        //销售渠道
        public List<Cust_Channel> Channel;
        //项目状态
        public List<Sys_Dictionary> StatusList;
        //销售人员
        public List<Sys_User> SalesList;
        //项目经理
        public List<Sys_User> PMList;
        //项目参与人员
        public List<Sys_User> WorkerList;
        private string _moduleID = OtherStrings.ProjectModul;
        private string _modulePath = OtherStrings.ProjectModulPath;
        #endregion

        #region 初始化页面

        public ProjectDetailPage()
        {
            InitializeComponent();
            //ProjectToolbar.ToolbarAction += new Toolbar.ToolbarClick(ProjectToolbar_ToolbarAction);
        }
        // Executes when the user navigates to this page.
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

                //if (this.NavigationContext.QueryString.ContainsKey("Open"))
                //    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            InitProjectTab();
            InitReportTab();
        }

        private void InitProjectTab()
        {
            int.TryParse(this.NavigationContext.QueryString["ProjectID"].ToString(), out ProjectID);
            //初始化toolbar
            ProjectToolbar.SaveButton.Visibility = Visibility.Collapsed;
            ProjectToolbar.SearchButton.Visibility = Visibility.Collapsed;
            ProjectToolbar.SearchText.Visibility = Visibility.Collapsed;
            ProjectToolbar.CancelButton.Visibility = Visibility.Collapsed;
            ProjectToolbar.CreateButton.Visibility = Visibility.Collapsed;
            //销售渠道
            Channel = DictionaryModel.Instance.Channel;
            InstitutionList = DictionaryModel.Instance.Institution;
            ServiceFirstList = DictionaryModel.Instance.ServiceSystemLevel1;
            StatusList = DictionaryModel.Instance.ProjectStatus;
            SalesList = DictionaryModel.Instance.SalesPerson;
            PMList = DictionaryModel.Instance.PmList;
            WorkerList = DictionaryModel.Instance.WorkerPerson;
            //显示客户信息
            LoadOperation<Cust_Organization> load = _projectContext.Load(_projectContext.GetCustomerByProjectQuery(ProjectID));
            load.Completed += new EventHandler(CustomerQuery_Completed);

            //显示开发人员
            LoadOperation<viewUserName> saleLoad =
                _projectContext.Load(_projectContext.GetUserInfoByProjectQuery(ProjectID, OtherStrings.SysUserTable_SalesColumnName));
            saleLoad.Completed += new EventHandler(SaleUserQuery_Completed);

            //显示项目经理
            LoadOperation<viewUserName> pmLoad =
                _projectContext.Load(_projectContext.GetUserInfoByProjectQuery(ProjectID, OtherStrings.SysUserTable_PMColumnName));
            pmLoad.Completed += new EventHandler(PMUserQuery_Completed);

            //显示项目参与人员
            LoadOperation<viewUserName> workerLoad =
                _projectContext.Load(_projectContext.GetUserInfoByProjectQuery(ProjectID, OtherStrings.SysUserTable_WorkColumnName));
            workerLoad.Completed += new EventHandler(WorkerUserQuery_Completed);
            
            //显示项目基本信息
            LoadOperation<spGetProjectListByCondition_Result> prLoad = _projectContext.Load(_projectContext.GetProjectBaseInfoByProjectQuery(ProjectID));
            prLoad.Completed += new EventHandler(ProjectInfoQuery_Completed);

            //初始化列表数据
            int userID = WebContext.Current.User.UserID;
            EntityQuery<spGetProjectListByCondition_Result> query =
                _projectContext.GetProjectListByConditionQuery(4, null, null, null, null);


            var loadPrlist = _projectContext.Load<spGetProjectListByCondition_Result>(query);
            loadPrlist.Completed += new EventHandler(ProListQuery_Completed);

        }

        //初始化报告信息tab控件
        private void InitReportTab()
        {
            //初始化项目信息tab控件
            //CustListBox.IsEnabled = false;
            ChannelComboBox.IsEnabled = false;
            SalesComboBox.IsEnabled = false;
            InstitutionCombox.IsEnabled = false;
            Annalbox.IsEnabled = false;
            ServiceCombobox.IsEnabled = false;
            BeginDatePicker.IsEnabled = false;
            EndDatePicker.IsEnabled = false;
            PlanDatePicker.IsEnabled = false;
            EndPlanDatePicker.IsEnabled = false;
            PMCombobox.IsEnabled = false;
            OrgComboBox.IsEnabled = false;
            ProjecInfoTextBox.IsEnabled = false;
            WorkMethodCombobox.IsEnabled = false;
            //初始化报告数据
            int userID = WebContext.Current.User.UserID;
            EntityQuery<viewReportInfo> query =
                _projectContext.GetReportInfoQuery(ProjectID);

            var loadPrlist = _projectContext.Load<viewReportInfo>(query);
            loadPrlist.Completed += new EventHandler(ReportListQuery_Completed);


        }

        /// <summary>
        /// 控制菜单控件
        /// </summary>
        private void SetToobar()
        {
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (!_userPermissions[1])
            {
                //无新增权限
                ProjectToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
                ProjectToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
            }
            if (!_userPermissions[2])
            {
                //无修改权限
                ProjectToolbar.ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
                ProjectToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
            }
            if (!_userPermissions[3])
            {
                //无删除权限
                ProjectToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
            }

            //隐藏操作按钮
            ProjectToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            ProjectToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            ProjectToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;

            //初始化操作按钮状态
            //SetButtonStatus();
        }
        #endregion

        #region 项目基本信息事件处理
        /// <summary>
        /// 客户信息处理查询返回数据
        /// </summary>
        /// <param name="sender">数据对象</param>
        /// <param name="e"></param>
        private void CustomerQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Cust_Organization> result = (LoadOperation<Cust_Organization>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    foreach(Cust_Organization cust in result.Entities.ToList<Cust_Organization>())
                    {
                        ListBoxItem item = new ListBoxItem();
                        item.Tag = cust.CustID;
                        item.Content = cust.Name;
                        CustListBox.Items.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        private void ProjectInfoQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<viewProjectInfo> result = (LoadOperation<viewProjectInfo>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    //获得项目信息，存储过程返回一个对象
                    viewProjectInfo view = result.Entities.ToList<viewProjectInfo>()[0];
                    ProjectName.Text = view.Name;
                    ProjectNum.Text = view.ProjectNumber;
                    for (int index = 0; index < WorkMethodCombobox.Items.Count; index++)
                    {
                        if ((WorkMethodCombobox.Items[index] as ComboBoxItem).Content.ToString() == view.WorkMethod)
                        {
                            (WorkMethodCombobox.Items[index] as ComboBoxItem).IsSelected = true;
                            WorkMethodCombobox.SelectedItem = WorkMethodCombobox.Items[index] as ComboBoxItem;
                        }
                    }
                    if (view.BeginTime != null)
                    {
                        BeginDatePicker.Text = view.BeginTime.ToString();
                    }
                    if (view.CloseTime != null)
                    {
                        EndDatePicker.Text = view.CloseTime.ToString();
                    }
                    if (view.PlanTime != null)
                    {
                        PlanDatePicker.Text = view.PlanTime.ToString();
                    }
                    if (view.CompleteTime != null)
                    {
                        EndPlanDatePicker.Text = view.CompleteTime.ToString();
                    }
                    //创建销售渠道ComboBox
                    foreach (Cust_Channel ch in Channel)
                    {
                        ComboBoxItem comitem = new ComboBoxItem();
                        comitem.Tag = ch.ChannelID;
                        comitem.Content = ch.Name;
                        ChannelComboBox.Items.Add(comitem);
                        if (ch.ChannelID == view.Channels)
                        {
                            comitem.IsSelected = true;
                            ChannelComboBox.SelectedItem = comitem;
                        }
                    }
                    //服务列表初始
                    foreach (Sys_FileDictionary sf in ServiceFirstList)
                    {
                        ComboBoxItem comitem = new ComboBoxItem();
                        comitem.Tag = sf.FileDictionaryID;
                        comitem.Content = sf.Name;
                        ServiceCombobox.Items.Add(comitem);
                        if (sf.FileDictionaryID == view.ServiceTpye)
                        {
                            comitem.IsSelected = true;
                            ServiceCombobox.SelectedItem = comitem;
                        }
                    }

                    //项目状态初始
                    foreach (Sys_Dictionary s in StatusList)
                    {
                        ComboBoxItem comitem = new ComboBoxItem();
                        comitem.Tag = s.DictionaryID;
                        comitem.Content = s.Name;
                        StatusComBox.Items.Add(comitem);
                        if (s.Name == view.Status)
                        {
                            comitem.IsSelected = true;
                            StatusComBox.SelectedItem = comitem;
                        }
                    }

                    //部门初始化
                    foreach (Sys_Organization s in DictionaryModel.Instance.SysOrganization)
                    {
                        ComboBoxItem comitem = new ComboBoxItem();
                        comitem.Tag = s.OrganizationID;
                        comitem.Content = s.Name;
                        OrgComBox.Items.Add(comitem);
                        if (s.OrganizationID == view.OrganizationID.ToString())
                        {
                            comitem.IsSelected = true;
                            OrgComBox.SelectedItem = comitem;
                        }
                    }

                    Annalbox.Text = view.Annual;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        public void SaleUserQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<viewUserName> result = (LoadOperation<viewUserName>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    //获得销售信息，存储过程返回一个对象
                    viewUserName view = result.Entities.ToList<viewUserName>()[0];
                    //创建开发人员
                    foreach (viewUserName cust in result.Entities.ToList<viewUserName>())
                    {
                        foreach (Sys_User user in SalesList)
                        {
                            ComboBoxItem comitem = new ComboBoxItem();
                            comitem.Tag = user.UserID;
                            comitem.Content = user.Name;
                            SalesComboBox.Items.Add(comitem);
                            if (user.UserID == view.UserID)
                            {
                                comitem.IsSelected = true;
                                SalesComboBox.SelectedItem = comitem;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        public void PMUserQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<viewUserName> result = (LoadOperation<viewUserName>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    //获得用户信息，存储过程返回一个对象
                    viewUserName view = result.Entities.ToList<viewUserName>()[0];
                    //创建项目经理
                    foreach (viewUserName cust in result.Entities.ToList<viewUserName>())
                    {
                        foreach (Sys_User user in PMList)
                        {
                            ComboBoxItem comitem = new ComboBoxItem();
                            comitem.Tag = user.UserID;
                            comitem.Content = user.Name;
                            PMCombobox.Items.Add(comitem);
                            if (user.UserID == view.UserID)
                            {
                                comitem.IsSelected = true;
                                PMCombobox.SelectedItem = comitem;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        public void WorkerUserQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<viewUserName> result = (LoadOperation<viewUserName>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    //获得用户信息，存储过程返回一个对象
                    viewUserName view = result.Entities.ToList<viewUserName>()[0];
                    //创建项目参与人员列表
                    foreach (viewUserName cust in result.Entities.ToList<viewUserName>())
                    {
                        foreach (Sys_User user in PMList)
                        {
                            ListBoxItem item = new ListBoxItem();
                            item.Tag = user.UserID;
                            item.Content = user.Name;
                            WorkerListBox.Items.Add(item);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        private void ProjectToolbar_ToolbarAction(object sender, RoutedEventArgs e)
        {

        }        
        
        private void ProjectTab_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

            if (((sender as TabControl).SelectedIndex == 0 || (sender as TabControl).SelectedIndex == 1) && ProjectFileBox != null)
            {
                ProjectFileBox.Visibility = Visibility.Visible;
            }
            else if (ProjectFileBox != null)
            {
                ProjectFileBox.Visibility = Visibility.Collapsed;
            }
        }
        #endregion

        #region 关联项目事件处理

        /// <summary>
        /// 处理查询返回数据
        /// </summary>
        /// <param name="sender">数据对象</param>
        /// <param name="e"></param>
        private void ProListQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<viewProjectList> result = (LoadOperation<viewProjectList>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    ProjectGrid.DataContext = result.Entities;

                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        private void ProjectHyperLink_Click(object sender, RoutedEventArgs e)
        {
            string uriText = String.Format("/Views/ProjectManagement/ProjectDetailPage.xaml?ProjectID={0}", (sender as HyperlinkButton).Tag.ToString());
            this.NavigationService.Navigate(new Uri(uriText, UriKind.Relative));
        }

        private void ProjectHyperLink_MouseEnter(object sender, MouseEventArgs e)
        {
            HyperlinkButton btn = sender as HyperlinkButton;
            btn.Foreground = new SolidColorBrush(Colors.Blue);
        }

        private void ProjectHyperLink_MouseLeave(object sender, MouseEventArgs e)
        {
            HyperlinkButton btn = sender as HyperlinkButton;
            btn.Foreground = new SolidColorBrush(Colors.Black);
        }

        private void ReportListQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<viewReportInfo> result = (LoadOperation<viewReportInfo>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    //ReportViewGrid.DataContext = result.Entities;

                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }
        #endregion

    }
}
