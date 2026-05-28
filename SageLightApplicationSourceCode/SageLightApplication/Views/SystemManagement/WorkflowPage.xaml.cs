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
using SageLightApplication.Lib.Converters;
using SageLightApplication.Controls;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Views.SystemManagement
{
    public partial class WorkflowPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private FlowDomainContext _fdc = new FlowDomainContext();

        private ObservableCollection<Flow_FormType> _flowFormTypeList = new ObservableCollection<Flow_FormType>();
        private Flow_FormType _flowFormType;
        private Flow_BaseInfo _flowBaseInfo;
      
        #region 初始化页面
        public WorkflowPage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            _flowBaseInfo = null;
            _flowFormType = null;
          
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
            //初始化模块和服务类型数据
            SetToobar();
            SetPageData();
            LoadFlowFormTypeList();
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
        }

        private void FlowFormTypeDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetDataFieldFormTypeData();
        }

        private void FlowBaseInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetDataFieldBaseData();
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
            if (this._fdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }

        /// <summary>
        /// 设置页面级数据
        /// </summary>
        private void SetPageData()
        {
            ObservableCollection<WorkFlowModel> tempwfms;
            tempwfms= new InitWorkFlowlList(_fdc).InitWorkFlowData();;
            myTreeView.ItemsSource = tempwfms;
            myTreeView.UpdateLayout();
        }

        //统计表单
        private void LoadFlowFormTypeList()
        {
            var query = this._fdc.Load(_fdc.GetFlow_FormTypeQuery());
            query.Completed += new EventHandler(FlowFormTypeQuery_Completed);
        }
        //对表单信息进行处理
        private void FlowFormTypeQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Flow_FormType> result = (LoadOperation<Flow_FormType>)sender;
                if (result.IsComplete)
                {
                    if (result.HasError)
                    {
                        ErrorWindow.CreateNew(result.Error);
                    }
                    else if (result.TotalEntityCount >= 1)
                    {
                        List<Flow_FormType> tempffs = result.Entities.ToList<Flow_FormType>();
                        List<Flow_FormType> needrffs = new List<Flow_FormType>();
                        //移除已删除的项
                        foreach (Flow_FormType tempff in _flowFormTypeList)
                        {
                            if (!tempffs.Contains(tempff))
                            {
                                needrffs.Add(tempff);
                            }
                        }
                        foreach (Flow_FormType tempff in needrffs)
                        {
                            _flowFormTypeList.Remove(tempff);
                        }
                        //添加新增的项
                        foreach (Flow_FormType tempff in tempffs)
                        {
                            if (!_flowFormTypeList.Contains(tempff))
                            {
                                _flowFormTypeList.Add(tempff);
                            }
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
        /// 设置数据
        /// </summary>
        private void SetDataFieldFormTypeData()
        {
            //模块绑定
            ComboBoxTree moduleComboBox = (ComboBoxTree)FlowFormTypeDataForm.FindNameInContent("ModuleComboBox");
            moduleComboBox.ItemsSource = DictionaryModel.Instance.SystemModule;
            Binding tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("ModuleID");
            tempBinding.Mode = BindingMode.TwoWay;
            moduleComboBox.SetBinding(ComboBoxTree.SelectedValueProperty, tempBinding);

            //服务类型绑定
            ComboBoxTree serviceTypeComboBox = (ComboBoxTree)FlowFormTypeDataForm.FindNameInContent("ServiceTypeComboBox");
            //形成树状结构
            List<Sys_FileDictionary> fileLevel12 = new List<Sys_FileDictionary>();
            List<Sys_FileDictionary> tempsfds = new List<Sys_FileDictionary>();
            fileLevel12.AddRange(DictionaryModel.Instance.ServiceSystemLevel1);
            if (fileLevel12.Count > 0)
            {
                if (fileLevel12[0].FileDictionaryID == 0)
                {
                    fileLevel12.RemoveAt(0);
                }
            }
            tempsfds.AddRange(DictionaryModel.Instance.ServiceSystemLevel2);
            if (tempsfds.Count > 0)
            {
                if (tempsfds[0].FileDictionaryID == 0)
                {
                    tempsfds.RemoveAt(0);
                }
            }
            fileLevel12.AddRange(tempsfds);

            serviceTypeComboBox.ItemsSource = fileLevel12;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("ServiceTypeID");
            tempBinding.Mode = BindingMode.TwoWay;
            serviceTypeComboBox.SetBinding(ComboBoxTree.SelectedValueProperty, tempBinding);
        }

        private void SetDataFieldBaseData()
        {
            //创建人绑定
            ComboBox createUserComboBox = (ComboBox)FlowBaseInfoDataForm.FindNameInContent("CreateUserComboBox");
            createUserComboBox.ItemsSource = CommonDataModel.Instance.ActiveUser;
            Binding tempBinding=new Binding();
            tempBinding.Path = new PropertyPath("CreateUserID");
            tempBinding.Mode = BindingMode.TwoWay;
            createUserComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //表单绑定
            ComboBox formTypeComboBox = (ComboBox)FlowBaseInfoDataForm.FindNameInContent("FormTypeComboBox");
            formTypeComboBox.ItemsSource = _flowFormTypeList;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("FormTypeID");
            tempBinding.Mode = BindingMode.TwoWay;
            formTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //添加节点
            DataGrid flowNodeDataGrid = (DataGrid)FlowBaseInfoDataForm.FindNameInContent("FlowNodeDataGrid");
            int flowID = (FlowBaseInfoDataForm.CurrentItem as Flow_BaseInfo).FlowID;
            flowNodeDataGrid.ItemsSource = new InitWorkFlowlList(_fdc).LoadFlowNodeData(flowID);
            //表单添加按钮
            Button addFormTypeButton = (Button)FlowBaseInfoDataForm.FindNameInContent("AddFormTypeButton");
            addFormTypeButton.IsEnabled = true;
            //节点编辑按钮
            Button toFlowNodePageButton = (Button)FlowBaseInfoDataForm.FindNameInContent("ToFlowNodePageButton");
            toFlowNodePageButton.IsEnabled = true;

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
            SetButtonStatus();
            SetDataForm();
        }

        /// <summary>
        /// 触发添加表单按钮
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void AddFormTypeButton_Click(object sender, RoutedEventArgs e)
        {
            //FlowBaseInfoDataForm.Visibility = Visibility.Collapsed;
            //FlowFormTypeDataForm.Visibility = Visibility.Visible;
            //FlowBaseInfoDataForm.CancelEdit();
            _flowFormType = new Flow_FormType();
            _flowFormType.FormTypeID = -1;
            FlowFormTypeDataForm.CurrentItem = _flowFormType;
            FlowFormTypeDataForm.BeginEdit();
            LayoutRoot.Children.Remove(FlowFormTypeDataForm);
            WorkFlowFormTypeWindow tempWFFTW = new WorkFlowFormTypeWindow(FlowFormTypeDataForm);
            tempWFFTW.ModuleID = _moduleID;
            tempWFFTW.Fdc = _fdc;
            tempWFFTW.Unloaded+=(s,te)=>
            {
                WorkFlowFormTypeWindow tempw = (WorkFlowFormTypeWindow)s;
                FlowFormTypeDataForm.Visibility = Visibility.Collapsed;
                tempw.LayoutRoot.Children.Remove(FlowFormTypeDataForm);
                LayoutRoot.Children.Insert(0,FlowFormTypeDataForm);
                Grid.SetRow(FlowFormTypeDataForm, 1);
                Grid.SetColumn(FlowFormTypeDataForm, 1);
                SetPageData();
                LoadFlowFormTypeList();
            };
          
            tempWFFTW.Show();
            //myToolbar.SaveButton.IsEnabled = true;
            //myToolbar.CancelButton.IsEnabled = true;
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
                //判断编辑表单还是流程
                if (FlowBaseInfoDataForm.Visibility == Visibility.Visible)
                {
                    FlowBaseInfoDataForm.Visibility = Visibility.Visible;
                    FlowFormTypeDataForm.Visibility = Visibility.Collapsed;
                    _flowBaseInfo = new Flow_BaseInfo();
                    _flowBaseInfo.FlowID = -1;
                    _flowBaseInfo.CreateUserID = WebContext.Current.User.UserID;
                    _flowBaseInfo.CreateTime = DateTime.Now;
                    FlowBaseInfoDataForm.CurrentItem = _flowBaseInfo;
                    FlowBaseInfoDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.CreateButton.IsEnabled = false;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
                else
                {
                    AddFormTypeButton_Click(null, new RoutedEventArgs());
                }
                
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                //判断编辑表单还是流程
                if (FlowBaseInfoDataForm.Visibility == Visibility.Visible)
                {
                    if (FlowBaseInfoDataForm.CurrentItem != null)
                    {
                        FlowBaseInfoDataForm.BeginEdit();
                        myToolbar.SaveButton.IsEnabled = true;
                        myToolbar.CancelButton.IsEnabled = true;
                        myToolbar.ModifyButton.IsEnabled = false;
                    }
                }
                else
                {
                    if (FlowFormTypeDataForm.CurrentItem != null)
                    {
                        FlowFormTypeDataForm.BeginEdit();
                        myToolbar.SaveButton.IsEnabled = true;
                        myToolbar.CancelButton.IsEnabled = true;
                    }
                }

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                //判断保存表单还是流程
                if (FlowBaseInfoDataForm.Visibility == Visibility.Visible)
                {
                    if (FlowBaseInfoDataForm.ValidateItem())
                    {
                        myBusyIndicator.IsBusy = true;
                        Flow_BaseInfo fb = FlowBaseInfoDataForm.CurrentItem as Flow_BaseInfo;
                        string[] tempstrs = new string[2];
                        tempstrs[0] = fb.FlowID.ToString();
                        if (fb.Version != null)
                        {
                            tempstrs[1] = fb.Version.ToString();
                        }
                        else
                        {
                            tempstrs[1] = "0";
                        }

                        _fdc.HasSameNameItem("Flow_BaseInfo", fb.FlowName, tempstrs, c =>
                        {
                            if (c.Value)
                            {
                                myBusyIndicator.IsBusy = false;
                                MessageBox.Show(PageStrings.WorkflowPage_BaseInfoReduplicateName, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            }
                            else
                            {
                                SaveFlowBaseInfoData(fb);
                            }
                        }, null);
                        
                    }
                }
                else
                {
                    if (FlowFormTypeDataForm.ValidateItem())
                    {
                        myBusyIndicator.IsBusy = true;
                        SaveFlowFormTypeData(FlowFormTypeDataForm.CurrentItem as Flow_FormType);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (this.myTreeView.SelectedItem != null)
                {
                    DeleteWorkFlowData();
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                if (FlowBaseInfoDataForm.Visibility == Visibility.Visible)
                {
                    FlowBaseInfoDataForm.CancelEdit();
                    myToolbar.CancelButton.IsEnabled = false;
                }
                else
                {
                    FlowFormTypeDataForm.CancelEdit();
                    myToolbar.CancelButton.IsEnabled = false;
                }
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

        #region 页面处理方法

        /// <summary>
        /// 设置选择的用户数据
        /// </summary>
        private void SetDataForm()
        {
            if (myTreeView.SelectedItem != null)
            {
                //如果之前有内容忽略改动
                if (FlowBaseInfoDataForm.CurrentItem != null)
                {
                    FlowBaseInfoDataForm.CancelEdit();
                    myToolbar.CancelButton.IsEnabled = false;
                }
                if (FlowFormTypeDataForm.CurrentItem != null)
                {
                    FlowFormTypeDataForm.CancelEdit();
                    myToolbar.CancelButton.IsEnabled = false;
                }

                WorkFlowModel tempWFM = myTreeView.SelectedValue as WorkFlowModel;

                switch (tempWFM.Style)
                {
                    case 0:
                        FlowBaseInfoDataForm.CurrentItem = null;
                        FlowBaseInfoDataForm.Visibility = Visibility.Collapsed; 
                        FlowFormTypeDataForm.Visibility = Visibility.Visible;
                        FlowFormTypeDataForm.CurrentItem = tempWFM.Value as Flow_FormType;
                        break;
                    case 1:
                        FlowFormTypeDataForm.CurrentItem = null;
                        FlowFormTypeDataForm.Visibility = Visibility.Collapsed;
                        FlowBaseInfoDataForm.Visibility = Visibility.Visible;
                        FlowBaseInfoDataForm.CurrentItem = tempWFM.Value as Flow_BaseInfo;
                        break;
                    case 2:
                        FlowBaseInfoDataForm.CurrentItem = tempWFM.Value as Flow_Node;
                        break;
                }
                
            }
        }


        private void ToFlowNodePageButton_Click(object sender, RoutedEventArgs e)
        {
            //获得表单作用于那个模块
            Flow_BaseInfo tempwfm = (Flow_BaseInfo)FlowBaseInfoDataForm.CurrentItem;
            if (tempwfm.FlowID != -1)
            {
                _fdc.GetModuleIDByFlowID(tempwfm.FlowID, c =>
                    {
                        if (c.IsComplete)
                        {
                            FlowNodeHyperLink(tempwfm.FlowID, c.Value);
                        }
                    }, null);
            }
            else
            {
                MessageBox.Show(PageStrings.WorkflowPage_BaseInfoNeedSave, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
            }
        }

        //显示指定流程的节点信息
        private void FlowNodeHyperLink(int flowID, string moduleID)
        {
            string strUri = string.Format("/Views/SystemManagement/WorkFlowNodePage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&FlowID={4}&ModuleID={5}", _moduleID, Title, _modulePath, _allowOpen, flowID, moduleID);
            this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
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
                        if (FlowBaseInfoDataForm.Visibility == Visibility.Visible)
                        {
                            MessageBox.Show(PageStrings.WorkflowPage_BaseInfoSaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else
                        {
                            MessageBox.Show(PageStrings.WorkflowPage_FormTypeSaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            LoadFlowFormTypeList();
                        }
                        SetPageData();
                        SetButtonStatus();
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
                        if (FlowBaseInfoDataForm.Visibility == Visibility.Visible)
                        {
                            MessageBox.Show(PageStrings.WorkflowPage_BaseInfoDeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            FlowBaseInfoDataForm.CurrentItem = null;
                        }
                        else
                        {
                            MessageBox.Show(PageStrings.WorkflowPage_FormTypeDeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            FlowFormTypeDataForm.CurrentItem = null;
                            LoadFlowFormTypeList();
                        }
                        if (FlowBaseInfoDataForm.CurrentItem != null)
                        {
                            FlowBaseInfoDataForm.Visibility = Visibility.Visible;
                            FlowFormTypeDataForm.Visibility = Visibility.Collapsed;
                        }
                        else
                        {
                            FlowBaseInfoDataForm.Visibility = Visibility.Collapsed;
                            FlowFormTypeDataForm.Visibility = Visibility.Visible;
                        }
                        SetPageData();
                        SetButtonStatus();
                    }
                }
                else if (submitOperation.HasError)
                {
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        /// <summary>
        /// 保存流程信息
        /// </summary>
        /// <param name="currentFF"></param>
        public void SaveFlowFormTypeData(Flow_FormType currentFF)
        {
            try
            {
                Flow_FormType fb;
                this.FlowFormTypeDataForm.CommitEdit();
                if (currentFF.FormTypeID == -1)
                {
                    //生成用户代码
                    fb = currentFF;

                    this._fdc.Flow_FormTypes.Add(fb);
                    this._fdc.SubmitChanges(SubmitCallback, null);
                }
                else
                {
                    //修改用户信息
                    this._fdc.SubmitChanges(SubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.FlowFormTypeDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }
        }

        /// <summary>
        /// 删除信息
        /// </summary>
        /// <param name="currentFB"></param>
        private void DeleteWorkFlowData()
        {
            if (FlowBaseInfoDataForm.Visibility == Visibility.Visible)
            {
                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.WorkflowPage_DeleteingBaseInfoItem, (this.myTreeView.SelectedItem as WorkFlowModel).Caption), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                if (result == MessageBoxResult.OK)
                {
                    Flow_BaseInfo ff = (myTreeView.SelectedItem as WorkFlowModel).Value as Flow_BaseInfo;
                    _fdc.HasSameItem("Flow_Node", ff.FlowID, c =>
                    {
                        if (c.Value)
                        {
                            myBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.WorkflowPage_FlowNodeReduplicate, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else
                        {
                            _fdc.Flow_BaseInfos.Remove(ff);
                            _fdc.SubmitChanges(DeleteCallback, null);
                        }
                    }, null);
                   
                }
            }
            else
            {
                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.WorkflowPage_DeleteingFormTypeItem, (this.myTreeView.SelectedItem as WorkFlowModel).Caption), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                if (result == MessageBoxResult.OK)
                {
                    Flow_FormType fb = (myTreeView.SelectedItem as WorkFlowModel).Value as Flow_FormType;
                    _fdc.HasSameItem("Flow_BaseInfo", fb.FormTypeID, c =>
                    {
                        if (c.Value)
                        {
                            myBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.WorkflowPage_BaseInfoReduplicate, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else
                        {
                            _fdc.Flow_FormTypes.Remove(fb);
                            _fdc.SubmitChanges(DeleteCallback, null);
                        }
                    }, null);

                }
            }
        }

        /// <summary>
        /// 保存流程信息
        /// </summary>
        /// <param name="currentFB"></param>
        private void SaveFlowBaseInfoData(Flow_BaseInfo currentFB)
        {
            try
            {
                Flow_BaseInfo fb;
                this.FlowBaseInfoDataForm.CommitEdit();
                if (currentFB.FlowID == -1)
                {
                    //生成用户代码
                    fb = currentFB;

                    this._fdc.Flow_BaseInfos.Add(fb);
                    this._fdc.SubmitChanges(SubmitCallback, null);
                }
                else
                {
                    //修改用户信息
                    this._fdc.SubmitChanges(SubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.FlowBaseInfoDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.ToString());
            }            
        }
        #endregion       

    }
}
