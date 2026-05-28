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

namespace SageLightApplication.Views.PersonnelManagement
{
    public partial class PersonnelPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;           
        private SystemDomainContext _sdc = new SystemDomainContext();
        private PersonnelDomainContext _pdc = new PersonnelDomainContext();
        private Sys_User _um;
        private int _userID;
        //临时头像显示框
        Image _tempHeadImage;
        //临时储存上传头像的路径
        private FileInfo _tempUploadFileFullName = null;
        //临时头像模块
        HeadImageModel _tempHeadImageModel = new HeadImageModel();
        //记录是否初始化完成
        private bool _initialized = false;
        //记录tab在哪个页面
        private string _NowTab = "BaseInfoTabItem";

        #region 初始化页面
        public PersonnelPage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            this._um = null;
            _initialized = true;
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

                if (this.NavigationContext.QueryString.ContainsKey("UserID"))
                {
                    int.TryParse(this.NavigationContext.QueryString["UserID"], out _userID);
                }
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
            SetFileBox();
            SetPageData();
        }

        private void UserDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetUserDataFieldData();
        }

        private void JobchangesDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetJobDataFieldData();
        }

        private void EmployInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetEmployDataFieldData();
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
                case "BaseInfoTabItem":
                    SetToobarInUserInf();
                    break;
                case "JobchangesTabItem":
                    SetToobarInJobchanges();
                    break;
                case "EmployInfoTabItem":
                    SetToobarInEmployInfo();
                    break;
            }
        }

        private void SetButtonStatus()
        {
            switch (_NowTab)
            {
                case "BaseInfoTabItem":
                    SetButtonStatusInUserInf();
                    break;
                case "JobchangesTabItem":
                    SetButtonStatusInJobchanges();
                    break;
                case "EmployInfoTabItem":
                    SetButtonStatusInEmployInfo();
                    break;
            }
        }

        #region 当TAB在用户信息时
        private void SetToobarInUserInf()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.BBSButton.Visibility = System.Windows.Visibility.Collapsed;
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
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInUserInf()
        {
            myToolbar.CreateButton.IsEnabled = false;
            myToolbar.ModifyButton.IsEnabled = false;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            if (this._sdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        #region 当TAB在职位变迁时
        private void SetToobarInJobchanges()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "002");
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
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInJobchanges()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            myToolbar.CancelButton.IsEnabled = false;
            if (this._sdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        #region 当TAB在雇佣关系时
        private void SetToobarInEmployInfo()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "003");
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
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInEmployInfo()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            myToolbar.CancelButton.IsEnabled = false;
            if (this._sdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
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
            List<int> userIDs = new List<int>();
            userIDs.Add(_userID);
            var query = this._sdc.Load(_sdc.GetUserByUserIDQuery(userIDs));
            query.Completed += new EventHandler(Query_Completed);

            var perQuery = this._pdc.Load(_pdc.GetPers_PositionChangeByUserIDQuery(_userID));
            perQuery.Completed += new EventHandler(PositionChangeQuery_Completed);

            var empQuery = this._pdc.Load(_pdc.GetPers_EmployInfoByUserIDQuery(_userID));
            empQuery.Completed += new EventHandler(EmployInfoQuery_Completed);
        }

        /// <summary>
        /// 设置数据
        /// </summary>
        private void SetUserDataFieldData()
        {
            //设置文件控件初始路径
            SetFileBoxPath();
            //Binding tempBinding;

            //ComboBox typeUserStatus = (ComboBox)UserDataForm.FindNameInContent("statusComboBox");
            //typeUserStatus.ItemsSource = DictionaryModel.Instance.UserStatus;

            RadioButton fRadioButton = (RadioButton)UserDataForm.FindNameInContent("ganderFRadioButton");
            RadioButton mRadioButton = (RadioButton)UserDataForm.FindNameInContent("ganderMRadioButton");
            fRadioButton.IsChecked = !(bool)mRadioButton.IsChecked;

            Accordion bAccordion = (Accordion)UserDataForm.FindNameInContent("baseinfoAccordion");
            ((AccordionItem)bAccordion.Items[0]).IsSelected = true;
            ((AccordionItem)bAccordion.Items[1]).IsSelected = true;

            //读取头像
            Image headImage = (Image)UserDataForm.FindNameInContent("HeadImage");
            if (_tempUploadFileFullName != null)
            {
                HeadImageModel temphim = new HeadImageModel();
                _tempHeadImage = headImage;
                temphim.ImageFileLoadComplete += new HeadImageModel.ImageFileLoaded(SetHeadImage);
                temphim.LoadImageFile(_tempUploadFileFullName);
            }
            else
            {
                _tempHeadImageModel.GetHeadImageByUserGUID(((Sys_User)UserDataForm.CurrentItem).UserGUID, headImage);
            }
      
        }

        private void SetHeadImage(object sender, ImageFileLoadEventArgs e)
        {
            HeadImageModel.Instance.ImageFileLoadComplete -= new HeadImageModel.ImageFileLoaded(SetHeadImage);
            if (_tempHeadImage != null)
            {
                _tempHeadImage.Source = e.Image;
            }
        }

        private void SetJobDataFieldData()
        {
            //设置文件控件初始路径
            Pers_PositionChange tempppc = (Pers_PositionChange)JobchangesDataForm.CurrentItem;
            SetFileBoxPath(tempppc.PositionChangeID);

            Binding tempBinding;
            //职位
            ComboBox positionComboBox = (ComboBox)JobchangesDataForm.FindNameInContent("PositionComboBox");
            positionComboBox.ItemsSource = DictionaryModel.Instance.Position;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("PositionID");
            tempBinding.Mode = BindingMode.TwoWay;
            positionComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //部门
            ComboBoxTree departmentComboBox = (ComboBoxTree)JobchangesDataForm.FindNameInContent("DepartmentComboBox");
            departmentComboBox.ItemsSource = CommonDataModel.Instance.Organization;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("DepartmentID");
            tempBinding.Mode = BindingMode.TwoWay;
            departmentComboBox.SetBinding(ComboBoxTree.SelectedValueProperty, tempBinding);
            //审批人绑定
            ComboBox reviewUserComboBox = (ComboBox)JobchangesDataForm.FindNameInContent("ReviewUserComboBox");
            reviewUserComboBox.ItemsSource = CommonDataModel.Instance.ActiveUser;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("ReviewUserID");
            tempBinding.Mode = BindingMode.TwoWay;
            reviewUserComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
        }

        private void SetEmployDataFieldData()
        {
            //设置文件控件初始路径
            Pers_EmployInfo temppei = (Pers_EmployInfo)EmployInfoDataForm.CurrentItem;
            SetFileBoxPath(temppei.EmployID);

            Binding tempBinding;
            //部门
            ComboBoxTree departmentComboBox = (ComboBoxTree)EmployInfoDataForm.FindNameInContent("DepartmentComboBox");
            departmentComboBox.ItemsSource = CommonDataModel.Instance.Organization;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("DepartmentID");
            tempBinding.Mode = BindingMode.TwoWay;
            departmentComboBox.SetBinding(ComboBoxTree.SelectedValueProperty, tempBinding);
           
        }
        #endregion

        #region 页面事件响应

        /// <summary>
        /// Tab选择改变
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void UserInfoTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            TabControl temptc = (TabControl)sender;
            if (temptc != null)
            {
                TabItem nowTabItem = (TabItem)temptc.SelectedItem;
                if (nowTabItem != null && _initialized && !_NowTab.Equals(nowTabItem.Name))
                {
                    MessageBoxResult result;
                    if (myToolbar.SaveButton.IsEnabled == true)
                    {
                        result = MessageBox.Show(OtherStrings.TabChanged_NeedSave, OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    }
                    else
                    {
                        result = MessageBoxResult.OK;
                    }

                    if (result == MessageBoxResult.OK)
                    {
                        _NowTab = nowTabItem.Name;
                        SetToobar();

                        //选项卡改变如正在修改数据放弃数据改动
                        JobchangesDataForm.CancelEdit();
                        EmployInfoDataForm.CancelEdit();
                        JobchangesGrid.SelectedIndex = -1;
                        EmployInfoGrid.SelectedIndex = -1;

                        if (_NowTab.Equals("BaseInfoTabItem"))
                        {
                            SetFileBoxPath();
                        }
                    }
                    else
                    {
                        foreach (TabItem temp in temptc.Items)
                        {
                            if (temp.Name.Equals(_NowTab))
                            {
                                temp.IsSelected = true;
                                break;
                            }
                        }
                    }

                }

            }
        }

        /// <summary>
        /// 选择了职位变动的一项
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void JobchangesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            DataGrid tempdg = (DataGrid)sender;
            JobchangesDataForm.CurrentItem = tempdg.SelectedItem;
        }

        /// <summary>
        /// 选择了雇佣关系的一项
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void EmployInfoGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            DataGrid tempdg = (DataGrid)sender;
            EmployInfoDataForm.CurrentItem = tempdg.SelectedItem;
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
                case "BaseInfoTabItem":
                    ToolBarInUserInf(sender, e);
                    break;
                case "JobchangesTabItem":
                    ToolBarInJobchanges(sender, e);
                    break;
                case "EmployInfoTabItem":
                    ToolBarInEmployInfo(sender, e);
                    break;
            }
        }

        #region 当TAB在用户信息时
        private void ToolBarInUserInf(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (UserDataForm.CurrentItem != null)
                {
                    UserDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (UserDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Sys_User um = UserDataForm.CurrentItem as Sys_User;
                    this._sdc.HasSameNameItem("user", um.Name, um.UserID.ToString(), c =>
                    {
                        if (c.Value)
                        {
                            myBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.UserEditPage_ReduplicateName, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else
                        {
                            UserSaveData(um);
                        }
                    }, null);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (UserDataForm.CurrentItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.UserEditPage_DeleteingItem, (UserDataForm.CurrentItem as Sys_User).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        Sys_User so = (UserDataForm.CurrentItem as Sys_User);
                        so.Status = 29;
                        this._sdc.SubmitChanges(UserDeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                UserDataForm.CancelEdit();
                SetButtonStatus();
                myToolbar.CancelButton.IsEnabled = false;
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

        #region 多选编辑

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

        private void ModifyMutiItem(string items ,List<Sys_Dictionary> allItems,RoutedEventHandler callBack)
        {
            MultiSelectWindow userMSW;
            if (!string.IsNullOrEmpty(items))
            {
                string[] ids = items.Split(',');
                object[] idsint = StringArrayToIntArray(ids);
                userMSW = new MultiSelectWindow(idsint, allItems, Constants.MultiSelectItemType.OtherDictionary);
            }
            else
            {
                userMSW = new MultiSelectWindow(allItems, Constants.MultiSelectItemType.OtherDictionary);
            }

            userMSW.Unloaded += callBack;
            
            userMSW.Show();
        }

        private void ModifyQualificationButton_Click(object sender, RoutedEventArgs e)
        {
            Sys_User tempSU = UserDataForm.CurrentItem as Sys_User;
            ModifyMutiItem(tempSU.Qualification, DictionaryModel.Instance.UserQualification,
                (s, te) =>
                {
                    MultiSelectWindow tempmsw = s as MultiSelectWindow;
                    if (tempmsw.DialogResult == true)
                    {
                        tempSU.Qualification = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                    }
                });
        }

        private void ModifyLevelButton_Click(object sender, RoutedEventArgs e)
        {
            Sys_User tempSU = UserDataForm.CurrentItem as Sys_User;
            ModifyMutiItem(tempSU.Level, DictionaryModel.Instance.UserLevel,
                (s, te) =>
                {
                    MultiSelectWindow tempmsw = s as MultiSelectWindow;
                    if (tempmsw.DialogResult == true)
                    {
                        tempSU.Level = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                    }
                });
        }

        private void ModifyProfessionButton_Click(object sender, RoutedEventArgs e)
        {
            Sys_User tempSU = UserDataForm.CurrentItem as Sys_User;
            ModifyMutiItem(tempSU.Profession, DictionaryModel.Instance.UserProfessional,
                (s, te) =>
                {
                    MultiSelectWindow tempmsw = s as MultiSelectWindow;
                    if (tempmsw.DialogResult == true)
                    {
                        tempSU.Profession = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                    }
                });
        }

        private void ModifyTopDegreeButton_Click(object sender, RoutedEventArgs e)
        {
            Sys_User tempSU = UserDataForm.CurrentItem as Sys_User;
            ModifyMutiItem(tempSU.TopDegree, DictionaryModel.Instance.UserTopDegree,
                (s, te) =>
                {
                    MultiSelectWindow tempmsw = s as MultiSelectWindow;
                    if (tempmsw.DialogResult == true)
                    {
                        tempSU.TopDegree = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                    }
                });
        }

        private void ModifyEducationButton_Click(object sender, RoutedEventArgs e)
        {
            Sys_User tempSU = UserDataForm.CurrentItem as Sys_User;
            ModifyMutiItem(tempSU.Education, DictionaryModel.Instance.UserEducation,
                (s, te) =>
                {
                    MultiSelectWindow tempmsw = s as MultiSelectWindow;
                    if (tempmsw.DialogResult == true)
                    {
                        tempSU.Education = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                    }
                });
        }


        private void ModifyPositionButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Sys_User tempSU = UserDataForm.CurrentItem as Sys_User;
            string items=tempSU.Position;
            if (!string.IsNullOrEmpty(items))
            {
                string[] ids = items.Split(',');
                object[] idsint = StringArrayToIntArray(ids);
                userMSW = new MultiSelectWindow(idsint, Constants.MultiSelectItemType.Position);
            }
            else
            {
                userMSW = new MultiSelectWindow(Constants.MultiSelectItemType.Position, false);
            }

            userMSW.Unloaded += (s, te) =>
                {
                    MultiSelectWindow tempmsw = s as MultiSelectWindow;
                    if (tempmsw.DialogResult == true)
                    {
                        tempSU.Position = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                    }
                };

            userMSW.Show();
        }

        private void ModifyOrganizationButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Sys_User tempSU = UserDataForm.CurrentItem as Sys_User;
            string items = tempSU.OrganizationID;
            if (!string.IsNullOrEmpty(items))
            {
                string[] ids = items.Split(',');
                object[] idsint = ids;
                userMSW = new MultiSelectWindow(idsint, Constants.MultiSelectItemType.Organization);
            }
            else
            {
                userMSW = new MultiSelectWindow(Constants.MultiSelectItemType.Organization, false);
            }

            userMSW.Unloaded += (s, te) =>
            {
                MultiSelectWindow tempmsw = s as MultiSelectWindow;
                if (tempmsw.DialogResult == true)
                {
                    tempSU.OrganizationID = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                }
            };

            userMSW.Show();
        }
        #endregion

        #endregion

        #region 当TAB在职位变迁时
        private void ToolBarInJobchanges(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                Pers_PositionChange tempppc = new Pers_PositionChange();
                tempppc.PositionChangeID = -1;
                tempppc.UserID = _userID;
                tempppc.CreateUserID = WebContext.Current.User.UserID;
                tempppc.CreateTime = DateTime.Now;
                JobchangesDataForm.CurrentItem = tempppc;
                JobchangesDataForm.BeginEdit();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.DeleteButton.IsEnabled = false;
                myToolbar.CreateButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (JobchangesDataForm.CurrentItem != null)
                {
                    JobchangesDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                    myToolbar.CreateButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (JobchangesDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Pers_PositionChange ppc = JobchangesDataForm.CurrentItem as Pers_PositionChange;
                    JobSaveData(ppc);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (JobchangesDataForm.CurrentItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(PageStrings.PersonnelPage_DeleteingJobchangesItem, OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        Pers_PositionChange so = (JobchangesDataForm.CurrentItem as Pers_PositionChange);
                        _pdc.Pers_PositionChanges.Remove(so);
                        this._pdc.SubmitChanges(JobDeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                JobchangesDataForm.CancelEdit();
                JobchangesDataForm.CurrentItem = null;
                JobchangesGrid.SelectedIndex = -1;
                SetButtonStatus();
                myToolbar.CancelButton.IsEnabled = false;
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

        #region 当TAB在雇佣关系时
        private void ToolBarInEmployInfo(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                Pers_EmployInfo temppei = new Pers_EmployInfo();
                temppei.EmployID = -1;
                temppei.UserID = _userID;
                temppei.CreateUserID = WebContext.Current.User.UserID;
                temppei.CreateTime = DateTime.Now;
                EmployInfoDataForm.CurrentItem = temppei;
                EmployInfoDataForm.BeginEdit();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.DeleteButton.IsEnabled = false;
                myToolbar.CreateButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (EmployInfoDataForm.CurrentItem != null)
                {
                    EmployInfoDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.CreateButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (EmployInfoDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Pers_EmployInfo pei = EmployInfoDataForm.CurrentItem as Pers_EmployInfo;
                    EmploySaveData(pei);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (EmployInfoDataForm.CurrentItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(PageStrings.PersonnelPage_DeleteingEmployInfoItem, OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        Pers_EmployInfo so = (EmployInfoDataForm.CurrentItem as Pers_EmployInfo);
                        _pdc.Pers_EmployInfos.Remove(so);
                        this._pdc.SubmitChanges(EmployDeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                EmployInfoDataForm.CancelEdit();
                EmployInfoDataForm.CurrentItem = null;
                EmployInfoGrid.SelectedIndex = -1;
                SetButtonStatus();
                myToolbar.CancelButton.IsEnabled = false;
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
                        List<Sys_User> tempsu;
                        tempsu = result.Entities.ToList<Sys_User>();
                        UserDataForm.CurrentItem = tempsu[0];
                       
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
        /// 对职位变更处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void PositionChangeQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Pers_PositionChange> result = (LoadOperation<Pers_PositionChange>)sender;
                if (result.IsComplete)
                {
                    ObservableCollection<Pers_PositionChange> tempppcs = new ObservableCollection<Pers_PositionChange>();
                    if (result.TotalEntityCount >= 1)
                    {
                        foreach (Pers_PositionChange tempppc in result.Entities.ToList())
                        {
                            tempppcs.Add(tempppc);
                        }
                    }
                    JobchangesGrid.ItemsSource = tempppcs;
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
        /// 对雇佣关系处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void EmployInfoQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Pers_EmployInfo> result = (LoadOperation<Pers_EmployInfo>)sender;
                if (result.IsComplete)
                {
                    ObservableCollection<Pers_EmployInfo> temppeis = new ObservableCollection<Pers_EmployInfo>();
                    if (result.TotalEntityCount >= 1)
                    {
                        foreach (Pers_EmployInfo temppei in result.Entities.ToList())
                        {
                            temppeis.Add(temppei);
                        }
                    }
                    EmployInfoGrid.ItemsSource = temppeis;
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
        /// 设置文件控件目录
        /// </summary>
        private void SetFileBoxPath(int pathID = 0)
        {
            switch (_NowTab)
            {
                case "BaseInfoTabItem":
                    SetFileBox(_moduleID + "001");
                    myFileBox.Directory = Path.Combine(this._modulePath, _userID.ToString() + "\\UserInfFile");
                    break;
                case "JobchangesTabItem":
                    SetFileBox(_moduleID + "002");
                    myFileBox.Directory = Path.Combine(this._modulePath, _userID.ToString() + "\\JobchangesFile\\" + pathID.ToString());
                    break;
                case "EmployInfoTabItem":
                    SetFileBox(_moduleID + "003");
                    myFileBox.Directory = Path.Combine(this._modulePath, _userID.ToString() + "\\EmployInfoFile\\" + pathID.ToString());
                    break;
            }

        }

        #region 操作雇佣关系变更方法
        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void EmploySubmitCallback(SubmitOperation submitOperation)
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
                        MessageBox.Show(PageStrings.PersonnelPage_SaveEmployInfoCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        SetPageData();
                        SetToobar();
                    }
                }
            }
        }

        /// <summary>
        /// 删除返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void EmployDeleteCallback(SubmitOperation submitOperation)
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
                        MessageBox.Show(PageStrings.PersonnelPage_DeleteEmployInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        SetPageData();
                        SetToobar();
                    }
                }
                else if (submitOperation.HasError)
                {
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }


        /// <summary>
        /// 保存雇佣关系信息
        /// </summary>
        /// <param name="currentPEI"></param>
        private void EmploySaveData(Pers_EmployInfo currentPEI)
        {
            try
            {
                Pers_EmployInfo pei = new Pers_EmployInfo();
                this.EmployInfoDataForm.CommitEdit();
                if (currentPEI.EmployID == -1)
                {
                    pei = currentPEI;

                    this._pdc.Pers_EmployInfos.Add(pei);
                    this._pdc.SubmitChanges(EmploySubmitCallback, null);
                }
                else
                {
                    this._pdc.SubmitChanges(EmploySubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.EmployInfoDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }
        }
        #endregion   

        #region 操作职位变更方法
        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void JobSubmitCallback(SubmitOperation submitOperation)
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
                        MessageBox.Show(PageStrings.PersonnelPage_SaveJobchangesCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        SetPageData();
                        SetToobar();
                    }
                }
            }
        }

        /// <summary>
        /// 删除返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void JobDeleteCallback(SubmitOperation submitOperation)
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
                        MessageBox.Show(PageStrings.PersonnelPage_DeleteJobchangesSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        SetPageData();
                        SetToobar();
                    }
                }
                else if (submitOperation.HasError)
                {
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }


        /// <summary>
        /// 保存职位变更信息
        /// </summary>
        /// <param name="currentPPC"></param>
        private void JobSaveData(Pers_PositionChange currentPPC)
        {
            try
            {
                Pers_PositionChange ppc = new Pers_PositionChange();
                this.JobchangesDataForm.CommitEdit();
                if (currentPPC.PositionChangeID == -1)
                {
                    ppc = currentPPC;

                    this._pdc.Pers_PositionChanges.Add(ppc);
                    this._pdc.SubmitChanges(JobSubmitCallback, null);
                }
                else
                {
                    //修改职位变更信息
                    this._pdc.SubmitChanges(JobSubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.JobchangesDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }
        }
        #endregion   

        #region 操作用户信息方法
        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void UserSubmitCallback(SubmitOperation submitOperation)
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
                        SetToobar();
                    }
                }
            }
        }

        /// <summary>
        /// 删除返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void UserDeleteCallback(SubmitOperation submitOperation)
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
                        SetToobar();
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
        private void UserSaveData(Sys_User currentUM)
        {
            try
            {
                Sys_User su = new Sys_User();
                this.UserDataForm.CommitEdit();
                if (currentUM.UserID == -1)
                {
                    //生成用户代码
                    su = currentUM;

                    this._sdc.Sys_Users.Add(su);
                    this._sdc.SubmitChanges(UserSubmitCallback, null);
                }
                else
                {
                    //修改用户信息
                    this._sdc.SubmitChanges(UserSubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.UserDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }            
        }
        #endregion      

        #endregion
    }
}
