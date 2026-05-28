using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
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
using SageLightApplication.Windows;
using System.Windows.Media.Imaging;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Windows.Input;
using System.Security.Cryptography;

namespace SageLightApplication.Views.PersonalManagement
{
    public partial class UserEditPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;           
        private SystemDomainContext _sdc = new SystemDomainContext();
        private PersonnelDomainContext _pdc = new PersonnelDomainContext();
        private Sys_User _um;
        private int _userID;
        //记录是否修改身份锁
        private bool _setUSBToken = false;
        //记录是否取消绑定身份锁
        private bool _killUSBToken = false;
        //记录解除绑定BOX默认状态
        private bool _defaultUnbindCheckBoxStatus = true;

        private ButtonError _usbTokenError = new ButtonError();
        //记录是否初始化完成
        //private bool _initialized = false;
        //临时储存上传头像的路径
        private FileInfo _tempUploadFileFullName = null;
        //临时头像模块
        HeadImageModel _tempHeadImageModel = new HeadImageModel();
        //临时头像显示框
        Image _tempHeadImage;
        //保存当前密码好验证确认密码
        PasswordModel _currentPassword;

        #region 初始化页面
        public UserEditPage()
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
            if (_userID == -1)
            {
                myToolbar_ToolbarAction(myToolbar, new ToolbarEventArgs(Constants.ToolbarAction.Create, string.Empty));
            }
            else
            {
                SetPageData();
            }
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
        }

        private void UserDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetUserDataFieldData();
        }

        #endregion

        #region 设置页面内容
        /// <summary>
        /// 控制菜单控件
        /// </summary>
        /// 

        #region 当TAB在用户信息时
        private void SetToobar()
        {
            //bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            //if (!_userPermissions[1])
            //{
            //    //无新增权限
            //    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
            //    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
            //}
            //if (!_userPermissions[2])
            //{
            //    //无修改权限
            //    myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
            //    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
            //}
            //if (!_userPermissions[3])
            //{
            //    //无删除权限
            //    myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
            //}

            //if (!_userPermissions[1] && !_userPermissions[2])
            //{
            //    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
            //}

            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            //隐藏操作按钮
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.CreateButton.Visibility = Visibility.Collapsed;
            myToolbar.DeleteButton.Visibility = Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;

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
        #endregion

        /// <summary>
        /// 设置文件控件
        /// </summary>
        private void SetFileBox()
        {
            //myFileBox.ModuleID = this._moduleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }

        /// <summary>
        /// 设置页面级数据
        /// </summary>
        private void SetPageData()
        {
            _setUSBToken = false;
            _killUSBToken = false;

            List<int> userIDs = new List<int>();
            userIDs.Add(_userID);
            var query = this._sdc.Load(_sdc.GetUserByUserIDQuery(userIDs));
            query.Completed += new EventHandler(Query_Completed);

            CommonDataModel.Instance.InitUsers();
        }

        /// <summary>
        /// 设置数据
        /// </summary>
        private void SetUserDataFieldData()
        {
            //设置文件控件初始路径
            SetFileBoxPath();
            //Binding tempBinding;

            ComboBox typeUserStatus = (ComboBox)UserDataForm.FindNameInContent("statusComboBox");
            typeUserStatus.ItemsSource = DictionaryModel.Instance.UserStatus;

            RadioButton fRadioButton = (RadioButton)UserDataForm.FindNameInContent("ganderFRadioButton");
            RadioButton mRadioButton = (RadioButton)UserDataForm.FindNameInContent("ganderMRadioButton");
            fRadioButton.IsChecked = !(bool)mRadioButton.IsChecked;

            Accordion bAccordion = (Accordion)UserDataForm.FindNameInContent("baseinfoAccordion");
            ((AccordionItem)bAccordion.Items[0]).IsSelected = true;
            ((AccordionItem)bAccordion.Items[1]).IsSelected = true;

            //处理身份锁按钮
            //TextBlock uSBTokenTextBlock = (TextBlock)UserDataForm.FindNameInContent("USBTokenTextBlock");
            //CheckBox uSBTokenCheckBox = (CheckBox)UserDataForm.FindNameInContent("USBTokenCheckBox");
            //uSBTokenTextBlock.DataContext = _usbTokenError;
            //this._sdc.GetRandomByUserID(((Sys_User)UserDataForm.CurrentItem).UserID, c =>
            //{
            //    byte[] tempbytes = (byte[])c.Value;
            //    if (tempbytes.Length == 1)
            //    {
            //        //用户没有锁定身份锁
            //        _defaultUnbindCheckBoxStatus = false;
            //        CheckBox unbindCheckBox = (CheckBox)UserDataForm.FindNameInContent("UnbindCheckBox");
            //        unbindCheckBox.IsEnabled = _defaultUnbindCheckBoxStatus;
            //    }
            //    else
            //    {
            //        _defaultUnbindCheckBoxStatus = true;
            //    }
               
            //}, null);

            //处理密码
            PasswordBox mPasswordBox = (PasswordBox)UserDataForm.FindNameInContent("MPasswordBox");
            PasswordBox rPasswordBox = (PasswordBox)UserDataForm.FindNameInContent("RPasswordBox");
            _currentPassword = new PasswordModel();
            _currentPassword.Password = mPasswordBox.Password;
            _currentPassword.RPassword = mPasswordBox.Password;
            rPasswordBox.DataContext=_currentPassword;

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

        #endregion

        #region 页面事件响应

        //主密码改变
        private void MPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            _currentPassword.Password = ((PasswordBox)sender).Password;
            //((Sys_User)UserDataForm.CurrentItem).Password = _currentPassword.Password;
        }

        /// <summary>
        /// 触发Toolbar事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            ToolBarInUserInf(sender, e);

        }

        #region 当TAB在用户信息时
        private void ToolBarInUserInf(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                _setUSBToken = false;
                _killUSBToken = false;
                this._um = new Sys_User();
                this._um.UserID = -1;
                this._um.UserGUID = Guid.NewGuid().ToString();
                this._um.CreateUserID = WebContext.Current.User.UserID;
                //this._um.Password = "123456";
                //this._um.EncryptPassword = "123456";
                this._um.Sex = "男";
                this.UserDataForm.CurrentItem = this._um;
                UserDataForm.BeginEdit();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.ModifyButton.IsEnabled = false;
                myToolbar.DeleteButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (UserDataForm.CurrentItem != null)
                {
                    UserDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (UserDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Sys_User um = UserDataForm.CurrentItem as Sys_User;
                    string[] tempstrs = new string[2];
                    tempstrs[1] = um.Name;
                    tempstrs[0] = um.LoginName;
                    this._sdc.HasSameNamesItem("LoginnameAndUser", tempstrs, um.UserID.ToString(), c =>
                    {
                        if (c.Value == 2)
                        {
                            myBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.UserEditPage_ReduplicateName, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else if (c.Value == 1)
                        {
                            myBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.UserEditPage_ReduplicateLoginName, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else
                        {
                            //判断是否需要设置身份锁
                            //if (_setUSBToken)
                            //{
                            //    PutToken(um);
                            //}
                            //else
                            {
                                UserSaveData(um);
                            }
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
                        so.Status = DataConfigModel.Instance.UserStatus["Abort"];
                        this._sdc.SubmitChanges(UserDeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                _setUSBToken = false;
                _killUSBToken = false;
                TextBlock uSBTokenTextBlock = (TextBlock)UserDataForm.FindNameInContent("USBTokenTextBlock");
                uSBTokenTextBlock.Text = null;
                UserDataForm.CancelEdit();
                myToolbar.CancelButton.IsEnabled = false;
                _tempUploadFileFullName = null;
                SetButtonStatus();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender,new ToolbarEventArgs(Constants.ToolbarAction.Cancel,string.Empty));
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


        //修改头像
        private void HeadImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            HeadImageButton_Click(null,new RoutedEventArgs());
        }

        private void HeadImageButton_Click(object sender, RoutedEventArgs e)
        {
            Button headImageButton = (Button)UserDataForm.FindNameInContent("HeadImageButton");
            if (headImageButton != null)
            {
                if (headImageButton.IsEnabled == true)
                {
                    HeadImageModel temphim = new HeadImageModel();
                    Image headImage = (Image)UserDataForm.FindNameInContent("HeadImage");
                    Sys_User tempsu = (Sys_User)UserDataForm.CurrentItem;

                    OpenFileDialog ofd = new OpenFileDialog();
                    ofd.Multiselect = false;

                    try
                    {
                        //Check the file filter (filter is used to filter file extensions to select, for example only .jpg files)
                        if (!string.IsNullOrEmpty(AppConfigModel.Instance.FileFilter))
                            ofd.Filter = AppConfigModel.Instance.FileFilter;
                    }
                    catch (ArgumentException ex)
                    {
                        //User supplied a wrong configuration file
                        ErrorWindow.CreateNew(ex.Message);
                    }

                    ofd.FilterIndex = 4;
                    if (ofd.ShowDialog() == true)
                    {
                        FileInfo file = (ofd.Files as FileInfo[])[0];
                        if (file.OpenRead().Length <= AppConfigModel.Instance.FileMaxSize)
                        {//判断文件大小是否在规定的范围内
                            _tempHeadImage = headImage;
                            _tempUploadFileFullName = file;
                            temphim.ImageFileLoadComplete += new HeadImageModel.ImageFileLoaded(SetHeadImage);
                            temphim.LoadImageFile(file);
                        }
                    }

                    //temphim.SelectHeadImageFiles(tempsu.UserGUID, headImage);
                }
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



        private void USBTokenButton_Click(object sender, RoutedEventArgs e)
        {
            CheckBox unbindCheckBox = (CheckBox)UserDataForm.FindNameInContent("UnbindCheckBox");
            TextBlock uSBTokenTextBlock = (TextBlock)UserDataForm.FindNameInContent("USBTokenTextBlock");
            CheckBox tempcb = (CheckBox)sender;
            if (tempcb.IsChecked.Equals(true))
            {
                USBToken_Result temputr = USBTokenModule.Instance.GetUSBTokenHardID();
                if (temputr.ErrorID != null)
                {
                    uSBTokenTextBlock.Text = USBTokenModule.Instance.GetErrorName((uint)temputr.ErrorID);
                    //tempcb.IsChecked = false;
                }
                else
                {
                    uSBTokenTextBlock.Text = null;
                    _setUSBToken = true;
                    _killUSBToken = false;
                    //处理身份锁按钮
                    unbindCheckBox.IsEnabled = true;
                    unbindCheckBox.IsChecked = false;
                }
            }
            else
            {
                uSBTokenTextBlock.Text = null;
                _setUSBToken = false;
                unbindCheckBox.IsEnabled = _defaultUnbindCheckBoxStatus;
            }
            

        }
        
        private void UnbindButton_Click(object sender, RoutedEventArgs e)
        {
            CheckBox uSBTokenCheckBox = (CheckBox)UserDataForm.FindNameInContent("USBTokenCheckBox");
            TextBlock uSBTokenTextBlock = (TextBlock)UserDataForm.FindNameInContent("USBTokenTextBlock");
            CheckBox tempbutton = (CheckBox)sender;
            if (tempbutton.IsChecked.Equals(true))
            {
                uSBTokenTextBlock.Text = null;

                _killUSBToken = true;
                _setUSBToken = true;
                uSBTokenCheckBox.IsChecked = false;
            }
            else
            {
                uSBTokenTextBlock.Text = null;
                _killUSBToken = false;
                _setUSBToken = false;
                tempbutton.IsEnabled = _defaultUnbindCheckBoxStatus;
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
        /// 设置文件控件目录
        /// </summary>
        private void SetFileBoxPath(int pathID = 0)
        {
            myFileBox.Directory = Path.Combine(this._modulePath, _userID.ToString() + "\\UserInfFile");

        }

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
                        Sys_User tempsu = (Sys_User)UserDataForm.CurrentItem;
                        if (_tempUploadFileFullName!=null)
                        {
                            Image headImage = (Image)UserDataForm.FindNameInContent("HeadImage");
                            _tempHeadImageModel.UpLoadHeadImageFiles(tempsu.UserGUID, _tempUploadFileFullName, headImage);
                        }

                        //如果是新建用户则在保存完基本信息后再设置身份锁
                        if (_setUSBToken)
                        {
                            PutTokenAtSavedBaseInfo(tempsu);
                        }
                        else
                        {
                            MessageBox.Show(PageStrings.UserEditPage_SaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            SetPageData();
                            SetButtonStatus();
                        }   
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
                    }
                }
                else if (submitOperation.HasError)
                {
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        //设置身份锁
        private void PutToken(Sys_User currentUM)
        {
            TextBlock uSBTokenTextBlock = (TextBlock)UserDataForm.FindNameInContent("USBTokenTextBlock");
            USBToken_Result temputr;
            if (currentUM.UserID == -1)
            {
                if (_killUSBToken)
                {
                    //新建用户无需取消绑定身份锁
                    _killUSBToken = false;
                    _setUSBToken = false;
                }
                UserSaveData(currentUM);
            }
            else
            {
                _setUSBToken = false;
                if (_killUSBToken)
                {
                    //取消绑定
                    this._sdc.KillUSBTokenByUserID(currentUM.UserID, c =>
                    {
                        if (!c.Value)
                        {
                            myBusyIndicator.IsBusy = false;
                            uSBTokenTextBlock.Text = PageStrings.UserEditPage_USBTokenUnknown;
                        }
                        else
                        {
                            uSBTokenTextBlock.Text = null;
                            UserSaveData(currentUM);
                        }
                    }, null);
                }
                else
                {
                    //绑定身份锁
                    this._sdc.SetNewUSBTokenByUserID(currentUM.UserID, c =>
                    {
                        if (c.Value == null)
                        {
                            myBusyIndicator.IsBusy = false;
                            uSBTokenTextBlock.Text = PageStrings.UserEditPage_USBTokenUnknown;
                        }
                        else
                        {
                            temputr = USBTokenModule.Instance.PutMD5HMACToUSBToken(c.Value);
                            if (temputr.ErrorID != null)
                            {
                                myBusyIndicator.IsBusy = false;
                                uSBTokenTextBlock.Text = USBTokenModule.Instance.GetErrorName((uint)temputr.ErrorID);
                            }
                            else
                            {
                                uSBTokenTextBlock.Text = null;
                                UserSaveData(currentUM);
                            }
                        }
                    }, null);
                }

            }

        }

        //如果是新建用户则在保存完基本信息后设置身份锁
        private void PutTokenAtSavedBaseInfo(Sys_User currentUM)
        {
            USBToken_Result temputr;

            this._sdc.SetNewUSBTokenByUserID(currentUM.UserID, c =>
            {
                if (c.Value == null)
                {
                    MessageBox.Show(PageStrings.UserEditPage_USBTokenUnknown, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
                else
                {
                    temputr = USBTokenModule.Instance.PutMD5HMACToUSBToken(c.Value);
                    if (temputr.ErrorID != null)
                    {
                        MessageBox.Show(USBTokenModule.Instance.GetErrorName((uint)temputr.ErrorID), OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.UserEditPage_SaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        SetPageData();
                        SetButtonStatus();
                    }
                }
            }, null);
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
                    su.CreateTime = DateTime.Now;
                    this._sdc.Sys_Users.Add(su);
                    this._sdc.SubmitChanges(UserSubmitCallback, null);
                    //创建BBS用户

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

        private void MPasswordBox_GotFocus(object sender, RoutedEventArgs e)
        {
            (sender as PasswordBox).Password = "";
        }
        #endregion

        private void RPasswordBox_GotFocus(object sender, RoutedEventArgs e)
        {
            (sender as PasswordBox).Password = "";
        }
        #endregion      
    }

    #region 实现button出现异常将错误提交到Validates的类
    class ButtonError
    {
        private string _error;
        [Display(Name = "错误")]
        public string Error
        {
            get
            {
                return _error;
            }
            set
            {
                _error = value;
                if (!string.IsNullOrEmpty(value))
                {
                    throw new Exception(_error);
                }
            }
        }
    }
    #endregion

    public class PasswordModel
    {
            private string _password;
            public string Password
            {
                get { return _password; }
                set { _password = value; }
            }

            private string _rPassword;
            [Display(Name = "确认密码")]
            public string RPassword
            {
                get
                {
                    return _rPassword;
                }
                set
                {
                    if (!value.Equals(_password))
                    {
                        throw new Exception("两次输入的密码不一致");
                    }

                    _rPassword = value;
                }
            }
        }
    
}
