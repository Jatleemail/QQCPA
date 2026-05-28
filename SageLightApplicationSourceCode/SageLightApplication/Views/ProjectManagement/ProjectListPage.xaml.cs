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
using System.Windows.Browser;
using System.Text;
using SageLightApplication.Lib.PopupMenu;
using System.Windows.Input;
using SageLightApplication.Windows;

namespace SageLightApplication.Views.ProjectManagement
{
    public partial class ProjectInformationPage : Page
    {
        #region 属性定义
        private SearchFilter sf = new SearchFilter();
        private int PevPageIndex = 0;
        public int PageSize
        {
            get
            {
                return int.Parse(PageStrings.SageLightPager_Size);
            }
        }
        private const string _dataGridType = "System.Windows.Controls.DataGrid";
        private const string _webBrowserType = "System.Windows.Controls.WebBrowser";
        private const string _flowControlType = "SageLightApplication.Views.ProjectManagement.ProjectFlowControl";
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        private List<int> _selectedDeleteID = new List<int>();
        public ObservableCollection<Proj_ReportInfo> _reportInfoList =
                new ObservableCollection<Proj_ReportInfo>();
        SageLightPopupMenu popupMenu;

        private bool _isAllSelectData = false;
        public bool IsAllSelectData
        {
            get
            {
                Sys_User user = CommonDataModel.Instance.ContractAdmin.FirstOrDefault(it => it.UserID == WebContext.Current.User.UserID);
                if (WebContext.Current.User.isSupperUser)
                {
                    _isAllSelectData = true;
                }
                else if (user!=null)
                {
                    _isAllSelectData = true;
                }
                else
                {
                    _isAllSelectData = false;
                }
                return _isAllSelectData;
            }
        }
        #endregion

        #region 列表定义
        //服务体系二级
        private ObservableCollection<Sys_FileDictionary> _sunServiceList;
        public ObservableCollection<Sys_FileDictionary> SunServiceList
        {
            get {
                if (_sunServiceList == null)
                    _sunServiceList = new ObservableCollection<Sys_FileDictionary>();
                return _sunServiceList;
            }            
        }

        private ObservableCollection<spGetProjectListByCondition_Result> _projectCollection = new ObservableCollection<spGetProjectListByCondition_Result>();

        public PagedCollectionView _projectCollectionView;
        public PagedCollectionView ProjectCollectionView
        {
            get
            {
                if (this._projectCollectionView == null)
                {
                    this._projectCollection = new ObservableCollection<spGetProjectListByCondition_Result>();
                    this._projectCollectionView = new PagedCollectionView(this._projectCollection);
                    this._projectCollectionView.PageSize = PageSize;
                    //this._projectCollectionView.GroupDescriptions.Add(new PropertyGroupDescription("Status", new ProjectStatusConvert()));
                }
                return _projectCollectionView;
            }
        }
        private PagedCollectionView _pagerSource;
        public PagedCollectionView PagerSource
        {
            get { return _pagerSource; }
            set { _pagerSource = value; }
        }  
        #endregion

