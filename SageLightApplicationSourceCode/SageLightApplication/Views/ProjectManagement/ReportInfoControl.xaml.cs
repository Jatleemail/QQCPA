using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Data;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;
using System.Collections.ObjectModel;
using SageLightApplication.Models;
using SageLightApplication.Assets.Resources;
using System.IO;
using SageLightApplication.Helpers;
using SageLightApplication.Windows;
using SageLightApplication.Lib.Definitions;
using System.Collections.Generic;
using System.Linq;
using SageLightApplication.Lib.Helper;

namespace SageLightApplication.Views.ProjectManagement
{
    public partial class ReportInfoControl : UserControl, IProjectControl
    {
        #region 属性设置

        public ProjectInfoWindow ParentPage { get; set; }
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        public PagedCollectionView ReportCollectionView { get; set; }
        public ObservableCollection<Proj_ReportInfo> _reportInfoList = 
            new ObservableCollection<Proj_ReportInfo>();
        List<Sys_FileDictionary> _sunServiceList = new List<Sys_FileDictionary>();
        private string _projectNumber;
        private string _modulePath;

        public string ProjectNumber
        {
            get { return _projectNumber; }
            set { _projectNumber = value; }
        }

        private bool _isNewReport = false;
        #endregion

        #region 初始化信息
        public ReportInfoControl()
        {
            InitializeComponent();
            ReportDataForm.CommandButtonsVisibility = DataFormCommandButtonsVisibility.Cancel;
        }

