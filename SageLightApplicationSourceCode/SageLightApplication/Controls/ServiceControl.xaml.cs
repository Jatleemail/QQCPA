using System;
using System.Linq;
using System.Collections.Generic;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Helpers;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Assets.Resources;
using System.Windows.Data;
using System.IO;
using SageLightApplication.Windows;
using System.Collections.ObjectModel;
using System.Windows.Threading;
using System.Collections;
using SageLightApplication.Lib.Definitions;
using System.ComponentModel;
using SageLightApplication.Views.ProjectManagement;
using SageLightApplication.Views;


namespace SageLightApplication.Controls
{
    public partial class ServiceControl : UserControl
    {
        public delegate void SelectionChangedEventHandler(object sender, SelectionChangedEventArgs e);
        public event SelectionChangedEventHandler SelectionChanged;
        #region 属性定义  
        //定义一个timer用于定期查看有无待办信息
        public DispatcherTimer serverTimer = new DispatcherTimer();
        private Page _parentPage;
        public Page ParentPage
        {
            get { return _parentPage; }
            set { _parentPage = value; }     
        }
        public string RowInfo { get; set; }
        public int userID=WebContext.Current.User.UserID;
        FlowDomainContext _flowContext = new FlowDomainContext();
        ProjectDomainContext _projContext = new ProjectDomainContext();
        SystemDomainContext _sdc = new SystemDomainContext();
        private Constants.ServerType _infotype;

        public Constants.ServerType Infotype
        {
            get { return _infotype; }
            set { _infotype = value; }
        }
        //跳转模块类型（项目信息页面、应付信息页面、发票信息页面）
        private string serviceModuleType;

        public string ServiceModuleType
        {
            get { return serviceModuleType; }
            set { serviceModuleType = value; }
        }

        //所有模块信息集合
        List<Sys_Module> _allSystemModule;

        //记录正在读取的操作有几项
        public static int _inLoadingDomain = 0;
        #endregion