        #region 初始化页面
        //记录查询条件        
        public ProjectInformationPage()
        {
            InitializeComponent();                        
            ProjectToolbar.ToolbarAction += new Toolbar.ToolbarClick(ProjectToolbar_ToolbarAction);

            this.DataContext = this;
            ProjectDataPager.PageSize = PageSize;
            //InitializeProjectData();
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

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            //基本信息绑定
            List<Sys_FileDictionary> tempFD = new List<Sys_FileDictionary>();
            Sys_FileDictionary fd = new Sys_FileDictionary();
            fd.Name = OtherStrings.Dictionary_DefaultItem;
            tempFD.Add(fd);
            foreach (Sys_FileDictionary or in DictionaryModel.Instance.ServiceSystemLevel2)
            {
                tempFD.Add(or);
            }
            ServiceComboBox.ItemsSource = tempFD;
            ServiceComboBox.SelectedIndex = 0;

            List<Sys_ProjectDictionary> tempSP = new List<Sys_ProjectDictionary>();
            Sys_ProjectDictionary sp = new Sys_ProjectDictionary();
            sp.Name = OtherStrings.Dictionary_DefaultItem;
            tempSP.Add(sp);
            foreach (Sys_ProjectDictionary or in DictionaryModel.Instance.ProjectStatus)
            {
                tempSP.Add(or);
            }
            StatusComboBox.ItemsSource = tempSP;
            StatusComboBox.SelectedIndex = 0;

            ObservableCollection<Sys_Institution> insList = new ObservableCollection<Sys_Institution>();
            Sys_Institution ins = new Sys_Institution();
            ins.Name = ControlStrings.SearchBox_NoRestrictions;
            insList.Add(ins);
            foreach (Sys_Institution s in CommonDataModel.Instance.Institution)
            {
                insList.Add(s);
            }
            InstitutionComboBox.ItemsSource = insList;
            InstitutionComboBox.SelectedIndex = 0;

            ObservableCollection<string> strList = new ObservableCollection<string>();
            strList.Add(ControlStrings.SearchBox_NoRestrictions);
            int CurrectYearIndex = 0;
            int Index = 0;
            foreach (string s in CommonDataModel.Instance.Annual)
            {
                strList.Add(s);
                Index++;
                if (DateTime.Now.Year.ToString() == s)
                {
                    CurrectYearIndex = Index;
                }
            }
            AnnualComboBox.ItemsSource = strList;
            AnnualComboBox.SelectedIndex = CurrectYearIndex;
            
            ObservableCollection<Sys_Organization> tempCO = new ObservableCollection<Sys_Organization>();
            Sys_Organization tempOr = new Sys_Organization();
            tempOr.OrganizationID = "No";
            tempOr.Name = OtherStrings.Dictionary_DefaultItem;
            tempCO.Add(tempOr);
            foreach (Sys_Organization or in CommonDataModel.Instance.Organization)
            {
                tempCO.Add(or);
            }
            DepartmentComboBox.ItemsSource = tempCO;
            DepartmentComboBox.SelectedValue = 0;

            //人员绑定
            ObservableCollection<Sys_User> saList = new ObservableCollection<Sys_User>();
            Sys_User userDef = new Sys_User();
            userDef.Name = OtherStrings.Dictionary_DefaultItem;
            saList.Add(userDef);
            foreach (Sys_User s in CommonDataModel.Instance.SalesUser)
            {
                saList.Add(s);
            }
            SalesComboBox.ItemsSource = saList;
            SalesComboBox.SelectedIndex = 0;

            ObservableCollection<Sys_User> pmList = new ObservableCollection<Sys_User>();
            pmList.Add(userDef);
            foreach (Sys_User s in CommonDataModel.Instance.PmUser)
            {
                pmList.Add(s);
            }
            PMCombobox.ItemsSource = pmList;
            PMCombobox.SelectedIndex = 0;

            ObservableCollection<Sys_User> asList = new ObservableCollection<Sys_User>();
            userDef.Name = OtherStrings.Dictionary_DefaultItem;
            asList.Add(userDef);
            foreach (Sys_User s in CommonDataModel.Instance.AssistantUser)
            {
                asList.Add(s);
            }
            AssistantComboBox.ItemsSource = asList;
            AssistantComboBox.SelectedIndex = 0;

            ObservableCollection<Sys_User> atList = new ObservableCollection<Sys_User>();
            userDef.Name = OtherStrings.Dictionary_DefaultItem;
            atList.Add(userDef);
            foreach (Sys_User s in CommonDataModel.Instance.ActiveUser)
            {
                atList.Add(s);
            }
            CreateUserComboBox.ItemsSource = atList;
            CreateUserComboBox.SelectedIndex = 0;


            SGComboBoxBinding binding = new SGComboBoxBinding(ChannelComboBox, WindowSourceType.channel, true);
            binding.SetChannelComboBoxData();

            //初始化时间
            //BeginDate1.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_BeginDate);
            //BeginDate2.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_EndDate);
            //CompleteDate1.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_BeginDate);
            //CompleteDate2.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_EndDate);
            //FinishDate1.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_BeginDate);
            //FinishDate2.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_EndDate);

            SetToolbar();
            HandleData(false);
            this.ProjectToolbar.BBSButton.Visibility = Visibility.Collapsed;
        }
        #endregion
        #region 设置控件状态
        private void SetToolbar()
        {
            //隐藏操作按钮
            ProjectToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions[1])
            {
                //新增权限
                ProjectToolbar.CreateButton.Visibility = Visibility.Visible;                
            }            
            if (_userPermissions[3])
            {
                //删除权限
                ProjectToolbar.DeleteButton.Visibility = Visibility.Visible;
            }
            ProjectSearchToolbar.SearchButton.Visibility = Visibility.Visible;
            ProjectToolbar.RefreshButton.Visibility = Visibility.Visible;
           // ProjectToolbar.RefreshButton.Click += new RoutedEventHandler(RefreshButton_Click);
            ProjectToolbar.ExportButton.Visibility = Visibility.Visible;
    
        }

