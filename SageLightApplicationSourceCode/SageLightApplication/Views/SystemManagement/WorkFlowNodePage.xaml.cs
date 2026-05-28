using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ServiceModel.DomainServices.Client;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Helpers;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Windows;

namespace SageLightApplication.Views.SystemManagement
{
    public partial class WorkFlowNodePage : Page
    {

        /// <summary>
        /// 节点对象
        /// </summary>
        private static ObservableCollection<Flow_Node> _flowNodes = new ObservableCollection<Flow_Node>();
        public static ObservableCollection<Flow_Node> FlowNodes
        {
            get { return _flowNodes; }
            set { _flowNodes = value; }
        }

        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private FlowDomainContext _fdc = new FlowDomainContext();
        private Flow_Node _newFlowNode;
        //流程ID
        private int _flowID;
        public int FlowID
        {
            get { return _flowID; }
            set 
            {
                _flowID = value;
                SetPageData();
            }
        }

        private string _moduleIDForFlow = string.Empty;

        #region 初始化页面
        public WorkFlowNodePage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            this._newFlowNode = null;
            _flowID = -1;
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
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

                if (this.NavigationContext.QueryString.ContainsKey("ModuleID"))
                    this._moduleIDForFlow = this.NavigationContext.QueryString["ModuleID"];

                if (this.NavigationContext.QueryString.ContainsKey("FlowID"))
                {
                    int.TryParse(this.NavigationContext.QueryString["FlowID"], out this._flowID);
                    SetPageData();
                }
                    
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
            SetPageData();
            _flowNodes.Clear();
        }