        #region 初始化
        public void InitWorkList(Constants.ServerType type)
        {
           switch(type)
           {
               case Constants.ServerType.Project:
                   _inLoadingDomain++;
                   serviceModuleType = DataConfigModel.Instance.ModuleIDByPage["SunProjectPage"].ToString();
                   _flowContext.Get_FlowDealInfo(userID.ToString(), serviceModuleType, RowInfo, c => 
                   {
                       if(c.IsComplete)
                       {
                           _inLoadingDomain--;
                            ObservableCollection<WorkListInfo> _tempServerInfoList = new ObservableCollection<WorkListInfo>();
                            foreach (string str in c.Value)
                            {
                                WorkListInfo info = new WorkListInfo();
                                //str组成结构： //str组成结构：时间\t-节点名称\t-项目名称\t-项目ID\t-BBSForumID
                                string[] tempStr = str.Split(new Char[] { '\t' }, StringSplitOptions.None);
                                string projectID = tempStr[3];
                                string bbsFroumID = tempStr[4];
                                DateTime createTime = Convert.ToDateTime(tempStr[0]);
                                string infoTime = createTime.ToString("yyyy-MM-dd");
                                string s = createTime.ToShortDateString();
                                string newStr = tempStr[1] + "\t" + tempStr[2];
                                info.ProjectID = projectID;
                                info.BbsForumID = bbsFroumID;
                                info.Description = newStr;
                                info.StrDate = infoTime;
                                _tempServerInfoList.Add(info);
                            }
                            workingList.ItemsSource = _tempServerInfoList;
                       }
                   },
                   null);
                   break;
               case Constants.ServerType.PayableInfo:
                   _inLoadingDomain++;
                   _flowContext.Get_JoingProjectInfoByUserID(userID.ToString(),RowInfo,c =>
                   {
                       if (c.IsComplete)
                       {
                           _inLoadingDomain--;
                           ObservableCollection<WorkListInfo> _tempServerInfoList = new ObservableCollection<WorkListInfo>();
                           foreach (string str in c.Value)
                           {
                               WorkListInfo info = new WorkListInfo();
                               //str组成结构：item.CreateTime"\t"item.Name"\t"item.ProjectID"\t"item.BBSFormID;
                               string[] tempStr = str.Split(new Char[] { '\t' }, StringSplitOptions.None);
                               string infoID = tempStr[2];
                               DateTime createTime = DateTime.Now;
                               if (tempStr[0] != "")
                               {
                                   createTime = Convert.ToDateTime(tempStr[0]);
                               } 
                               string infoTime = createTime.ToString("yyyy-MM-dd");
                               string newStr = tempStr[1];
                               info.ProjectID = infoID;
                               info.Description = newStr;
                               info.StrDate = infoTime;
                               info.BbsForumID = tempStr[3];
                               _tempServerInfoList.Add(info);
                           }
                           workingList.ItemsSource = _tempServerInfoList;
                       }
                   },null);
                   break;
               case Constants.ServerType.CompleteProject:
                   _inLoadingDomain++;
                   _flowContext.Get_CompleteProjectInfoByUserID(userID.ToString(),94, RowInfo, c =>
                   {
                       if(c.IsComplete)
                       {
                           _inLoadingDomain--;
                           ObservableCollection<WorkListInfo> _tempServerInfoList = new ObservableCollection<WorkListInfo>();
                           foreach (string str in c.Value)
                           {
                               WorkListInfo info = new WorkListInfo();
                               //str组成结构：item.CreateTime"\t"item.Name"\t"item.ProjectID"\t"item.BBSFormID;
                               string[] tempStr = str.Split(new Char[] { '\t' }, StringSplitOptions.None);
                               string infoID = tempStr[2];
                               DateTime createTime = Convert.ToDateTime(tempStr[0]);
                               string infoTime = createTime.ToString("yyyy-MM-dd");
                               string newStr = tempStr[1];
                               info.ProjectID = infoID;
                               info.Description = newStr;
                               info.StrDate = infoTime;
                               info.BbsForumID = tempStr[3];
                               _tempServerInfoList.Add(info);
                           }
                           workingList.ItemsSource = _tempServerInfoList;
                       }
                   }, null);
                   break;
               case Constants.ServerType.InvoiceInfo:
                   serviceModuleType = DataConfigModel.Instance.ModuleIDByPage["SunInvoicePage"].ToString();
                   _flowContext.Get_FlowInvoiceDealInfo(userID.ToString(), serviceModuleType,RowInfo, c =>
                   {
                       ObservableCollection<WorkListInfo> _tempServerInfoList = new ObservableCollection<WorkListInfo>();
                       foreach (string str in c.Value)
                       {
                           WorkListInfo info = new WorkListInfo();
                           //str组成结构：Title + "{0}\t" +  NodeName +"{0}\t + CreateTime + "\t" + InvoiceID;
                           string[] tempStr = str.Split(new Char[] { '\t' }, StringSplitOptions.None);
                           string invoiceID = tempStr[3];
                           DateTime createTime = Convert.ToDateTime(tempStr[2]);
                           string infoTime = createTime.ToString("yyyy-MM-dd");
                           string newStr =infoTime+tempStr[1]+tempStr[0];
                           info.ProjectID = invoiceID;
                           info.Description = string.Format(newStr, "\t:", "    ");
                           _tempServerInfoList.Add(info);
                       }
                       workingList.ItemsSource = _tempServerInfoList;
                   },null);
                   break;
           }
        }
        //构造方法
        public ServiceControl()
        {
            InitializeComponent();
            //暂时不使用Timer
            //serverTimer.Tick += new EventHandler(ServerTimer);
            //serverTimer.Interval = new TimeSpan(0, 3, 10);
            //serverTimer.Start();
        }
       
        #endregion

        #region 页面加载
        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            InitWorkList(_infotype);
            //初始化所有模块信息
            var querySysMenu = _sdc.Load(_sdc.GetSystemMenuQuery(WebContext.Current.User.UserRoles));
            querySysMenu.Completed += new EventHandler(QuerySysMenu_Completed);
        }
        #endregion