        private void InitializeProjectData()
        {   
            CommonDataModel.Instance.InitRegionData();
            CommonDataModel.Instance.InitOrganizationData();
            CommonDataModel.Instance.InitSysRole();
        }

        private void DeletedNotStartProject()
        {
            if (_selectedDeleteID.Count > 0)
            {
                myBusyIndicator.IsBusy = true;
                foreach (int id in _selectedDeleteID)
                {                   
                    //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                    List<spGetProjectListByCondition_Result> delList = new List<spGetProjectListByCondition_Result>();
                    this._projectContext.DeleteProjectByID(id, _selectedDeleteID, c =>
                    {
                        if (c.IsComplete)
                        {
                            spGetProjectListByCondition_Result del = new spGetProjectListByCondition_Result();
                            foreach (spGetProjectListByCondition_Result re in _projectCollection)
                            {
                                if (re.ProjectID ==id)
                                {
                                    delList.Add(re);
                                    break;
                                }
                            }
                        }
                        myBusyIndicator.IsBusy = false;
                    }, null);
                }
            }     
        }
        #endregion

        #region 页面事件执行
        private List<string> GetFilters()
        {
            List<string> filters = new List<string>();
            filters.Clear();
            if (!string.IsNullOrEmpty(ProjectSearchToolbar.SearchText.Text.Trim()))
            {
                filters.Add("ProNameFunc:" + ProjectSearchToolbar.SearchText.Text.Trim());
            }
            if (InstitutionComboBox.SelectedItem != null && Int16.Parse(InstitutionComboBox.SelectedValue.ToString())!=0)
            {
                Int16 institutionID = InstitutionComboBox.SelectedItem == null ? (Int16)0 : Int16.Parse(InstitutionComboBox.SelectedValue.ToString());
                filters.Add("InstitutionID:" + institutionID);
            }
            if (AnnualComboBox.SelectedItem != null && AnnualComboBox.SelectedValue.ToString()!=PageStrings.ComboBoxFirstItem)
            {
                string annual = AnnualComboBox.SelectedItem == null ? string.Empty : AnnualComboBox.SelectedValue.ToString();
                filters.Add("Annual:" + annual);
            }
            if (ServiceComboBox.SelectedItem != null && int.Parse(ServiceComboBox.SelectedValue.ToString())!=0)
            {
                int serviceID = ServiceComboBox.SelectedItem == null ? (int)0 : int.Parse(ServiceComboBox.SelectedValue.ToString());
                filters.Add("ServiceTypeID:" + serviceID);
            }
            if (SunServiceComboBox.SelectedItem != null && int.Parse(SunServiceComboBox.SelectedValue.ToString())!=0)
            {
                int sunServiceID = SunServiceComboBox.SelectedItem == null ? (int)0 : int.Parse(SunServiceComboBox.SelectedValue.ToString());
                filters.Add("SunServiceTypeID:" + sunServiceID);
            }
            if (StatusComboBox.SelectedItem != null && Int16.Parse(StatusComboBox.SelectedValue.ToString())!=0)
            {
                Int16 status = StatusComboBox.SelectedItem == null ? (Int16)0 : Int16.Parse(StatusComboBox.SelectedValue.ToString());
                filters.Add("Status:" + status);
            }
            if (SalesComboBox.SelectedItem != null && int.Parse(SalesComboBox.SelectedValue.ToString())!=0)
            {
                int saleUser = SalesComboBox.SelectedItem == null ? (int)0 : int.Parse(SalesComboBox.SelectedValue.ToString());
                filters.Add("SalesUserID:" + saleUser);
            }
            if (PMCombobox.SelectedItem != null && int.Parse(PMCombobox.SelectedValue.ToString())!=0)
            {
                int pmUser = PMCombobox.SelectedItem == null ? (int)0 : int.Parse(PMCombobox.SelectedValue.ToString());
                filters.Add("PMUserID:" + pmUser);
            }
            if (AssistantComboBox.SelectedItem != null && int.Parse(AssistantComboBox.SelectedValue.ToString())!=0)
            {
                int assistantUser = AssistantComboBox.SelectedItem == null ? (int)0 : int.Parse(AssistantComboBox.SelectedValue.ToString());
                filters.Add("AssistantUserIDs:" + assistantUser);
            }
            if (CreateUserComboBox.SelectedItem != null && int.Parse(CreateUserComboBox.SelectedValue.ToString())!=0)
            {
                int createUser = CreateUserComboBox.SelectedItem == null ? (int)0 : int.Parse(CreateUserComboBox.SelectedValue.ToString());
                filters.Add("CreateUserID:" + createUser);
            }
            if (ChannelComboBox.SelectedItem != null && int.Parse(ChannelComboBox.SelectedValue.ToString())!=0)
            {
                int channelID = ChannelComboBox.SelectedItem == null ? (int)0 : int.Parse(ChannelComboBox.SelectedValue.ToString());
                filters.Add("ChannelID:" + channelID);
            }
            string orgid = string.Empty;
            if (DepartmentComboBox.SelectedItem != null)
            {
                if ((DepartmentComboBox.SelectedItem as Sys_Organization).OrganizationID != "No")
                {
                    orgid = (DepartmentComboBox.SelectedItem as Sys_Organization).OrganizationID;
                    filters.Add("OrganizationID:" + orgid);
                }
            }
            Lib.Converters.DateConverter cv = new Lib.Converters.DateConverter();
            if (BeginDate1.SelectedDate != null && BeginDate2.SelectedDate!=null)
            {
                DateTime beginDate1 = (DateTime)BeginDate1.SelectedDate;
                DateTime beginDate2 = (DateTime)BeginDate2.SelectedDate;
                filters.Add("OutBeginDate|DateArea:" + cv.ConvertDBTime(beginDate1) + "," + cv.ConvertDBTime(beginDate2));
            }
            if (CompleteDate1.SelectedDate != null && CompleteDate2.SelectedDate != null)
            {
                DateTime completeDate1 = (DateTime)CompleteDate1.SelectedDate;
                DateTime completeDate2 = (DateTime)CompleteDate2.SelectedDate;
                filters.Add("OutEndDate|DateArea:" + cv.ConvertDBTime(completeDate1) + "," + cv.ConvertDBTime(completeDate2));
            }
            if (FinishDate1.SelectedDate != null && FinishDate2.SelectedDate != null)
            {
                DateTime finishDate1 = (DateTime)FinishDate1.SelectedDate;
                DateTime finishDate2 = (DateTime)FinishDate2.SelectedDate;
                filters.Add("WorkEndDate|DateArea:" + cv.ConvertDBTime(finishDate1) + "," + cv.ConvertDBTime(finishDate2));
            }
            return filters;
        }
        //处理筛选条件
        private void HandleData(bool isPagerChanged)
        {
            List<string> filters = GetFilters();
            if (!isPagerChanged)
            {
                DataPagerBindView(filters);
            }
            LoadData(this.ProjectDataPager.PageIndex, filters);
        }
        private void DataPagerBindView(List<string> filters)
        {
            //查询该条件下所有数据量
            this._projectContext.GetPagerItemsCountByFilter(IsAllSelectData, WebContext.Current.User.UserID, filters, c =>
            {
                if (c.IsComplete)
                {
                    List<int> _pageTotalList = new List<int>();
                    for (int i = 0; i < c.Value; i++)
                    {
                        _pageTotalList.Add(i);
                    }
                    _pagerSource = new PagedCollectionView(_pageTotalList);
                    ProjectDataPager.Source = _pagerSource;
                    DataAccountText.Text = string.Format(OtherStrings.ListAccountString, _pageTotalList.Count);
                }
            }, null);
        }
        private void LoadData(int pageCurrent,List<string> filters)
        {
            //查询绑定的数据
            if (pageCurrent == -1)
            {
                pageCurrent = 0;
            }
            var query = this._projectContext.GetProjectsByCondition(
               WebContext.Current.User.UserID, IsAllSelectData, true, PageSize, pageCurrent + 1, filters);
            query.Completed += new EventHandler(query_Completed);
            myBusyIndicator.IsBusy = true;
        }