        public void SetProjectNumber(string projectNumber)
        {
            TextBox number = (TextBox)ReportDataForm.FindNameInContent("ReportNumTextBox");
            if (number != null && projectNumber != null)
            {
                number.Text = ProjectNumber;
            }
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

        #region 实现接口IProjectControl
        private string _moduleSubID = "002";
        public string ModuleSubID
        {
            get { return _moduleSubID; }
        }

        int _projectID;
        public int ProjectID
        {
            get { return _projectID; }
            set { _projectID = value; }
        }

        public void CreateData()
        {
            Proj_ReportInfo report = new Proj_ReportInfo();
            _reportInfoList.Add(report);
            ReportDataForm.CurrentIndex = _reportInfoList.Count - 1;
            ReportDataForm.CurrentItem = report;
            ReportDataForm.BeginEdit();
            _isNewReport = true;
            ReportFileBox.IsEnabled = false;
            ReportDataForm.CommandButtonsVisibility = System.Windows.Controls.DataFormCommandButtonsVisibility.None;
            ParentPage.ProjectToolbar.DisableAllButton();
            //创建时，保存、取消、论坛、返回按钮点击有效
            ParentPage.ProjectToolbar.SaveButton.IsEnabled = true;
            ParentPage.ProjectToolbar.CancelButton.IsEnabled = true;
            ParentPage.ProjectToolbar.BBSButton.IsEnabled = true;
            ParentPage.ProjectToolbar.BackButton.IsEnabled = true;
            ParentPage.ProjectToolbar.GotoButton.IsEnabled = true;
            ParentPage.ProjectToolbar.StartButton.IsEnabled = true;
        }

        public void ModifyData()
        {
            if (ReportDataForm.CurrentItem != null)
            {
                ReportDataForm.BeginEdit();
                short status = (ParentPage.BasicInfoControl.BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Status;
                if (DataConfigModel.Instance.ProjectStatus["Complete"].DatabaseValue == status
                    && !WebContext.Current.User.isProjectChangeUser)
                {
                    IList<DataField> ilist = ReportDataForm.ChildrenOfType<DataField>();
                    foreach (DataField df in ilist)
                    {
                        switch (df.Name)
                        {
                            case "SunnumField":
                                df.IsEnabled = false;
                                break;
                            case "SunServiceField":
                                df.IsEnabled = false;
                                break;
                            case "ReportTimeField":
                                df.IsEnabled = false;
                                break;
                            case "MethodField":
                                df.IsEnabled = false;
                                break;
                            case "SignField":
                                df.IsEnabled = false;
                                break;
                            case "NumField":
                                df.IsEnabled = false;
                                break;
                            case "ServiceOrgField":
                                df.IsEnabled = false;
                                break;
                            case "BeginTimeField":
                                df.IsEnabled = false;
                                break;
                            case "EndTimeField":
                                df.IsEnabled = false;
                                break;
                        }
                    }
                }
                ReportDataForm.CommandButtonsVisibility = System.Windows.Controls.DataFormCommandButtonsVisibility.None;
                //修改时，创建、修改、删除、刷新按钮点击无效               
                ParentPage.ProjectToolbar.DisableAllButton();
                //修改时，保存、取消、刷新按钮点击有效
                ParentPage.ProjectToolbar.SaveButton.IsEnabled = true;
                ParentPage.ProjectToolbar.CancelButton.IsEnabled = true;
                ParentPage.ProjectToolbar.BBSButton.IsEnabled = true;
                ParentPage.ProjectToolbar.GotoButton.IsEnabled = true;
                ParentPage.ProjectToolbar.StartButton.IsEnabled = true;
            }
        }

        public void SaveData()
        {
            ParentPage.ProjectBusyIndicator.IsBusy = true;
            if ((ReportDataForm.CurrentItem as Proj_ReportInfo).ProjectID == 0)
            {
                //新增报告信息
                (ReportDataForm.CurrentItem as Proj_ReportInfo).ProjectID = ProjectID;

                if ((ReportDataForm.CurrentItem as Proj_ReportInfo).CreateTime == null)
                {
                    (ReportDataForm.CurrentItem as Proj_ReportInfo).CreateTime = DateTime.Now;
                }
                (ReportDataForm.CurrentItem as Proj_ReportInfo).TransationGUID = Guid.NewGuid().ToString().ToUpper();
                (ReportDataForm.CurrentItem as Proj_ReportInfo).CreateUserID = WebContext.Current.User.UserID;
                //报告修改流程默认为未开始
                (ReportDataForm.CurrentItem as Proj_ReportInfo).Status = (Int16)DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue;
                _projectContext.Proj_ReportInfos.Add(ReportDataForm.CurrentItem as Proj_ReportInfo);
            }
            ReportDataForm.CommitEdit();
            if (ReportDataForm.ValidateItem())
            {
                _projectContext.SubmitChanges(c =>
                {
                    ParentPage.ProjectBusyIndicator.IsBusy = false;
                    if (c.IsComplete)
                    {
                        ReportFileBox.Directory = System.IO.Path.Combine(this._modulePath, (ReportDataForm.CurrentItem as Proj_ReportInfo).ReportID.ToString());
                        MessageBox.Show(PageStrings.Reportpage_SaveSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        //如果为新建报告信息保存
                        if (_isNewReport)
                        {
                            _isNewReport = false;
                            ReportFileBox.IsEnabled = true;
                        }
                        //保存成功后，创建、修改、删除、刷新按钮有效
                        ParentPage.ProjectToolbar.CreateButton.IsEnabled = true;
                        ParentPage.ProjectToolbar.DeleteButton.IsEnabled = true;
                        ParentPage.ProjectToolbar.RefreshButton.IsEnabled = true;
                        ParentPage.ProjectToolbar.ModifyButton.IsEnabled = true;

                        //保存成功后，取消按钮无效
                        ParentPage.ProjectToolbar.CancelButton.IsEnabled = false;
                        ParentPage.ProjectToolbar.SaveButton.IsEnabled = false;
                        (ReportDataForm.CurrentItem as Proj_ReportInfo).SunServiceTypeID = (ReportCollectionView.CurrentItem as Proj_ReportInfo).SunServiceTypeID;
                        //ParentPage.BasicInfoControl.FlowContext.SendReportChangeSEM(
                        //    ParentPage.ProjectID, 
                        //    ParentPage.ProjectName, 
                        //    ParentPage.ProjectNumber, 
                        //    ParentPage.ProjectGUID, 
                        //    WebContext.Current.User.Name, 
                        //    WebContext.Current.User.UserID, 
                        //    string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", 
                        //        ParentPage.ModuleID, ParentPage.Title, ParentPage.ProjectModulePath, ParentPage.AllowOpen, (ParentPage.BasicInfoControl.BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID, 0)
                        //    );
                    }
                    else if (c.HasError)
                    {
                        ErrorWindow.CreateNew(c.Error.InnerException);
                    }
                }, null);
            }
            else
            {
                ParentPage.ProjectBusyIndicator.IsBusy = false;
            }
                   
        }

        public bool DeleteData()
        {
            bool isDeleted = false;
            ParentPage.ProjectBusyIndicator.IsBusy = true;
            if (ReportDataForm.CurrentItem != null)
            {
                this._projectContext.HasSignReport((ReportDataForm.CurrentItem as Proj_ReportInfo).ReportID, h =>
                {
                    if (h.IsComplete && !h.Value)
                    {
                        
                        isDeleted = true;
                        _projectContext.Proj_ReportInfos.Remove(ReportDataForm.CurrentItem as Proj_ReportInfo);
                        _projectContext.SubmitChanges(c =>
                        {
                            ParentPage.ProjectBusyIndicator.IsBusy = false;
                            if (c.IsComplete)
                            {
                                isDeleted = true;
                                MessageBox.Show(PageStrings.Reportpage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                                ReportCollectionView.Remove(ReportDataForm.CurrentItem as Proj_ReportInfo);
                            }
                            else if (c.HasError)
                            {
                                ErrorWindow.CreateNew(c.Error.InnerException);
                            }
                        }, null);

                    }
                    else
                    {
                        MessageBox.Show(PageStrings.Reportpage_DeleteFailed, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                }, null);
            }
            return isDeleted;
        }


        public void RefreshData()
        {
            this.DataContext = this;
            var query = this._projectContext.Load(this._projectContext.GetProj_ReportInfoByProjectIDQuery(ParentPage.ProjectID));
            query.Completed += new System.EventHandler(ReportQuery_Completed);
        }

        public void Release()
        {
            throw new NotImplementedException();
        }

        public void CancelEdit()
        {
            ReportDataForm.CancelEdit();
            //如果是新建报告信息取消, 则文件管理回复可用
            if (_isNewReport)
            {
                _isNewReport = false;
                ReportFileBox.IsEnabled = true;
                _reportInfoList.RemoveAt(_reportInfoList.Count - 1);
            }
            //创建、修改、删除、刷新按钮有效
            ParentPage.ProjectToolbar.RefreshButton.IsEnabled = true;
            SetToolbarStatus();
            //保存成功后，取消按钮无效
            ParentPage.ProjectToolbar.CancelButton.IsEnabled = false;
            ParentPage.ProjectToolbar.SaveButton.IsEnabled = false;
        }

        public void StartProject()
        {
            //throw new NotImplementedException();
            //ParentPage.BasicInfoControl.StartProject();
        }

        public void SetFlowProject()
        {
            ParentPage.BasicInfoControl.SetFlowProject();
        }
        #endregion

        #region 事件处理
        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            SetModulePath();
            RefreshData();
            ParentPage.ProjectToolbar.CancelButton.IsEnabled = false;
            ReportDataGrid.CancelEdit();
        }

        private void SetToolbarStatus()
        {
            //判断项目状态，只有在项目处理过程,完成，审核中允许新建修改
            //todo: 需要根据不同阶段，可以修改不同的字段，比如: 完成状态
            if (DataConfigModel.Instance.ProjectStatus["Process"].DatabaseValue == ParentPage.ProjectStatusID
                || DataConfigModel.Instance.ProjectStatus["Complete"].DatabaseValue == ParentPage.ProjectStatusID
                || DataConfigModel.Instance.ProjectStatus["Verify"].DatabaseValue == ParentPage.ProjectStatusID
                || DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue == ParentPage.ProjectStatusID)
            {
                ParentPage.ProjectToolbar.CreateButton.IsEnabled = true;
                ParentPage.ProjectToolbar.ModifyButton.IsEnabled = true;
                ParentPage.ProjectToolbar.DeleteButton.IsEnabled = true;
            }
            else
            {
                ParentPage.ProjectToolbar.CreateButton.IsEnabled = false;
                ParentPage.ProjectToolbar.ModifyButton.IsEnabled = false;
                ParentPage.ProjectToolbar.DeleteButton.IsEnabled = false;
            }                     
        }

        private void ReportQuery_Completed(object sender, EventArgs e)
        {
            LoadOperation<Proj_ReportInfo> result = (LoadOperation<Proj_ReportInfo>)sender;
            if (result.IsComplete)
            {
                if (result.TotalEntityCount >= 1)
                {
                    _reportInfoList.Clear();
                    foreach (Proj_ReportInfo report in result.Entities)
                    {
                        _reportInfoList.Add(report);
                    }
                    SetProjectNumber(_projectNumber);
                    ReportFileBox.IsEnabled = true;
                }
                else
                {
                    //如果没有报告信息，则不能上传文件
                    ReportFileBox.IsEnabled = false;
                }
                ReportCollectionView = new PagedCollectionView(_reportInfoList);
                if (ReportCollectionView.Count == 0)
                {
                    ParentPage.ProjectToolbar.DeleteButton.IsEnabled = false;
                }
                ParentPage.ProjectToolbar.SaveButton.IsEnabled = false;
                this.DataContext = ReportCollectionView;
                SetToolbarStatus();
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }

        //DataForm内容载入
        private void ReportDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            ComboBox report = (ComboBox)ReportDataForm.FindNameInContent("ReportMethodComboBox");
            if (report != null)
            {
                report.ItemsSource = DictionaryModel.Instance.ReportType;
            }

            ComboBox reportPick = (ComboBox)ReportDataForm.FindNameInContent("PickupComboBox");
            if (reportPick !=null)
            {            
                reportPick.ItemsSource = DictionaryModel.Instance.ReportTakenType;
            }
            TextBox serviceText = (TextBox)this.ReportDataForm.FindNameInContent("ServiceOrgTextBox");
            if (serviceText != null && serviceText.Tag != null)
            {
                _cdc.GetSplitIDToName("Cust_Organization", serviceText.Tag.ToString(), lo =>
                {
                    if (lo.IsComplete)
                    {
                        serviceText.Text = lo.Value;
                    }
                }, null);
            }
            _sunServiceList.Clear();
            IEnumerator<Sys_FileDictionary> ie = DictionaryModel.Instance.ServiceSystemLevel3.Where(c => c.ParentID == ParentPage.CurrentProject.ServiceTypeID).GetEnumerator();
            while (ie.MoveNext())
            {
                Sys_FileDictionary sunType = new Sys_FileDictionary();
                sunType.FileDictionaryID = ie.Current.FileDictionaryID;
                sunType.Name = ie.Current.Name;
                _sunServiceList.Add(sunType);
            }
            ComboBox sunService = (ComboBox)ReportDataForm.FindNameInContent("SunServiceComboBox");
            if (sunService != null)
            {            
                sunService.ItemsSource = _sunServiceList;
            }

            SetProjectNumber(_projectNumber);
        }

        private void ReportDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ReportDataForm.CurrentItem != null)
            {
                //如果改变选择行，则取消编辑
                ReportDataForm.CancelEdit();
                //如果是新建数据没有保存，则取消新建数据
                if (_isNewReport)
                {
                    _isNewReport = false;
                    _reportInfoList.RemoveAt(_reportInfoList.Count - 1);
                }
                //保存成功后，创建、修改、删除、刷新按钮有效
                ParentPage.ProjectToolbar.RefreshButton.IsEnabled = true;
                SetToolbarStatus();
                //保存成功后，取消按钮无效
                ParentPage.ProjectToolbar.CancelButton.IsEnabled = false;
                ParentPage.ProjectToolbar.SaveButton.IsEnabled = false;
                if (ReportDataForm.CurrentItem != null)
                {
                    if ((ReportDataForm.CurrentItem as Proj_ReportInfo).ReportID != 0)
                        ReportFileBox.Directory = System.IO.Path.Combine(this._modulePath, (ReportDataForm.CurrentItem as Proj_ReportInfo).ReportID.ToString());
                }
            }
        }

        private void ReportHistoryControl_Loaded(object sender, RoutedEventArgs e)
        {
            (sender as ReportHistoryControl).ParentPage = this.ParentPage;
            if ((int)(sender as ReportHistoryControl).Tag > 0)
            {
                (sender as ReportHistoryControl).ReportID = (int)(sender as ReportHistoryControl).Tag;
            }
        }

        private void SignSelectedButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            
            Proj_ReportInfo tempReport = ReportDataForm.CurrentItem as Proj_ReportInfo;
            if (tempReport.AccountantLeader != null)
            {
                string[] ids = tempReport.AccountantLeader.ToString().Split(',');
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
                    (ReportDataForm.CurrentItem as Proj_ReportInfo).AccountantLeader = tempmsw.ItemsToString(tempmsw.ItemStatusList);

                }
            };
            userMSW.Show();
        }

        private void HistoryRecordButton_Click(object sender, RoutedEventArgs e)
        {
            int reportID = (ReportCollectionView.CurrentItem as Proj_ReportInfo).ReportID;
            if (reportID == 0)
            {
                MessageBox.Show(PageStrings.ProjectInfoPage_ReportInfoControlNewReport, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
            }
            else
            {
                //ReportHistoryWindow historyWin = new ReportHistoryWindow(ParentPage, reportID, (ReportCollectionView.CurrentItem as Proj_ReportInfo).TransationGUID);
                //historyWin.Show();
                ReportHistoryListWindow listWin = new ReportHistoryListWindow(ParentPage, reportID);
                listWin.Show();
            }
        }

        private void HistoryRecordButton_Loaded(object sender, RoutedEventArgs e)
        {
            //if (DataConfigModel.Instance.ProjectStatus["Complete"].DatabaseValue == ParentPage.ProjectStatusID ||
            //    DataConfigModel.Instance.ProjectStatus["Finish"].DatabaseValue == ParentPage.ProjectStatusID)
            //{
            //    (sender as Button).IsEnabled = true;
            //}
            //else
            //{
            //    (sender as Button).IsEnabled = false;
            //}            
            if ((sender as Button).DataContext != null)
            {
                _projectContext.Load(_projectContext.GetProj_SignReportQuery().Where(c=>c.ReportID==((sender as Button).DataContext as Proj_ReportInfo).ReportID), LoadBehavior.RefreshCurrent,
                    s =>
                    {
                        if (s.Entities.Count() > 0)
                        {
                            (sender as Button).Content = "修改" + s.Entities.Count().ToString() + "次";
                        }
                        else
                        {
                            (sender as Button).Content = "修改0次";
                        }
                    }, null);
                //(sender as Button).Content ="修改"+ _projectContext.Proj_SignReports.Where(c => c.ReportID == ((sender as Button).DataContext as Proj_ReportInfo).ReportID).Count().ToString() + "次";
            }

        }

        private void SunServiceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ReportCollectionView.CurrentItem != null && (sender as ComboBox).SelectedItem != null)
            {
                (ReportCollectionView.CurrentItem as Proj_ReportInfo).SunServiceTypeID =
                    ((sender as ComboBox).SelectedItem as Sys_FileDictionary).FileDictionaryID;
            }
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

        private string ItemsToString(ObservableCollection<MultiSelectItemStatus> items, bool isGetName, string result="")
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

        private void ModifyServiceTargetButton_Click(object sender, RoutedEventArgs e)
        {
            CustomerSelectedItem();
        }

        private void CustomerSelectedItem()
        {
            string[] idArray = new string[] { };
            TextBox text = (TextBox)ReportDataForm.FindNameInContent("ServiceOrgTextBox");        
            if (text != null && text.Tag != null)
            {
                idArray = text.Tag.ToString().Split(',');
            }
            ListBoxWithCheckBoxWindow lbcb = new ListBoxWithCheckBoxWindow(WindowSourceType.customer, idArray, true, false);
            lbcb.Unloaded += lbcb_Unloaded;
            lbcb.Show();
        }

        void lbcb_Unloaded(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow lbcb = sender as ListBoxWithCheckBoxWindow;
            List<object> list = lbcb.ReturnList;
            Proj_ReportInfo tempcb = ReportDataForm.CurrentItem as Proj_ReportInfo;
            TextBox text = (TextBox)ReportDataForm.FindNameInContent("ServiceOrgTextBox");
            
            if (text != null && list.Count > 0)
            {
                tempcb.ServiceCampanyID = 0;
                text.Text = string.Empty;
                foreach (spGetCust_OrganizationByCondition_Result result in list)
                {
                    tempcb.ServiceCampanyID = result.CustID;
                    text.Text += result.Name + "，";
                }
            }
        }

    }
}