        #region 功能方法
      
        #endregion

        #region 事件处理
        //timer事件
        private void ServerTimer(object sender, EventArgs e)
        {
            InitWorkList(_infotype);
        }
        //listbox改变选择项处理事件
        private void workingList_SelectionChanged(object sender, RoutedEventArgs e)
        {
            Sys_Module menuData;
            //暂时不使用Timer
            //serverTimer.Stop();
            //serverTimer.Tick -= new EventHandler(ServerTimer);

            //if (SelectionChanged != null)
            //{
            //    SelectionChanged(this, new SelectionChangedEventArgs(e.RemovedItems, e.AddedItems));
            //}

            if (Infotype == Constants.ServerType.Project && _allSystemModule != null)
            {
                menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"]);
                string bbsForumID = "0";
                string projectID = (this.workingList.SelectedItem as WorkListInfo).ProjectID;
                //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, "False", projectID, bbsForumID);
                //ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                ProjectInfoWindow piw = new ProjectInfoWindow(menuData.ModuleID, menuData.ModuleName, menuData.FilePath, false, int.Parse(projectID), int.Parse(bbsForumID),0,0,0);
                piw.Show();
            }
            else if (Infotype == Constants.ServerType.PayableInfo && _allSystemModule !=null)
            { 
                //menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["PersonnelPage"]);
                //string payableID = (this.workingList.SelectedItem as WorkListInfo).ProjectID;
                //string strUri = string.Format("/Views/PersonnelManagement/InformationInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InformationID={4}", menuData.ModuleID,menuData.ModuleName,menuData.FilePath, "False", payableID);
                //ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"]);
                string bbsForumID = "0";
                string projectID = (this.workingList.SelectedItem as WorkListInfo).ProjectID;
                //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, "False", projectID, bbsForumID);
                //ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                ProjectInfoWindow piw = new ProjectInfoWindow(menuData.ModuleID, menuData.ModuleName, menuData.FilePath, false, int.Parse(projectID), int.Parse(bbsForumID),0,0,0);
                piw.Show();
            }
            else if (Infotype == Constants.ServerType.InvoiceInfo && _allSystemModule != null)
            {
                string title = DataConfigModel.Instance.ServerInfoList["InvoiceTitle"].ToString();
                string moduleID = DataConfigModel.Instance.ServerInfoList["InvoiceModuleID"].ToString();
                string filePath = DataConfigModel.Instance.ServerInfoList["InvoiceFilePath"].ToString();
                string invoiceID = (this.workingList.SelectedItem as WorkListInfo).ProjectID;
                string strUri = string.Format("/Views/FinanceManagement/InvoiceInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InvoiceID={4}", moduleID, title, filePath, "False", invoiceID);
                ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            }
            else if (Infotype == Constants.ServerType.CompleteProject && _allSystemModule != null)
            {
                menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"]);
                string bbsForumID = "0";
                string projectID = (this.workingList.SelectedItem as WorkListInfo).ProjectID;
                //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, "False", projectID, bbsForumID);
                //ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                ProjectInfoWindow piw = new ProjectInfoWindow(menuData.ModuleID, menuData.ModuleName, menuData.FilePath, false, int.Parse(projectID), int.Parse(bbsForumID),0,0,0);
                piw.Show();
            }
        }
        /// <summary>
        /// 处理系统菜单的数据
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void QuerySysMenu_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Sys_Module> result = (LoadOperation<Sys_Module>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    _allSystemModule = new List<Sys_Module>(result.Entities);
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        #endregion
    }
    #region 自定义类
    //自定义类，负责收集Listbox显示数据，和页面跳转参数
     public class WorkListInfo : INotifyPropertyChanged 
     {
        public string ProjectID  { get; set; }
        public string BbsForumID { get;set;  }
        public string ModelID { get; set; }
        public string Title { get; set; }
        public string Path { get; set; }
        public string StrDate { get; set; }
        public string Description { get; set; }
       //接口实现
        public event PropertyChangedEventHandler PropertyChanged;
        public void NotifyPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }
     }
     #endregion
}