        void query_Completed(object sender, EventArgs e)
        {
            PevPageIndex = 1;//标示触发页码改变事件执行条件
            try
            {
                myBusyIndicator.IsBusy = false;
                InvokeOperation<List<spGetProjectListByCondition_Result>> result = (InvokeOperation<List<spGetProjectListByCondition_Result>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    _projectCollection.Clear();
                    List<spGetProjectListByCondition_Result> tempcos = result.Value;
                    foreach (spGetProjectListByCondition_Result tempco in tempcos)
                    {
                        _projectCollection.Add(tempco);
                    } ProjectGrid.ItemsSource = null;
                    ProjectGrid.ItemsSource = _projectCollection;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }
        private void ServiceCombox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ServiceComboBox.SelectedItem != null)
            {                
                int serviceID =(int)ServiceComboBox.SelectedValue;
                this._sunServiceList.Clear();
                IEnumerator<Sys_FileDictionary> ie = DictionaryModel.Instance.ServiceSystemLevel3.Where(c => c.ParentID == serviceID).GetEnumerator();
                _sunServiceList.Clear();
                _sunServiceList.Add(new Sys_FileDictionary() { Name = OtherStrings.Dictionary_DefaultItem });
                while (ie.MoveNext())
                {
                    this._sunServiceList.Add(ie.Current);
                }
            }
        }