        private void myDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetDataFieldData();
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
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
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
            if (_flowID != -1)
            {
                ObservableCollection<WorkFlowModel> tempwfm = new InitWorkFlowlList(_fdc).LoadFlowNodeData(_flowID);
                myTreeView.ItemsSource = tempwfm;
                myTreeView.UpdateLayout(); 
            }
        }

        /// <summary>
        /// 设置数据
        /// </summary>
        private void SetDataFieldData()
        {
            Binding tempBinding;
            //状态
            ComboBox statusComboBox = (ComboBox)myDataForm.FindNameInContent("statusComboBox");
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Status");
            tempBinding.Mode = BindingMode.TwoWay;
            statusComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            if (_moduleIDForFlow == DataConfigModel.Instance.ModuleIDByPage["SunInvoicePage"])
            {
                statusComboBox.SetValue(ComboBox.SelectedValuePathProperty, "DictionaryID");
                statusComboBox.ItemsSource = DictionaryModel.Instance.InvoiceState;
            }
            else
            {
                statusComboBox.SetValue(ComboBox.SelectedValuePathProperty, "ProjectDictionaryID");
                statusComboBox.ItemsSource = DictionaryModel.Instance.ProjectStatus;
            }
            
            //流传规则
            ComboBox circulationRuleComboBox = (ComboBox)myDataForm.FindNameInContent("CirculationRuleComboBox");
            circulationRuleComboBox.ItemsSource = DictionaryModel.Instance.CirculationRule;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("CirculationRule");
            tempBinding.Mode = BindingMode.TwoWay;
            circulationRuleComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //流传方式
            ComboBox circulationMethodComboBox = (ComboBox)myDataForm.FindNameInContent("CirculationMethodComboBox");
            circulationMethodComboBox.ItemsSource = DictionaryModel.Instance.CirculationMethod;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("CirculationMethod");
            tempBinding.Mode = BindingMode.TwoWay;
            circulationMethodComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
        }

        #endregion

        #region 页面事件响应

        private void ModifyRoleButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Flow_Node tempFN = myDataForm.CurrentItem as Flow_Node;
            if (tempFN.Roles != null && !tempFN.Roles.Equals(""))
            {
                string[] ids = tempFN.Roles.Split(',');
                object[] idsint = StringArrayToIntArray(ids);
                userMSW = new MultiSelectWindow(idsint, Constants.MultiSelectItemType.UserRole);
            }
            else
            {
                userMSW = new MultiSelectWindow(Constants.MultiSelectItemType.UserRole, false);
            }

            userMSW.Unloaded += (s, te) =>
            {
                MultiSelectWindow tempmsw = s as MultiSelectWindow;
                if (tempmsw.DialogResult == true)
                {
                    tempFN.Roles = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                }
            };
            userMSW.Show();
        }

        private void ModifyNextNodeButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Flow_Node tempFN = myDataForm.CurrentItem as Flow_Node;
            List<Flow_Node> tempfns = new List<Flow_Node>();
            if (_flowNodes != null)
            {
                if (_flowNodes.Count == 0)
                {
                    ObservableCollection<WorkFlowModel> tempwfms = myTreeView.ItemsSource as ObservableCollection<WorkFlowModel>;
                    foreach (WorkFlowModel tempwf in tempwfms)
                    {
                        _flowNodes.Add(tempwf.Value as Flow_Node);
                    }
                }
                tempfns = _flowNodes.Where(c => c.NodeID != tempFN.NodeID).ToList();
            }

            if (tempfns != null)
            {
                if (tempfns.Count > 0)
                {
                    if (tempFN.NextNode != null && !tempFN.NextNode.Equals(""))
                    {
                        string[] ids = tempFN.NextNode.Split(',');
                        object[] idsint = StringArrayToIntArray(ids);
                        userMSW = new MultiSelectWindow(idsint, tempfns, Constants.MultiSelectItemType.NextNode);
                    }
                    else
                    {
                        userMSW = new MultiSelectWindow(tempfns, Constants.MultiSelectItemType.NextNode);
                    }

                    userMSW.Unloaded += (s, te) =>
                    {
                        MultiSelectWindow tempmsw = s as MultiSelectWindow;
                        if (tempmsw.DialogResult == true)
                        {
                            tempFN.NextNode = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                        }
                    };
                    userMSW.Show();
                }
            }
        }

        private void ModifyUserButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Flow_Node tempFN = myDataForm.CurrentItem as Flow_Node;
            if (tempFN.Users != null && !tempFN.Users.Equals(""))
            {
                string[] ids = tempFN.Users.Split(',');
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
                        tempFN.Users = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                    }
                };
            userMSW.Show();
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

        /// <summary>
        /// 用户树选择方法
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            //如果之前有内容忽略改动
            if (myDataForm.CurrentItem != null)
            {
                myDataForm.CancelEdit();
                myToolbar.CancelButton.IsEnabled = false;
            }

            SetButtonStatus();
            SetDataForm();
        }

        /// <summary>
        /// 生成编号CheckBox发生改变
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void CreateNumberCheckBox_Click(object sender, RoutedEventArgs e)
        {
            CheckBox tempchk = (CheckBox)sender;
            List<Flow_Node> tempfns = new List<Flow_Node>();
            Flow_Node tempFN = myDataForm.CurrentItem as Flow_Node;

            //如果选择要生成编号则判断其他节点时候有选中生成编号的，如有则提示并处理
            if (tempchk.IsChecked == true)
            {
                //获取当前流程所有节点
                if (_flowNodes != null)
                {
                    if (_flowNodes.Count == 0)
                    {
                        ObservableCollection<WorkFlowModel> tempwfms = myTreeView.ItemsSource as ObservableCollection<WorkFlowModel>;
                        foreach (WorkFlowModel tempwf in tempwfms)
                        {
                            _flowNodes.Add(tempwf.Value as Flow_Node);
                        }
                    }
                    tempfns = _flowNodes.Where(c => c.NodeID != tempFN.NodeID).ToList();
                }

                if (tempfns != null)
                {
                    if (tempfns.Count > 0)
                    {
                        if (tempfns.Any(c => c.isCreateNumber.Equals(true)))
                        {
                            MessageBoxResult result = MessageBox.Show(PageStrings.WorkFlowNodePage_WithCreateNumber, OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                            if (result == MessageBoxResult.Cancel)
                            {
                                tempchk.IsChecked = false;
                            }
                        }
                    }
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
                _newFlowNode = new Flow_Node();
                _newFlowNode.NodeID = -1;
                _newFlowNode.FlowID = _flowID;
                this.myDataForm.CurrentItem = _newFlowNode;
                myDataForm.BeginEdit();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.CreateButton.IsEnabled = false;
                myToolbar.ModifyButton.IsEnabled = false;
                myToolbar.DeleteButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (myDataForm.CurrentItem != null)
                {
                    myDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (myDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Flow_Node fn = myDataForm.CurrentItem as Flow_Node;
                    string[] tempstrs = new string[2];
                    tempstrs[0] = fn.NodeID.ToString();
                    tempstrs[1] = _flowID.ToString();
                    _fdc.HasSameNameItem("Flow_Node",fn.NodeName, tempstrs, c =>
                    {
                        if (c.Value)
                        {
                            myBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.WorkFlowNodePage_ReduplicateName, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else
                        {
                            SaveData(fn);
                        }
                    }, null);
                }                
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (this.myTreeView.SelectedItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.WorkFlowNodePage_DeleteingItem, (this.myTreeView.SelectedItem as WorkFlowModel).Caption), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        myBusyIndicator.IsBusy = true;
                        Flow_Node fn = (myTreeView.SelectedItem as WorkFlowModel).Value as Flow_Node;
                        _fdc.Flow_Nodes.Remove(fn);
                        _fdc.SubmitChanges(DeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {                
                myDataForm.CancelEdit();
                myToolbar.CancelButton.IsEnabled = false;
                SetButtonStatus();
                SetDataForm();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                SetPageData();
                SetButtonStatus();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {
                if (this.NavigationService.CanGoBack)
                {
                    this.NavigationService.GoBack();
                }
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
                WorkFlowModel tempWFM = myTreeView.SelectedValue as WorkFlowModel;

                switch (tempWFM.Style)
                {
                    case 2:
                        _flowNodes.Clear();
                        ObservableCollection<WorkFlowModel> tempwfms = myTreeView.ItemsSource as ObservableCollection<WorkFlowModel>;
                        foreach (WorkFlowModel tempwf in tempwfms)
                        {
                            _flowNodes.Add(tempwf.Value as Flow_Node);
                        }
                        myDataForm.CurrentItem = tempWFM.Value as Flow_Node;
                        break;
                }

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
                        MessageBox.Show(PageStrings.WorkFlowNodePage_SaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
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
                        MessageBox.Show(PageStrings.WorkFlowNodePage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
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
        /// 保存用户信息
        /// </summary>
        /// <param name="currentFN"></param>
        private void SaveData(Flow_Node currentFN)
        {
            try
            {
                Flow_Node fn = new Flow_Node();
                this.myDataForm.CommitEdit();

                //若选中了生成编号则取消其他节点的生成编号
                if (currentFN.isCreateNumber == true)
                {
                    List<Flow_Node> tempfns = new List<Flow_Node>();
                    Flow_Node tempFN = myDataForm.CurrentItem as Flow_Node;

                    //获取当前流程其他所有节点
                    if (_flowNodes != null)
                    {
                        tempfns = _flowNodes.Where(c => c.NodeID != tempFN.NodeID).ToList();
                    }

                    if (tempfns != null)
                    {
                        if (tempfns.Count > 0)
                        {
                            foreach (Flow_Node tempfn in tempfns)
                            {
                                tempfn.isCreateNumber = false;
                            }
                        }
                    }
                }

                if (currentFN.isStartNode == true)
                {
                    List<Flow_Node> tempfns = new List<Flow_Node>();
                    Flow_Node tempFN = myDataForm.CurrentItem as Flow_Node;

                    //获取当前流程其他所有节点
                    if (_flowNodes != null)
                    {
                        tempfns = _flowNodes.Where(c => c.NodeID != tempFN.NodeID).ToList();
                    }

                    if (tempfns != null)
                    {
                        if (tempfns.Count > 0)
                        {
                            foreach (Flow_Node tempfn in tempfns)
                            {
                                tempfn.isStartNode = false;
                            }
                        }
                    }
                }

                //处理数据 
                if (currentFN.NodeID == -1)
                {
                    fn = currentFN;
                    this._fdc.Flow_Nodes.Add(fn);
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
                this.myDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }            
        }
        #endregion      

        //判断是否选择开始节点
        private void BeginNodeCheckBox_Click(object sender, RoutedEventArgs e)
        {
            CheckBox tempchk = (CheckBox)sender;
            List<Flow_Node> tempfns = new List<Flow_Node>();
            Flow_Node tempFN = myDataForm.CurrentItem as Flow_Node;

            //如果选择要开始节点则判断其他节点时候有选中开始节点的，如有则提示并处理
            if (tempchk.IsChecked == true)
            {
                //获取当前流程所有节点
                if (_flowNodes != null)
                {
                    if (_flowNodes.Count == 0)
                    {
                        ObservableCollection<WorkFlowModel> tempwfms = myTreeView.ItemsSource as ObservableCollection<WorkFlowModel>;
                        foreach (WorkFlowModel tempwf in tempwfms)
                        {
                            _flowNodes.Add(tempwf.Value as Flow_Node);
                        }
                    }
                    tempfns = _flowNodes.Where(c => c.NodeID != tempFN.NodeID).ToList();
                }

                if (tempfns != null)
                {
                    if (tempfns.Count > 0)
                    {
                        if (tempfns.Any(c => c.isStartNode.Equals(true)))
                        {
                            MessageBoxResult result = MessageBox.Show(PageStrings.WorkFlowNodePage_WithisStartNode, OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                            if (result == MessageBoxResult.Cancel)
                            {
                                tempchk.IsChecked = false;
                            }
                        }
                    }
                }
            }
        }


    }
}
