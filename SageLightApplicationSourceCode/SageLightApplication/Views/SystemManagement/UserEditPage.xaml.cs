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

namespace SageLightApplication.Views.SystemManagement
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
        //è®°å½•æ˜¯å¦ä¿®æ”¹èº«ä»½é”
        private bool _setUSBToken = false;
        //è®°å½•æ˜¯å¦å–æ¶ˆç»‘å®šèº«ä»½é”
        private bool _killUSBToken = false;
        //è®°å½•è§£é™¤ç»‘å®šBOXé»˜è®¤çŠ¶æ€
        private bool _defaultUnbindCheckBoxStatus = true;

        private ButtonError _usbTokenError = new ButtonError();
        //è®°å½•æ˜¯å¦åˆå§‹åŒ–å®Œæˆ
        //private bool _initialized = false;
        //ä¸´æ—¶å‚¨å­˜ä¸Šä¼ å¤´åƒçš„è·¯å¾„
        private FileInfo _tempUploadFileFullName = null;
        //ä¸´æ—¶å¤´åƒæ¨¡å—
        HeadImageModel _tempHeadImageModel = new HeadImageModel();
        //ä¸´æ—¶å¤´åƒæ˜¾ç¤ºæ¡†
        Image _tempHeadImage;
        //ä¿å­˜å½“å‰å¯†ç å¥½éªŒè¯ç¡®è®¤å¯†ç 
        PasswordModel _currentPassword;

        #region åˆå§‹åŒ–é¡µé¢
        public UserEditPage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            this._um = null;
        }

        // å½“ç”¨æˆ·å¯¼èˆªåˆ°æ­¤é¡µé¢æ—¶æ‰§è¡Œã€‚
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            if (!WebContext.Current.User.IsAuthenticated)
            {
                //æœªç»éªŒè¯ç”¨æˆ·èº«ä»½
                this.NavigationService.Navigate(new Uri("/Views/DefaultPage.xaml", UriKind.Relative));
            }
            else
            {
                //å·²éªŒè¯ç”¨æˆ·èº«ä»½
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

        #region è®¾ç½®é¡µé¢å†…å®¹
        /// <summary>
        /// æ§åˆ¶èœå•æ§ä»¶
        /// </summary>
        /// 

        #region å½“TABåœ¨ç”¨æˆ·ä¿¡æ¯æ—¶
        private void SetToobar()
        {
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions.Length > 0)
            {
                if (!_userPermissions[1])
                {
                    //æ— æ–°å¢æƒé™
                    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[2])
                {
                    //æ— ä¿®æ”¹æƒé™
                    myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[3])
                {
                    //æ— åˆ é™¤æƒé™
                    myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
                }

                if (!_userPermissions[1] && !_userPermissions[2])
                {
                    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }

            //éšè—æ“ä½œæŒ‰é’®
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;

            //åˆå§‹åŒ–æ“ä½œæŒ‰é’®çŠ¶æ€
            SetButtonStatus();
        }

        /// <summary>
        /// åˆå§‹åŒ–æ“ä½œæŒ‰é’®çŠ¶æ€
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
        /// è®¾ç½®æ–‡ä»¶æ§ä»¶
        /// </summary>
        private void SetFileBox()
        {
            myFileBox.ModuleID = this._moduleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }

        /// <summary>
        /// è®¾ç½®é¡µé¢çº§æ•°æ®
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
        /// è®¾ç½®æ•°æ®
        /// </summary>
        private void SetUserDataFieldData()
        {
            //è®¾ç½®æ–‡ä»¶æ§ä»¶åˆå§‹è·¯å¾„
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

            //å¤„ç†èº«ä»½é”æŒ‰é’®,åŠŸèƒ½å°šæœªå®Œæˆï¼Œéœ€è¦å‰ç«¯vbscript
            //TextBlock uSBTokenTextBlock = (TextBlock)UserDataForm.FindNameInContent("USBTokenTextBlock");
            //CheckBox uSBTokenCheckBox = (CheckBox)UserDataForm.FindNameInContent("USBTokenCheckBox");
            //uSBTokenTextBlock.DataContext = _usbTokenError;
            //this._sdc.GetRandomByUserID(((Sys_User)UserDataForm.CurrentItem).UserID, c =>
            //{
            //    byte[] tempbytes = (byte[])c.Value;
            //    if (tempbytes.Length == 1)
            //    {
            //        //ç”¨æˆ·æ²¡æœ‰é”å®šèº«ä»½é”
            //        _defaultUnbindCheckBoxStatus = false;
            //        CheckBox unbindCheckBox = (CheckBox)UserDataForm.FindNameInContent("UnbindCheckBox");
            //        unbindCheckBox.IsEnabled = _defaultUnbindCheckBoxStatus;
            //    }
            //    else
            //    {
            //        _defaultUnbindCheckBoxStatus = true;
            //    }
               
            //}, null);

            //å¤„ç†å¯†ç 
            PasswordBox mPasswordBox = (PasswordBox)UserDataForm.FindNameInContent("MPasswordBox");
            PasswordBox rPasswordBox = (PasswordBox)UserDataForm.FindNameInContent("RPasswordBox");
            _currentPassword = new PasswordModel();
            _currentPassword.Password = mPasswordBox.Password;
            _currentPassword.RPassword = mPasswordBox.Password;
            rPasswordBox.DataContext=_currentPassword;

            //è¯»å–å¤´åƒ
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

        #region é¡µé¢äº‹ä»¶å“åº”

        //ä¸»å¯†ç æ”¹å˜
        private void MPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            _currentPassword.Password = ((PasswordBox)sender).Password;
            //((Sys_User)UserDataForm.CurrentItem).Password = _currentPassword.Password;
        }

        /// <summary>
        /// è§¦å‘Toolbaräº‹ä»¶
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            ToolBarInUserInf(sender, e);

        }

        #region å½“TABåœ¨ç”¨æˆ·ä¿¡æ¯æ—¶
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
                this._um.Sex = "ç”·";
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
                            //åˆ¤æ–­æ˜¯å¦éœ€è¦è®¾ç½®èº«ä»½é”
                            if (_setUSBToken)
                            {
                                PutToken(um);
                            }
                            else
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


        //ä¿®æ”¹å¤´åƒ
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
                        {//åˆ¤æ–­æ–‡ä»¶å¤§å°æ˜¯å¦åœ¨è§„å®šçš„èŒƒå›´å†…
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
                    //å¤„ç†èº«ä»½é”æŒ‰é’®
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

        #region å¤šé€‰ç¼–è¾‘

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
            Sys_User tempSU = UserDataForm.Curree”á'ß-Xû¿êóŞòI9
K÷‹èrâÜË‹`«w|Ò¯¸C©/c¸İ˜áÛ«±ıàÉ¿ªk+p¤ÿ ’ rÖBXĞ˜Hb7#ŠèÆÜ#§º®-TKÜ9¾£ºLãÖŠû ²€Y
‰Î7•şUFkqÄß8x¦vp]ei«RUãªr—‰2ãZ;ÈıãødÆèGs‡³ªãf¸íêçi•¥¾EÏ1¡%ŞaÃÜ›4»mÎKÈ ™Ìr¤“kÂ@$ä†huyƒFé%ĞPzV©[TÆ-ôçùæâ¦!A@ş¬¸®…€Ø€µ&k?+*w,W›?J£§Wˆø ³j›½ó5Èá„¼‘i<	MR“çš¼)€œ‘ªwßÚEuÇğŸ¨të•#ÌÀ“É·^un´ïç/˜)í¶Äçn¡0‘ %?7©£ëyËúÒ¡*vt
“»'qHúUKÁ¤àjèHè\Q—]À ¡åÈ³›ŒöÔ¶ì51ã€è8#2PVİ¯—ØO¸u1ë
VÛŸ½3£Ø½1šÕ¦¹s<¹«T0`÷v@1Ã 
¾î$£âøä[[l
R›p²¨;çèãkn®à¢Š¿Ã»RS9g\5¢AiŞım&
Ñïˆ[^œÒ×G¾Ö€³œdó¾ò½<†DÛ°n½pÈÍ¯­‰7ój·Ì_TÙE©I¤ş•(@;„Ö>²’oe'V
¾´OAõ,PÂ–ß÷»9–™€'`ZWÚ÷ÙÙÕ’Úœñ°Ng,“ıo”^Ÿò~t$Œ~L
Iµ¸lÃ?óƒ  q\¸
NxBxbå.k‹Şt¡/PçcI)®•q(ófäNjSÕz&¼öT¶1<Ö#ÿ™x³ƒ­›~‹1í‚­¹G116e«XCÈç`Z¤@ÈÄ\#•ö§ŸI<»]öŸ›Šw•^;>VFò Æµ‡xÀ™ñZãóë¡	ìuW¿ÄK@êÊ.€+VÔt®ª«Ø¿ nG…yágİüZîˆ¡­¡9Û[şnœ„¨=¿v˜NDv“—,SéœiÍsá1X¾ôv—£Œ+¨¦¦u{¯-ævS4h,J”I{ŸhHÃ7fn%YIt]V}å88ŞÖëx‰‚ÀCû¤*A­YÏ8.Edt<,ËIöÁÑÅÆßç«èÃ’ïf\ëĞ^Ã<©z?P¨¡ß ùöüğ‚SÃÿ~TœâN‘ËpGIJsÛ7@§+[Á¡;‹¿¥äøĞ%?Ka­fhhïëÿ †Ù©~€{Ö0œïyáIzJl£H#eMF;8ô­¦TÎÍdp)áO,kØL0	O¿|îÿVÉG[9k ±¥qß\\E²sãæ¶Ğ˜®JäuËER¤[Q?lÕh¹$—§rş†ŞèÈ\ŠÔ2úª-åuAåĞe1·¿ë1ÃB@*CP2¸&0à·¾vœª^Àv.È‚Ú}^¼³<t¦Â”Y‹‘³én3ŠğÊ¢gò#h áà)ÍdaêG/~¿VqS7ƒf¬[kè7.£#¢£`¥Êa&màø®2ìW]qE ”ÜCøŸ$ßÅÄkŸ@:ì¿Xó "£l’ı™ˆxVì™9í.-`í|Ù›D\Iß¹"*cŞNy˜2øÿˆÑù¤0Ál Ü«LÓª!;]M—4™¥×x"İ÷4ÒF*õ\´ŒĞñœ[;šXÎ•fñã,ö+Æc;”ƒóŠ&;™p·¥ÏñŞ¼cŸNµª»ì8ï“áõ¶ıÚËñ)ÊV²*Óô2oÉ-¦°“>Q’FGë‘è"–è™ÚfŞ|ØªÃÔÜúÖWòqöa#²Óu'kÖ¢Â3™•°Ê ğ6ÀÇİ1«LÃ s¤Á`Õòq‹L%:Â>oçäG1Ş‡·ú„×òĞ~ø†U©†sdDnöY~âZgÚ»Êš’É_!X0§¾¥$.KßÖ%%×^/LÑ|
›EÖ_­Ñ˜8;Ñu½ÍÁÔ;®ˆ²iìµ¿s‚|@:îo1«Ê‚:şÚYÉ,0Eæ>ŠzAÑøûd—_ª«Ë<¢4¿ü6ÔÁ•1ì“\Kè§¦¡¬EuÊãHÙ‘ë\Ï›ÃZıëZ,V#½ úÑ@µŸŞ§[J¡¸öTµLò“ˆú\&Fãaîc¾ÏXü³cC^PmïaŸOœyoAú.õ„øùx]LVıkø¤ÀüØTs;âË|ÍÁ¯Y¶Õyb‡€ˆpb_©^-}Ïò°dD‰A Æºàïìj£"HŒ@¶ åi¦8oÇğVUx#¶Œ–Ö Ö[şW€â¼ià˜›msÚ=£9Y*F©~:çÀ?ÍãgÛÆácòNdÃƒ+7ö
õ·¿¸FõœË?/["-Nf7©ƒ“Ğ³(>èâ·Òr¬ğm²¯x“†+Š¸ÚËB^÷áå8€'©JEY>5.üá®ê“°l+~bİ…=™VKQ¢!e|ˆğ)ƒ1c5†P÷´¹à§ˆõ2¢ñ€: Z€ˆ“¯â¢wSßĞ9Nƒ‘«NOâNúP«›°fxèéCeãËhn\ü6g‰ÅEÁƒ—ºfù"s¥ª°s:œé°ÚôŸkÒF÷”¨ã×¥£òŸ3Â••–0HÈ	ö¿MV‡ÁÉıo: ?bÚÑ"GÎÄ-3¼<ëŒTqy»QÀ "<²¥¾Ã°¶¥š\úQ= Ú	¤åû¶ïz¾Ö»Ô×ãxYÚåãD0±Py!`zËÄ²6< Ù‹ãKTÖ¨òrj|pòÎ°ª¿=G°1¸é¹\b<ë4	síÁ…¾ä6;xä×[×ìär¢M«›êKü‘ÈÆ­Ó>…K<9¤nh‚Y6Ô	ÜÔt¿ˆh­a^/Õsş’y¤×Z¡uoæÕˆbÅN/ècúëS–ûÈ:œ²…2fÍÈFĞ–.ÌÁÑWùËrÑïš Å„H;¸nD¼¬~éÖœÍ#µ– ²ºİéMÆÖZ/N“Š#äş†0X¹å,P"{†	Ü,³údÏuƒØvCú¸ë%9_7…¤hebšÀçpD‚(Š\ŒÕ\ï7¿ìÚx§¶á%ê¥İØK
¿’_`ÉEmKÔÑasÊäE
”ÔÚíˆ†
˜"/ãûSk;(b’¹ª ÂŠ½Hó`!´J¥aRgWÃv,„"¡\B‘F@Aë·™ş%¯>^ˆĞH„´KÍ¯™ĞÍ÷©_FuLâ]Ìê<Z)hR•Ñ<¹éãÓ+/{#ñûq%ÍyV¿E=àKnM®Ê>tÂ%HÛ-Ï¿D›Dº¢¢°Ì@³eŠø‹+¹f@Ã¾'Ë)jkÏw‹’Wã â€¼ğÛu2ç!Qç×*4<{â3š²œ°×İŠÄ‡WEâÉÓ‡Æ‚nÒ6VÎ-ñ413šè!Ç:cØ‘Ãˆ§Ì–5îı}ê¿—ã®./Hfëão“lí¯d%tèâv®~Íz!×ƒå[oß®ÿèú•İ€àUGÌ9_ÙÇ’ñ]º«qğEÇ³5fR	$2‰>€ê£aÛÚViûœ‡=”mqMØ%WÂ9ö:î2ü‚^ôÕrÌâ¾Ğ¿Ã‘qæØö¬ÆöÏ££)cå9)¨)éØ ‚—K®ıµrÚ£]aæpvu† MÀ3§í²ø=GïÃÃÊ‘Û°‚O¢1TV†qojK“ y³(İ%>`$­»2…Ja. ÄÄQ¾¡ûÚ·­|”ãİ„tìpcXpêÈÆs`â_PÖ¶‘ €‹2æ —¡$p¬ié‰ÿƒK‰½U'd÷à_ LKNàÛ¸wA/]"†E¡g€ÿ!œäSæbTªËdb†Oë”…[	–«>Ô`çYhà_Az¶Ÿ0\’ÔT<O[ÊSªÂğ °$@¾%°Ÿ·
Ï`DO0Wi*VÜCyBà>iV˜Ø\S‚¦mñæö@p?ç¿Pò26j3Za7³ï½¤W§Ë’Êi°ÒÒÂï¯óò¬w¢¼ÙÁ¸hU”ıeşºR,ØÈ½—¨™lú·6æVŒãî0ô™Õ6ÆÛ‹Fü…ª‚]í?¬ÄÛ]fƒñ@4W`&ãiîœ±Òïs@f®‚Ué÷P$ï‡Ö]H¡©×¨êï3¿}å‰öèVÆÑH†s¥bí<OÁL
ÇUo<l“%*˜,
Åú©¸]}6z[O¥uñn¢…ÿ~­5?–:Ş)EÃ{6°™İ\÷×^¦	K!¬ª¢ÙZâ©ûó;m
¿õTˆ£~R!(VÌ(¬œ¨îˆÒÛ›™vİì3
øagGÅ*Ï¤¡\õ—Ì›t£¨Ê<ê_rlÙÔ@?ÿ¼˜u[©ë jW/Nw¦²I#ìğé|Lté/%•‚èŠ‘Ñ™ÀŒCJl
åA»MeÃË@ªİ$Ui¥µYÉ|¿@‡®‹ñ}-æäÛªœ¡N…µŠµM	KêdªŸ>SíJĞ¿èˆï§i5€®ØÁğÈÈ/}U`iœš(Ï¤	‘Ô<…Ç"æãíÄ6ÆSfË u—ÚÙëòUÄ\´éy¥xA—ä]ŸT]Ê“(ı>¹áÉ|x@Ãhº¾mÎ*ZyÂºaİUë¿_‰óX|4¬­Ø×CR‹ïágtéÆêï		òvÊ®nŠ3»–¬#ö°J6Fq½ƒ[êA[—ûååKªGïĞ{´qÖ‚ä­âs9G6C=!O‡½	Ûš¸É‹ÕhÍú¦õ'ƒP™ñRõc·±8¿ÉÌšÃ–v]Ód´6-å:'"A#WwVFH†_=IGE³u±øâ>œ	KIdˆ21ä¯èE÷zC0‡­áó$tİd÷3fæ°EÎ=Ú÷4¯ŠdŸ&·‡eâõ_fÕ8³DŒ§0q–ÄËğ`¾t­ı[úvÕÙPÉb?öc–?U8ëâ›<=n³¾/pB 2 j¤µ!r"­ı…ÖÁŸáHÓÀI‚…£ü†ZËèÁïA2:hTÿ†[Rˆ Œ>)Â”X»ËñºéŠ9Q±*L(ËG®"‚‰„Ÿà¸€ÃG%Òv)Ú*7ĞJê:™[&fkç¢(„wš4€âB†¥¡—Kdª.¸|›•á Aa„#Î4îûÆ~<t[W	ˆ‰áĞ—Ğ†vR:±º3-¨X`Ä;·bÓ¸¬,ØY¾DÒ½ïÓ1Nöœsã½¸úVş`­(óò¹ÖÄØâr“)Ş¨ qoöi½Ú2‚x¼ùÖ“$­3«Õvh	/Ü.‰ÉÇ¢	œ'¶³‘îùp­ëÂ<]ÆÁÎ‡<- /]Ùƒ4u2B
‘Lø*7”àÍ¾}bnÔJµîKÑ‡JÂÉ–\&d¿‹ÂüÅ~ÏjÁî*I_éL­w³ÛA¾œ±pÔTwaú'ÊûiNÉg ŞO,7 ï“›ø.Ìº%GvŞ‚ç++&«ªàËK«í†0oEµh€´‰ÆPsÆà‰+åÛÑÚ„%Hl¨A'ŸÔú@ıôCûX¤‰âğÖçÀy+Òf	ß#GÓÉCzÈ
ì`²˜¢ìñ"F­¥éüÖ8x6öÃE¿JŞlUµ;kér)ƒVTXÓ”rñ>ñİ,"ze>òV9«P¤’’ãË[A:Ö'°Åú¶y5O¨‘Z([ÉYÒÇäõ*\è7\I°ÌÊçHÒ#”¿éã”ÂŠq:\7‹ÍÂ¡P´9½oêdø·õ xZR2¼
[FG9ó]…ô3ı†n¨bRBboÀìü¿•ë}	•Ô’ÀZˆÁÊ°Ôp?=˜!z6dJƒ4ÆûÑO}TuO½%™SS¹.=Ñ±rH bv÷Ù›)8ï¢`;[Ò7,=’EFjZ´ëç8/tXòDƒCñiƒûáä“
<—<à¸òd.6ƒ »záGæsù÷[jå˜¬álù™`RĞ5]„QB"I+Ú¨~È’Ú°FaÖOü$Ï*ÓnS‡K©ïŞ÷t•/!ğ¬ñ}×.`Á<pnÈİúUšË•Uwcê¨}Y«¯—0Ô ¿Ğ±=±œ2—NĞ?àóˆ¶ò©e »¨»©ĞÒµS­\²øQôcÖ íê§bÄûæL§3ô.Éé¡ß¤áÍ €8èàjq±[ª,:¤ª’§âTóÉ_"ëtûÛï^pÀšÖ,¶7ö)rF?íN,ê’jË	ª;»Nù»Zı¯D÷
Sø]l¿¶˜k­øÃã†’ìŞ„šß(A—Õİ#–¶}Z~‰iiÆÿJsÙ¢ò{l‘\M’ĞWÆ” «DK¯ñŒcùÂŸÔ@Œ`ºwR„ûq’d¯ïúï“Ñ¶L‰=@Î²”Á°İ˜5šÔaæCöRúû¡±U²fèãİò›l{adåµµ( Ø“=ª™òşŒëO{ÉD,zDPr­›m%·*b~g)'ãGrr\™Ùß‘éÂRœÏğã¸íø.—ÙeÇ£P.ÂGXŒ"€ÄzÃråSw€à™z~»ø©ì¼wÁüWëâª°ì_XD°o‘^p|è—’ä4²„Y¨s¨7Èö«‰°¿½Bv¾+c:gC§İc¼¾c¼Ì˜ ’¨›¥ ü0+À(1ûí·°é†âÓâ2¡2•QáÆ|)f}VxÆ?¯ÏZn?€å?´6Û}’;•= uòb«]û°ÜPl„ú•/em™ööGWcŒÁn§a1ÔA·I(@tq«ávW4äÆ‚î)CÖJx—¨íÓÜ=øq“V¨`ïsŞ˜Ÿ{¢IRjÜ°DÿK¢ÇsceèÃqÜed‹è¶kSîæ}¼½¾%î¶Eapò×­]\ËE^é7ëRØKµJö')êÊGdÃ0ï?ËòO¸æª/ÓZÓ>-™Ñ¦ŒÌŞ^'é´óŞ{ö?:¤I¢«ƒäïô:H;{ü"[ğD‰| ÏÙOGÓ Û×Ë¬tVî—j¢¤97B1cë¶`ßñùìr@.2#;†\Ú>¹Úø-üŠäE0Ñ{_ùúÇ†Ñİá‚)ÚFmË›Ñ±KË‹–!º$/¢XZ1¼Ù=j€—ÑUå^¢š½„â·1¿p'È;³TÕÌõ©Œ$l¾ÖíXB°XHWØ:7m(Åïr+ËM»oDôÇãµ„fòs‡fTšâÙFÛq±h=W`\Å±Z¯!.¹û(*{-µŠ{İÜEÉşšÿ¢é¦bŒ{Â¿;ä“ş±Ş†šNÄe&º™tÚ	ŠÃ2&ã@Ç`C:òÇMoïØ‘« ÇÓX-ãRV¬ŠDbŒ‘õÈ&*¥Œo±ºL–ıB¸¡îÊ\cÀ;RZ‰ÙŞ°Åğ€ˆ_äTåÀÿ	œ²_æ)>— XKÑÖZAwùaÚ
fÜë8ÿÛÎ˜~×RhsÚEË`¨VxÅß?÷ä;ø½Ùèm)şÌ÷³ÿ‘L+¤Ó¤#$šøº0
º§œ´}Àè'î”…‚''ìf–h´ÀGBş§¶†RË™FçV`'ÑI¶û	-W4[§<eßyÍ*ºµO8íoi©ÀVIWN/±w…¿½h’©Qz¤ıû:µ&)«¦cúŒÅÑêqœèÁ‡ ¼’ÁïmìÎİwûêÌijEä»æn•(Ÿ…ıº0Õ˜¼”D°”„­2ç~ŠÜÇzhJŞ
!°N20öts6Õ£*¸¡ãÖÙ‹èuDšü·W¤•ßÒkFIhÁ'éÅ­cY»vbYx×jx*¥C¦íÂL{T”§´‹GM/b/Ú‘3ïÂcÇhÂ»Ü¹ª¿ä]Á}ÌöÁ‹Şø¼½—œT/«%%àÌƒÀ5*cL¦ûGÃÖ³ò¥»¶EY·o-´9g†Í#.¯‘µ°¿"dÓÃ:Oœ6ÕÏ¹gÅú²Ó‹'ÈtN/ÁNpid‚iQÑÏÀsK¹¾ÈmñHØÜ,dmÑåøÚïÔP• :àb¯ğ°Î•&ª—|ğ«”Ä7WÉD> ŸzWßi½U3…™!PŸ ß|fŒ‚:³Ü+á\GÕÕÍØ²û¨šU8·<DÍfP.?n÷ş•„n;zQÙÖÙ2­©œâºP‹vd.öŞ£lEÊO:¢w !CÙMóµX¾B ¸8ÖB1à êŒÔV)³å³ñ€¯o5JA€GÑ¼gwâô5çáùÃô¯u}n½ÈîVé€rà"ÃŞåĞ ¹ËÈDN[,«9Ë ƒÛ¹ùÖš¼âÌ ‰Ô#TĞ|ßÑn3Í7Ã‡©ÆAi>YÈ­±Éû Ÿà,Hw}BÑ{’yO7€âIÚË:şWÿü,ù¬û&ä!´1Ä7¾ÂkÀßå˜6¼Ï4úïÄAzQ†\lİà…ù”,¨î½\¸i%Ït:§Ğb`øKéz*ğ$—-[7dV[DòS7‡«ô¦Áø/7 AN!ş	äKÑ=\ÄİoÀô¼’«¥/¬MäşèpûÃšg(APç8“¸€I}Ú¤ˆ`3Ë"‹µxŒÆ8dºP@fI¦µââs
'IÜ¤İ„qñUÂ¿y5®{.@lI|†[ m@÷Ã‰Ì·ó´¢çŞ6òúMP¼hbŞÙ;òÏŞuğ/™4N0pFE¹ ÛN¢W¥Y‡™ó•déÉŞdÚóóP©‚KøKÉzj^·»÷“~>”SÖP`´ãœğZh[Z—
Ç®*î3ÆšÒìw¾ï¨±„;=ä>ä¾4?œ¾é´T,L¦HÈÇ¦,O–6Ù-‡Û¡â”ˆ4§rÈÀV`p,DÀ¤—"É9e¢Î¦¹8ˆj¢óİÁ:ØÈ”İZFª99D˜HÅ´k=9&Ey…Õ4å­>³=x_¾eˆ›u‰|âóÑ¹âèØ¬-K:M½9zK³.ÇƒDà–>.v(Æ÷»ÀQŸ
üíUzä'ÖˆyØÓ9zàå<ƒòá0º‰(3DäG!SL&%v¨^eeà“ÓêK¼‰]
²h‡•÷ØÊ|øßØx™*C¸i>ï˜äæè£Îk,°ŸP.QÌht~-†ƒÒá‡…Jå¯|€h@–Ïƒ$k]lHQLà‚æ+©k%ƒ¤£A½®¨üòÒDQÖşìaF™Æk…{$i¢v„sò~[²¼ù¿îà ,*‰~sJ‰à-±àœ9Ï2ëÇ•Zm=;¸Ø.Û6ˆ¬@m`;I=¾ìªQSÿH‚©0º*óUO^Å`WBì‹e:éå…êÛj-0ù;ä}²b=c‚°%+Åv¤¨Í”AÅ3Ræ×LA©`©õ—OSºŞòèvç£öRİ“T–ÒèJİ„c¡PÆO- ˆ©DCÌàYR3iáÛÇ(2Z&^vÍï‘ö€¨>Úë«	Ÿ”êŞVgKECª¶[-%\Akw{Ÿ÷ÿàë@ñ9­{öõÆŒÓl ÈL±ûÑŞ‚uDëŠHC±œ=Üo-xnl<Ï íø+gLò/Y¯z¯z6‚®¡¨Ù`x'ãV“Úå<»ªíbcB¥Šµ)!ÉâjYŞñ…ƒğ¼”ë5bˆ@¾ Ÿ‚ç±$MCrÃììğå3j'ïiiâ˜èÿ–L‡!xxL£²/D(®€ü@İ•}?€Œÿ†rÃ“ëõJ!Wİ#
¨c´7¤wş·çbŠ´z°Ik)÷' ı[zN·©òó‚_…Ë¸º³j~øóÜK ´"!$	û7Ím€­(ÉZ¢‹Í¹Åp—‚YØ^ùÿïek1ÙëêÕ°‹íIG†ŸÈGrÉ£TÔ(Úcwf	Ğ"Üœ"9Pª<ˆ~JüĞ€›&†ãöÛò#±CŞš\
ó+ñ?M%A²ªã¸é[¼k*<<3CîII*FŞ/8
D©ÃSòò.ñÍÇ³+:yä:€Q}cI
PÊèjÕW_¯e<]çæ 9«MñÀ_Ó~úŸ¿òTİùAı¼(fÒŠ¼"RøşÍÖoQ=ò"ô­)¨AŸ
úxÙAÕ¶)õhïí2ú¿ZöÏ@W(ÇJ
Û›ÕÊv'O]Ãœ£šè{Â)K§’/XË¢ò%­S{€*²1pOÄ„óAJ'£eñ»\˜˜?ÓÎ9'ÎÂúT˜BÑ@ V«Ì¾ã¼I	“@h1Ö¸_š
…şkÈ´'”/íƒ
ñáÉ„uµÒ‰zğ°²“¸óT…
SVfÅszÃ½¯Ãdyä.Kà²ä\/A]†ÓNşò9àÑ_÷e,àuê¹KEl ÆÑ®>}Â	—ºS`¨Sˆè•kºÜbLØı¤;2±ØùTaß.gøj»’?Úß4=Œ=,¢8á«CÒ1K–]|]>“-÷fóL²5 o-Xe÷AèÓ	q ¡MöCjæAHÀÓ:¡‹,÷Nn`-â£sItÈÂÈı'r§'ÀPqX}_×ÈY’<‰a/4UÖqxĞ*¥:>y¡Q§Œ/Ô îÜŠtFïÏOã×çqå^ˆš"ÍïÃö]y®Ş!§„N(3@—pb
fİ`W¦tÍñe4ë~°¹1ÙW4f¤Ô^@.vÍÔŒ«K£µ	ÜšöC•Y˜Û	g#ÀchŞeõ6©jNzê¼ñ°YB_k<léŒ6c–,
²Ìâ’ö€ñÇŠ—Ï|‘r˜“bú{ÃõÄ^8«O_7½ì$2 hK½|ò8‹ª:v}~ÆNZGwÎ¸Ó¢ !îj&½Ú×—"sÆüT¥dËëP ÄMõ¯4:jÊbÑ^œIam¸Høá,xÕø–clà*ºÃÀÌQÊç¢¥¿¾Êól@;`e‰>@©Y×Öúå-^Äxjó¨éœX¸ìà8?¦©<Æ&­Ä4óEª&}ödégqÀâÎÌ'ˆ!ú‹]I…Áâ¬íàño¸êÖZÙŠÓì8&ÖRÊó°,LªÏÍœFdºxãªG¦o³ëàB|+îW*ÍGÒ˜J´&ÿåJl›-EfÇ/Æ¢„”u,-m7Ü8ª1/LŸï—¦Ñ9‚ğ7«¼¸°è<Ö}ÇÏê¬˜<KÁØ«ØÌ»SäÊ³~Ÿ9õt%w`êşBI#á­n`S}ÿk»µwŞµml7h³µæÀ]]5ÂÊï¡8Cºş"ER	ôêÉ/¸ÒPµã[t|Ä@¼…qZQÑ“N”¡Ø*¦^'`Ô[ûæ¦\†Ê9Ç¨öŸ „¤cï7zXÙ¡ÓT¤à_¼OCXğ¤Çqı£jœ Í•ˆ7¬Œ„y°İ;é“§’—¹;Ëˆºg0@®-t·™ÜaWiàaÓÃg9äßœİ+ïö3b\~:Mëñz	E¨M…Ó :§ŒÃ•ŒØÕMõ¬y°QÉ‘uM\íEo”ä´Ù,ô§èTÂ»»ûÌdÂèPR î}1 &Pâ{¡‰(á?WÒ€¸orêãßÑ¤M^üş³¸îŒ=ƒå…µÔÓG³›ƒ²¬ÒzŠâFÉ¬?Ï"õ|e0f_ßîKÂŞò´µƒ6´é&ª¿à®ı÷éÉy(-ş§Ñ]jR’ù·ÚT¾ ô{Ô‘,üù-àbQéà>+ÍP¶ø/=¿D³Ù€œ<%†=Q¿¢"àÙyå5Î›Ô>I¤Sw}iu.ìÿ|¬\…1Ì$g\bcäA÷§an¡¿Àˆ… qeSBuf‡bI®´÷+šyÑVºƒœTãnÊÄ¥‚×QÂÁ°NGÄ_nşl²¸{of˜ ³\óŞ¥Ò-£…èømÍxóêÆéEà†¸"ÿ›ƒrç1bvA;waœåóZ½¦L|‡}TF°&,1…$i^bšŸèºõb*ä§ÎW§˜»S’ Ìs¦ ò÷Rå}¥ˆìâ.I! 7DÈ‚…r+BÄv³Ì%ä§‚XÀÿÿÖç‚xmxy¶xSüS÷¨àÂ_åEîü¬L/Êàl+RnŸ„§¨5 sàèNbfëÀ[IãĞëÿ´ÆcŞ¡ù(äoÙn¦¾
Â"†œëp (=¹‹™—d^|‚rŠøô—Á$ü‡´wsê•bL¡5[Bo+ü<CÃ¯Äªj‘	^i'
ıÍ	å:&š
1¾¯Ítw”¸'ğ/Z6V´c8˜ª(pùĞô½N4$÷O`°
YxG2Œ¶sßš dúÉÌ\ãt^±š¯ï‹äôƒÊÀÁxY!µîÿİkğ•»š}µ¬sÀE`bG-ÎL˜.0&HP)›Ú½oò*àÃ4kÄöÏ°¯#øBôq=’$ü…Í¸Ñ”JĞ¢ÿRÿ0ŞX‚Ñ‹*P¸{U†–ğRDÇj„¬$é"Î÷v,òƒ·£SÖÇ¦÷
$Õœ‰ô–oºA}Ÿæ†ÀNì™Pî9IM‚%£Ÿ¥a¦ıvş¨9ƒeùtAó`]¨¢NBË²*Oú§Á¿¦Fµ¹ÖºÅe¤º¦/·ƒş£µï”¦qékÎOòçøQí„ÄâUŒqŒ‚«W-T\ı]ß&\Ì u©‹¹:d.Xà ~RœzÍaÚ½á‘Î¡409
ªän²p'¦X3‘"çB‚T+yOú3ôE^æ³ÈAÕõ¿˜Âîõ:ë‚×TÍ@ušóJ]¢EÎ0‰qå/ƒàŠ4xR—ö6vúqûwL€l§©yNhk²¦´íBPÄs¼M‰©Xˆf–£Éç}mÔ%3IŸØ4«cËƒ¨á©$€]¼lO§O@hxëæî¦Â+é™9CªWápò\ªÃ!;Dó	ğ;éT!Ïq¸ád<]ê.Sl[iN¥™¶×jI´ùŒQ!÷bâóûi)„˜GµJu|Ê¤Ùì<Ûr¡Ù…‘hÂŒÔR·[CP™½[‘^w‰;üñ[Ê·Ej…Ç_Œ£Ö¥‡ŸVı…ËªÑf½‚G‚÷ù¸2U`¯_ğ«?n˜:ş'­ÔÈ†áˆâ˜•Ç’”~³ÖhŸB3`…«4âc-=Ğ¨Òr1¿(¹¡>×¹xè9Ù¤W‡ ¹r‹KÍ6ójº(Ğ­œ£½Zú%‘ÏÊOU¸øİ“ÀO‡â5o!¼1@“—Ã>yë¶´ Z¡ SMgYmâH³µ"Œ{kbé ªû,H‚Lî{ÅP¬µTcÒ_(˜‹î¸‚./d²¢Q 1lõ;€ù²ÕÕí°§––Áè!´…„¸êèÇJ)ÙV Abİt‡gF/ºKš”Ä/Ñ0ÿŒ–ŞªuÓó¬.¢¼µ™{Ï·,ÇŒEïö‡f-T};SÈî'`Ìã’gâšV”"JÑÉ„7~(Œ©1%õİ¹ª²,®»õ•Ò7îş¶•£ÈŒÌwÂú;;	û·CâiÊ½¢ê÷…°Û
÷*‰n§Õq§£ÎÃ„å$÷W[ì=å  Á×`®4‹Î¾vÊËMƒNØú$yôôNÒ¤¶ï´{ÄŠÇä{
‹"`¥¸pÙ}ÏWˆİaÉØ’â‘Úo5Õ½Ô<í‘a˜	“qúmyÍÒäß¢D¥Kìğı}rS.×t`5nJ`Ù°™b$gİuÙ,\LMëˆ0Ô¿óT>Ü5ƒÿÈÎŠ¾\€>MˆÂ#íçñ8TÙæ‡«5‰H¼Èúéa)‘==°Å·ş1q)\%àxÃ*·êS0şõ÷ó_²'"@Í-åmı¤¤® EÏ[òd7Ñ9›^¥T®
:[ù˜Ÿ æ<\U6íC;¿=UÛXë,…š‘k{Ñ­PĞ½½¨w÷ò4ÉB£XZ<±4ı!×Ï—²dÅ&CÜí>X-¸£è!szÙ¯ÛècNwÃ‘@^[
¶ î[h%Şü7Ï8¸]o]Uúå;Máo°¦ıí¤i—sE6 [æÚeÒUÏ–êÉD>-^š»!Šp]eº“'¸q²äNynÅôûz
‡%½¶$ö`41X¨ËãÑ€„ÑG{ŒPJŒcë©öÚ¨ÊˆªåÉŠ?ô©€5ÁsÕàâBë3Ç`c,V«Í™Êßƒ‚«\$‹¦«¯¸¢ƒZûÁı*[4€BEa	<HOTÓi”ÅDb´±çÌ}%zIyáQ4Rbö=úâíÒ†şÊ|ß¼m$Ü*Á:‰£¿ÔLÚÔÂaaú aÏ¨n=äËlE@Ï2_‡/-²DhS1•’rGàÖ‘äëÁ02†Qó­EuÇ=­ËŠ|ÏË$.İ“àG,¥7ä6b×ûôõ%©x%äêªKWI¡\öÑ$1Ÿi ¬MD±…íy£İ)|ˆ•
ŠIÀ9h‹Œ2kä[ºùk	’ø
Ÿìa@<®vÓæ=7ú0·õÊ²ŞYéúsP“ZÛã˜Y´4”ŒD„âç5Œˆ÷+âÂTiõR-jùÏ¶G¼s]½4ÂÎXO™Ë´øç*Dvz°H£Š & ;‹uIÂåè|½x¾‘˜ã(û-#ù)¼ŠvôO¹fÁŠ®Iè\èw1f»ò»]‚è»BÀIé¸ÿM½Ê,«+ ™ßzù®šÙ â]©É5'J†àã™ë•c'ÚPÚZ=ÚO˜ Ïf2‡ÉáD‘(˜g0ÀqĞàsOÑ )¤52ïü`æ_’lnaAWÕ†ËÂ“<…W‰¶r”ÑŠcQ59cw%¨^veòøºä£ª­nTIX'_#šcœ-ät˜%¼İ_“á,WÀ¶üKÇÑsøÇ‡13Ó®bÉÒubã˜€bè{u+ã~¹1èí ÜÙ],ºuëqK}M¼¡Wz*3òhlŞœ8A|ôãAV¾hãJÚE ½ß‰e+.fdT› È\É>«±‘#œ'†ÚÊëàö<‘™ˆS¬;«Ø<°_†DV×ÅpÀ&*q~uBNíò+‹¸Qs–|©S`>â±wGœŞx/ôd˜è¤ :à,C·Ï~	J§&í#bsNºÛL%-`OÄS$0ôw]pé§½·Oµcôë(ïã"­Q»ÆØ)%A*N‘úÂ@§ô·©´Vµä]²zì§ÔÜÆÖH27AÇ)?oóA›¦µ†95Ekî¼:»„T4;µñ½'™·¼,5áŞ ’SîÁYŸéÎ$—fàL ^ 'î3®ÍğgLÈ˜È	uH©m€idïl¶Üæ²£:{TííiqJ6Ù O(Û€V‹`ì¸–à.6|şzc3Q?Şãu5Êÿ.÷ÙG')ÌóÚÁgáÿfœDI•?‚FéŒœ9*‘û§Ì Fèçç\«ÃíH·Dş¢Ş”ñ'#|ZÏ-}İj›îŞeç]Àd¦lPåµ²ZAÒ¦S¿j5¼GN„_¸À¢2J"U­·‚•ØĞnŒôÿÂ)
gü³×ä'²–2t¦¡H8ĞÁµAÆhRZîëje5çó’ªúG3çÍ^Èa³ ‡öûnÄŸbûÌv©^ºTøHñOĞËRÁ´*½ÓB¼ ÎöW—Ÿ›åRàr$ªÅ¨¼gÃ\Xƒêm´
x¡ß¶Š¤®h.R Ï½ËGdÎª¸Ë.É]á¢¨{˜Kiƒ½DÓ¤…I 7´¥)Í˜¡¤æ³Õ8§E§:ÿLÖ±I³yQ*{™õ0¥"!ª¬/,Ù?Ò)Ç!Ö¤ìä3|—×ğx2j ßşá9òº6ù:Z’ãú¡
´Íï%¶:ßá£Ã ıS;rà0¨·ë8K›tï¡®ƒÁL:ošìí¯åld†Á%—üÑök¸ş&Æ¯­ùÚ=<vË 6æÏÀ¨ÕÊPBà¿<w ÛSg×’Yfn³pB'@a`‘ÛN°<ÌWoIrmª#‘ïg:'ñqT?·Næ~Ğœ{¦¿Œï¾5-­’¡v¼$$:’Ãò
M¶F×hÜ¥UÅqj»C«i,„ñêş) -	³Ü0qa7¸¼ªÛ=ğm Ä%ÕpÌØûO‘uV€ì¯U+M,wmÃ¤}Yr ²şôœˆ:3?p±»iáœ,}=î,ì7 eb.€]›û{aåâ›=ïG—Rƒ87“$¾©Yãó"ÑµŒŞµ7)ë¤ôáë¨¡ÍKø¶mö†V1ü#9]ƒƒÀ'A
ôZAh´c½ëê¼ãÛg£”Ûmã#wÖ4:ŞŠØ¦åM¢ˆÖíì
/—.‹ÑüŒ8Œd)ø®Vª¦â¯^›ĞZï€h”	7Ä´C˜XßOñ\Ö|QCÖ
¾*oWôÕˆÜ
lpHÀÀ"~Œ9çLyˆü§£l9H&ù@"‡÷¡zÌ
¡h•¥³ü"jB8›’Öò®øøh¾„=™¨şëŞrÈtÚó=“O~™œŸI¿uwFâ g.éğ”Ğá4´!1öÄKlÔıîz®+É4L1ãaûËª)voxÈ¦LıÇû9íøÌÊğ$«®ÓÙæÛ©0N¸8²àİüÇ7JKø>ü˜ö­&?ÔõGˆyÊpº7’ö_ÛŠ±®WÁİ‡.FÉ!éKcd=6‘KÒt	˜ızºåÈÑÈïL©”ûÀ–Q>µ˜´Ò­ßD}öK‹TÌ-“‚fDùîpI«»v£fŞÈT»¯uº^?eÁéäZÑœê[c©%ëô8=tVüäşdJ²ƒ—&¤Å[ NC å×“22"³”ä‚l£yœ2¦ü†ßkÇ“ÿÖWpÍ³€*ƒ‰'§3Hô£gµ³1:·'Kí›†óK|&ÇÄÖbxÂAÌÒ(¬DW¼¾€ØtÛÂÚ–N|OjWx—%jØ	¸Ptó†dû¢·9bl@)‡ÖV¶Ö2Ñx”ĞDÆÿÉ¥ñp?DÒÏş,!/ßE.”“~¥ÎŸ°ÄÜ…ø°#Øïtñˆ/–Eğ´}”j}×œœô2Úôo³ÃÍåÂ6Hôş©Roæäá&°@Ä¾¤ìÚ·ˆrX¢,c£Âk†zÒ# ÿS”K»ÙšÓçb/ë&bã)VFx1İå.•ø}ş½œn`?‰Ê›_Î/Ë‹hªJ<|, D¤ —•|e ¢s—lÌÒÏpÓš½E¸ßàÈ¸e|ÊÁª<šsD][>gÂ7#ækuæû£ÜBíØ¸¨dÚd¹.ªò›ğ÷šò!l8#]œÁ:Õ#±BHn’İ~Uï;Ÿ»H'’;GïÂäº™À8ğé³s¶ª	Ûg1«
f—È²‚üuC%–—ª“ê ¬×uNËx‹A*¶(Uí¥ìÄ.rªU~†Şgm–ßÁ¶r´|ÿV•Im/PÑÖÆÍŒo¥‡m¡¯jø¤Í"=k_¬£×Îüú×åİt²oIİT;”7³0QÌBÊõÉw«W¨pe\ªt¸ˆÉ¯ğM=˜Ã…_jš…¥~äÿ1×\×*&WìÛÜóÙº~’fˆŠHp»\é“ŞÃØ@¸¶M[óRP	ka(úFXœ¨—FM9ÒC‹ÄYö¸‰¢ÔsqUTÌ+gf‚mÈù³¾®wl¨õg%eƒø®*¢O)°û3
x¾I%DÍŞfuó^Ù\GÁŸó#ºÎé_­eØ²Oä¨&Vy—¾]ëE(	ÚqT*4f{ağGá½êjÙbÃ5õ¡w×_A»ÀôpVéA„äOt~ïİ¦èHŞé’µ¸½Á ä¼èWœ`ò‘wè°Î;ŠòìtåF.sÁ.Æ5œ½2<Í<êÈj?[5k…iBÿıÆ…çòùÑŸÆ+µ<¥úüÄS8ûà;$Lüû¼¸õª=¸nğü	6¯Ï&‘†Ê©lëntä-U@6Iöu‘± U@*‚â\Â²P¦RÔP=¿7û[ÌÒ^Cmı
öAò&Í#V:-ñ&}XÛ×ìÎy‰—Ü|ƒñŠìÅõr€‹†Õë–U(ÄÂ¬y'Å ¨zóå.è›ïµ` fE’•È³é‡Â=