        //显示指定项目的详细信息
        private void ProjectHyperLink_Click(object sender, RoutedEventArgs e)
        {            
            //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", _moduleID, Title, _modulePath, _allowOpen, (sender as HyperlinkButton).Tag.ToString(), (ProjectGrid.SelectedItem as spGetProjectListByCondition_Result).BBSFormID);
            //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            ProjectInfoWindow piw = new ProjectInfoWindow(_moduleID, Title.ToString(), _modulePath, _allowOpen, (int)((sender as HyperlinkButton).Tag), (ProjectGrid.SelectedItem as spGetProjectListByCondition_Result).BBSFormID.GetValueOrDefault(),0,0,0);
            piw.Show();
        }

        private void ProjectToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Create)
            {
                //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml"+"?ID={0}&Name={1}&Path={2}&Open={3}", _moduleID, Title, _modulePath, _allowOpen);
                //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                ProjectInfoWindow piw = new ProjectInfoWindow(_moduleID, Title.ToString(), _modulePath, _allowOpen, 0, 0,0,0,0);
                piw.Show();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Delete)
            {
                if (ProjectGrid.SelectedItem != null)
                {
                    spGetProjectListByCondition_Result selectItem= ProjectGrid.SelectedItem as spGetProjectListByCondition_Result;
                    if (selectItem.Status == (Int16)DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue ||
                        selectItem.Status == (Int16)DataConfigModel.Instance.ProjectStatus["Process"].DatabaseValue)
                    {
                        MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ProjectListPage_DeleteingItem, selectItem.Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                        if (result == MessageBoxResult.OK)
                        {
                            myBusyIndicator.IsBusy = true;
                            if (selectItem != null && !_selectedDeleteID.Contains(selectItem.ProjectID))
                            {
                                _selectedDeleteID.Add(selectItem.ProjectID);
                            }
                            //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                            this._projectContext.DeleteProjectByID(0, _selectedDeleteID, c =>
                                {
                                    if (c.IsComplete && c.Value)
                                    {
                                        foreach (int i in _selectedDeleteID)
                                        {
                                            spGetProjectListByCondition_Result delObject = _projectCollection.Where(d =>d.ProjectID == i).SingleOrDefault();
                                            _projectCollection.Remove(delObject);
                                        }
                                    }
                                    myBusyIndicator.IsBusy = false;
                                }, null);
                        }
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.ProjectListPage_RejectDelete, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                }
                //删除勾选的未开始项目
                //DeletedNotStartProject();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Refresh)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Export)
            {
                _projectContext.ExportProjectExcelFile(WebContext.Current.User.UserID, this.IsAllSelectData, GetFilters(),
                    s =>
                    {
                        if (!s.HasError)
                        {
                            HtmlPage.Window.Eval("window.location.href='" + s.Value + "'");
                        }
                    }, null);
            }
        }
     
        private void ProjectSearchToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Search)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
        }

        private void SelectedCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            _selectedDeleteID.Add((int)(sender as CheckBox).Tag);
        }

        private void SelectedCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_selectedDeleteID.Contains((int)(sender as CheckBox).Tag))
            {
                _selectedDeleteID.Remove((int)(sender as CheckBox).Tag);
            }
        }

        /// <summary>
        /// 项目列表datatemplate展开
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e">datatemplate内部内容，包括控件对象</param>
        private void ProjectGrid_LoadingRowDetails(object sender, DataGridRowDetailsEventArgs e)
        {
            if ((e.DetailsElement as TabControl).SelectedContent != null)
            {
                int projectid = ((e.DetailsElement as TabControl).DataContext as spGetProjectListByCondition_Result).ProjectID;
                LoadOperation<Proj_ReportInfo> lo = this._projectContext.Load(this._projectContext.GetProj_ReportInfoByProjectIDQuery(projectid));
                lo.Completed += (s, ev) =>
                {
                    IEnumerator<Proj_ReportInfo> ie = lo.Entities.GetEnumerator();
                    if (lo.Entities.Count() > 0)
                    {
                        ObservableCollection<Proj_ReportInfo> reportList = new ObservableCollection<Proj_ReportInfo>();
                        while (ie.MoveNext())
                        {
                            reportList.Add(ie.Current);
                        }
                        (((e.DetailsElement as TabControl).Items[0] as TabItem).Content as DataGrid).ItemsSource = reportList;
                    }
                };
                //加载流程数据
                (((e.DetailsElement as TabControl).Items[1] as TabItem).Content as ProjectFlowControl).TransationGUID =
                   ((e.DetailsElement as TabControl).DataContext as spGetProjectListByCondition_Result).TransationGUID;
            }
        }

        //在datapaper切换的时候，把checkbox设为false
        private void ProjectCheckBox_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if ((sender as CheckBox).Tag != null)
            {
                if (!_selectedDeleteID.Contains((int)(sender as CheckBox).Tag))
                {
                    (sender as CheckBox).IsChecked = false;
                }
                else
                {
                    (sender as CheckBox).IsChecked = true;
                }
            }
        }

        void imgShare_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            spGetProjectListByCondition_Result selectItem = ProjectGrid.SelectedItem as spGetProjectListByCondition_Result;
            if (selectItem != null)
            {
                Windows.ShareWindow window = new Windows.ShareWindow(selectItem.ProjectID, Windows.ShareTable.Proj_BaseInfo);
                window.Show();                
            }
        }
        void Menu_RemoveItem(object sender, MouseButtonEventArgs e)
        {
            if (ProjectGrid.SelectedItem != null)
            {
                spGetProjectListByCondition_Result selectItem = ProjectGrid.SelectedItem as spGetProjectListByCondition_Result;
                if (selectItem.Status == (Int16)DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ProjectListPage_DeleteingItem, selectItem.Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        myBusyIndicator.IsBusy = true;
                        if (selectItem != null && !_selectedDeleteID.Contains(selectItem.ProjectID))
                        {
                            _selectedDeleteID.Add(selectItem.ProjectID);
                        }
                        //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                        if (selectItem != null)
                        {
                            _projectContext.CanDeleteProcedure(selectItem.ProjectID, lo =>
                            {
                                if (lo.IsComplete)
                                {
                                    if (lo.Value)
                                    {
                                        this._projectContext.DeleteProjectByID(0, _selectedDeleteID, c =>
                                        {
                                            if (c.IsComplete && c.Value)
                                            {
                                                foreach (int i in _selectedDeleteID)
                                                {
                                                    spGetProjectListByCondition_Result delObject = _projectCollection.Where(d => d.ProjectID == i).SingleOrDefault();
                                                    _projectCollection.Remove(delObject);
                                                }
                                                MessageBox.Show(PageStrings.ProjectPageNumberRulePage_DeleteSuccess);
                                            }
                                            else
                                            {
                                                MessageBox.Show(PageStrings.ProjectPageNumberRulePage_DeleteWaring);
                                            }
                                            myBusyIndicator.IsBusy = false;
                                        }, null);
                                    }
                                    else
                                    {
                                        MessageBox.Show(PageStrings.ProjectListPage_Reduplicate);
                                    }
                                }
                            }, null);
                        }
                    }
                }
                else
                {
                    MessageBox.Show(PageStrings.ProjectListPage_RejectDelete, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
            }
        }
        void Menu_ModifyItem(object sender, MouseButtonEventArgs e)
        {
            spGetProjectListByCondition_Result selectItem = ProjectGrid.SelectedItem as spGetProjectListByCondition_Result;
            if (selectItem != null)
            {
                //完成跳转，进行修改 
                ProjectInfoWindow piw = new ProjectInfoWindow(_moduleID, Title.ToString(), _modulePath, _allowOpen, selectItem.ProjectID, 0,0,0,0);
                piw.Unloaded += piw_Unloaded;
                piw.Show();
            }
        }

        void piw_Unloaded(object sender, RoutedEventArgs e)
        {
            PevPageIndex = 0;
            HandleData(false);
        }
        #endregion  
        

        private void imgMenu_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            //点击菜单按钮时，加载按钮，弹出菜单
            popupMenu = lstPopupMenu;
            popupMenu.Items.Clear();
            if (WebContext.Current.User.isSupperUser)
            {
                MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, imgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                if (popupMenu.Items.Count > 0)
                {
                    popupMenu.TriggerLeftClick(sender, sender, e);
                }
            }
            else
            {
                spGetProjectListByCondition_Result selectItem = ProjectGrid.SelectedItem as spGetProjectListByCondition_Result;
                if (selectItem != null)
                {
                    LoadOperation<Proj_BaseInfo> lo = _projectContext.Load(_projectContext.GetProj_BaseInfoByProjectIDQuery(selectItem.ProjectID));
                    lo.Completed += (s, ex) =>
                    {
                        if (lo.IsComplete)
                        {
                            Proj_BaseInfo proinfo = lo.Entities.SingleOrDefault();
                            if (proinfo != null)
                            {
                                if (selectItem.IsEditor == 1)
                                {
                                    MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, imgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                                    MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                                    MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                                    if (popupMenu.Items.Count > 0)
                                    {
                                        popupMenu.TriggerLeftClick(sender, sender, e);
                                    }
                                }
                            }
                        }
                    };
                }
            }
        }

        private void ProjectDataPager_PageIndexChanged(object sender, EventArgs e)
        {
            if (PevPageIndex > 0)
            {
                HandleData(true);
            }
        }

        private void ProjectGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            StackPanel bbsCtlPanel = (StackPanel)this.ProjectGrid.Columns[6].GetCellContent(e.Row).FindName("ProBBS");
            if (bbsCtlPanel != null)
            {
                bbsCtlPanel.Children.Clear();
                spGetProjectListByCondition_Result rowItem = e.Row.DataContext as spGetProjectListByCondition_Result;
                BBSCtl bbsCtl = new BBSCtl();
                bbsCtl.ModuleID = int.Parse(this._moduleID);
                if (rowItem != null)
                {
                    bbsCtl.ModuleItemID = rowItem.ProjectID;
                }
                bbsCtl.ThemeTitle = rowItem.Number;
                bbsCtl.ProjectName = rowItem.Name;
                bbsCtlPanel.Children.Add(bbsCtl);
            }
        }

        private void ReportChange_Loaded(object sender, RoutedEventArgs e)
        {
            if ((sender as TextBlock).DataContext != null)
            {
                //(sender as TextBlock).Text =
                //(from a in _projectContext.Proj_ReportInfos
                // join b in _projectContext.Proj_SignReports on a.ReportID equals b.ReportID
                // where a.ProjectID == ((sender as Button).DataContext as spGetProjectListByCondition_Result).ProjectID
                // select b.ReportID).Count().ToString() + "次";
                int id = ((sender as TextBlock).DataContext as spGetProjectListByCondition_Result).ProjectID;
                _projectContext.GetReportChangeCount(id,
                    s =>
                    {
                        if (s.Value > 0)
                        {
                            (sender as TextBlock).Text = "修改" + s.Value.ToString() + "次";
                        }
                        else
                        {
                            (sender as TextBlock).Text = "修改0次";
                        }
                    }
                    , null);
            }
        }
    }
}
