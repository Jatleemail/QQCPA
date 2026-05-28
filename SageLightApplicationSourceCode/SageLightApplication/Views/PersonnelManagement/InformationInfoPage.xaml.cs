using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Navigation;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Client;
using System.Windows.Data;
using System.Collections.ObjectModel;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Models;
using SageLightApplication.Helpers;
using SageLightApplication.Windows;
namespace SageLightApplication.Views.PersonnelManagement
{
    public partial class InformationInfoPage : Page
    {
        #region 定义属性

        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private SystemDomainContext _sdc = new SystemDomainContext();
        private PersonnelDomainContext _pdc = new PersonnelDomainContext();
        private Sys_Information _um=new Sys_Information();
        private int _informationID;
        public ObservableCollection<Sys_Information> _InfomationList =
              new ObservableCollection<Sys_Information>();
        private PagedCollectionView _InformationView;
        /// <summary>
        /// 企业通告列表信息
        /// </summary>
        public PagedCollectionView InformationView
        {
            get
            {
                if (_InformationView == null)
                {
                    this._InformationView = new PagedCollectionView(this._InfomationList);
                    this._InformationView.PageSize = 20;
                }
                return _InformationView;
            }
        }
        //存储用户电话
        private string[] cellPhones;

        public string[] CellPhones
        {
            get { return cellPhones; }
            set { cellPhones = value; }
        }
        //存储用户邮箱地址
        private string[] userEmails;

        public string[] UserEmails
        {
            get { return userEmails; }
            set { userEmails = value; }
        }
        private bool _sendInfo=false;
        //默认发送Email为否
        private bool whetherSendEmail = false;
        //默认发送短信为否
        private bool whetherSendSMS = false;
        
        //所有模块信息集合
        List<Sys_Module> _allSystemModule;
        #endregion

        #region  初始化数据，构造函数
        public InformationInfoPage()
        {
            InitializeComponent();
            this.InformationToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(InformationToolbar_ToolbarAction);
            
            //初始化所有模块信息
            var querySysMenu = _sdc.Load(_sdc.GetSystemMenuQuery(WebContext.Current.User.UserRoles));
            querySysMenu.Completed += new EventHandler(QuerySysMenu_Completed);
        }
        private void InfomationDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetInitData();
            //设置可见人员Combox的显示
            DataField df = this.InfomationDataForm.FindNameInContent("PersonVisibal") as DataField;
            if ((InfomationDataForm.CurrentItem as Sys_Information).CreateUserID == WebContext.Current.User.UserID)
            {
                this.InformationToolbar.DeleteButton.Visibility = Visibility.Visible;
                this.InformationToolbar.ModifyButton.Visibility = Visibility.Visible;
                df.Visibility = Visibility.Visible;
            }
            else 
            {
                this.InformationToolbar.DeleteButton.Visibility = Visibility.Collapsed;
                this.InformationToolbar.ModifyButton.Visibility = Visibility.Collapsed;
                df.Visibility = Visibility.Collapsed;
            }
            if ((InfomationDataForm.CurrentItem as Sys_Information).InformationID != 0) 
            {
                CheckBox chkEmail = InfomationDataForm.FindNameInContent("CBSendEmail") as CheckBox;
                CheckBox chkSMS = InfomationDataForm.FindNameInContent("CBSendSMS") as CheckBox;
                if(chkEmail.IsChecked==false)
                {
                    whetherSendEmail = true;
                }
                if(chkSMS.IsChecked==false)
                {
                    whetherSendSMS = true;
                }
            }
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

                if (this.NavigationContext.QueryString.ContainsKey("InformationID"))
                {
                    int.TryParse(this.NavigationContext.QueryString["InformationID"], out _informationID);
                }
            }
        }
        #endregion
        
        #region 加载数据
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
            if (_informationID == 0)
            {
                CreateData();
            }
            else 
            {
                SetControlData();
            }
        }
        private void SetInitData()
        {
            //机构列表
            ComboBox institutionComBox = (ComboBox)InfomationDataForm.FindNameInContent("InstitutionComBox");
            institutionComBox.ItemsSource = CommonDataModel.Instance.Institution;
        }
        #endregion

        #region 事件处理

        private void Information_TextChanged(object sender, TextChangedEventArgs e)
        {
            if ((InfomationDataForm.CurrentItem as Sys_Information).InformationID != 0)
            {
                _sendInfo = true;
            }
        }

        private void txtUsers_TextChanged(object sender, TextChangedEventArgs e)
        {
            if ((InfomationDataForm.CurrentItem as Sys_Information).InformationID != 0)
            {
                _sendInfo = true;
            }
        }
       
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Sys_Information> result = (LoadOperation<Sys_Information>)sender;
                if (result.IsComplete)
                {
                    IEnumerator<Sys_Information> ie = result.Entities.GetEnumerator();
                    if (result.Entities.Count() > 0)
                    {
                        if (ie.MoveNext())
                        {
                            _InfomationList.Add(ie.Current);
                        }
                    }
                    this.InfomationDataForm.ItemsSource = InformationView;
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
       //Toolbar 点击事件
        void InformationToolbar_ToolbarAction(object sender, Lib.Helper.ToolbarEventArgs e)
        {   
            //如果当前是空数据则直接创建新数据项
            if(InfomationDataForm.CurrentItem!=null)
            {
                if (e.ToolbarAction ==Constants.ToolbarAction.Create)
               {
                   CreateData();
               }
               else if(e.ToolbarAction==Constants.ToolbarAction.Save)
               {
                   SaveData();
               }
               else if (e.ToolbarAction == Constants.ToolbarAction.Modify)
               {
                   ModifyData();
               }
               else if (e.ToolbarAction == Constants.ToolbarAction.Delete)
               {
                   DeleteData();
               }else if(e.ToolbarAction==Constants.ToolbarAction.Back)
               {
                   this.NavigationService.GoBack();
               }
               
            }
          
        }
        private void ModifyPersonButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Sys_Information tempSU = InfomationDataForm.CurrentItem as Sys_Information;
            if (!string.IsNullOrEmpty(tempSU.ToUser))
            {
                string[] ids = tempSU.ToUser.Split(',');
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
                    tempSU.ToUser = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                    //string[] ids = tempSU.ToUser.Split(',');
                    //object[] idsint = StringArrayToIntArray(ids);
                    //string[] idStr = new string[idsint.Count()];
                    //string[] emailAddress=new string[idsint.Count()];
                    //for (int i = 0; i < idStr.Count();i++ ) 
                    //{
                    //    idStr[i] = CommonDataModel.Instance.AllUser.Where(c=>c.UserID==(int)idsint[i]).SingleOrDefault().CellPhone;
                    //    emailAddress[i] = CommonDataModel.Instance.AllUser.Where(a => a.UserID == (int)idsint[i]).SingleOrDefault().Email;
                    //}
                    //cellPhones=new string[idStr.Count()];
                    //userEmails = new string[idStr.Count()];
                    //cellPhones = idStr;
                    //userEmails = emailAddress;
                }
            };
            userMSW.Show();
        }
        #endregion

        #region 功能方法
        public void CreateData()
        {
            //如果当前是空数据则直接创建新数据项
            InformationToolbar.SaveButton.IsEnabled = true;
            if (InfomationDataForm.CurrentItem != null)
            {
                    //如果还在创建中则不需要再新创建对象
                    if ((InfomationDataForm.CurrentItem as Sys_Information).InformationID != 0)
                    {
                        InfomationDataForm.CurrentItem = new Sys_Information();
                    }
             }
            else
             {
                InfomationDataForm.CurrentItem = new Sys_Information();
             }
            (InfomationDataForm.CurrentItem as Sys_Information).CreateTime = DateTime.Now;
            (InfomationDataForm.CurrentItem as Sys_Information).CreateUserID = WebContext.Current.User.UserID;
            InformationToolbar.DeleteButton.IsEnabled = false;
            InfomationDataForm.BeginEdit();
        }
        //电话
        private void InitAndSendUserPhone() 
        {
            string title = (InfomationDataForm.CurrentItem as Sys_Information).Title;
            string message = (InfomationDataForm.CurrentItem as Sys_Information).Information;
            CheckBox chkSendSMS = (CheckBox)InfomationDataForm.FindNameInContent("CBSendSMS");
            string toUser = (InfomationDataForm.CurrentItem as Sys_Information).ToUser;
            string[] ids = toUser.Split(',');
            object[] idsint = StringArrayToIntArray(ids);
            string[] idStr = new string[idsint.Count()];     
                for (int i = 0; i < idStr.Count(); i++)
                {
                    idStr[i] = CommonDataModel.Instance.AllUser.Where(c => c.UserID == (int)idsint[i]).SingleOrDefault().CellPhone;
                }
                cellPhones = new string[idStr.Count()];
                cellPhones = idStr;
            _sdc.Sys_SendSMS(message,WebContext.Current.User.UserName,title,cellPhones);
        }
        //邮箱
        private void InitAndSendUserEmail() 
        {
            string title = (InfomationDataForm.CurrentItem as Sys_Information).Title;
            string message = (InfomationDataForm.CurrentItem as Sys_Information).Information;
            CheckBox chkSendEmail = (CheckBox)InfomationDataForm.FindNameInContent("CBSendEmail");
            string toUser = (InfomationDataForm.CurrentItem as Sys_Information).ToUser;
            string[] ids = toUser.Split(',');
            object[] idsint = StringArrayToIntArray(ids);
            string[] emailAddress = new string[idsint.Count()];
                for (int i = 0; i < emailAddress.Count(); i++)
                {
                    emailAddress[i] = CommonDataModel.Instance.AllUser.Where(c => c.UserID == (int)idsint[i]).SingleOrDefault().Email;
                }
                userEmails = new string[emailAddress.Count()];
                userEmails = emailAddress;
                _sdc.Sys_SendInformationEmail(title, WebContext.Current.User.UserName, message, userEmails);
        }
        public void SaveData()
        {
            int id = (InfomationDataForm.CurrentItem as Sys_Information).InformationID;
            InformationBusyIndicator.IsBusy = true;
            if ((InfomationDataForm.CurrentItem as Sys_Information).InformationID == 0)
            {
                //新增基本信息
                (InfomationDataForm.CurrentItem as Sys_Information).CreateTime = DateTime.Now;
                (InfomationDataForm.CurrentItem as Sys_Information).CreateUserID = WebContext.Current.User.UserID;
                (InfomationDataForm.CurrentItem as Sys_Information).IsNotice = true;
                if (InfomationDataForm.ValidateItem())
                {
                    _sdc.Sys_Informations.Add(InfomationDataForm.CurrentItem as Sys_Information);
                }
                else
                {
                    InformationBusyIndicator.IsBusy = false;
                }
            }
            if (InfomationDataForm.ValidateItem())
            {
                CheckBox chkSendEmail = (CheckBox)InfomationDataForm.FindNameInContent("CBSendEmail");
                CheckBox chkSendSMS = (CheckBox)InfomationDataForm.FindNameInContent("CBSendSMS");
                if (chkSendEmail.IsChecked == true)
                {
                    (InfomationDataForm.CurrentItem as Sys_Information).SendEmail = true;
                }
                if (chkSendSMS.IsChecked == true)
                {
                    (InfomationDataForm.CurrentItem as Sys_Information).SendSMS = true;
                }
                #region 获取接收人的集合，创建子表信息
                if(!string.IsNullOrWhiteSpace((InfomationDataForm.CurrentItem as Sys_Information).ToUser))
                {
                    string[] userarray = (InfomationDataForm.CurrentItem as Sys_Information).ToUser.Split(',');
                    for (int i = 0; i < userarray.Length; i++)
                    {
                        if (!string.IsNullOrWhiteSpace(userarray[i]))
                        {
                            Sys_InformationDetail detail = new Sys_InformationDetail();
                            detail.ToUserID = Convert.ToInt32(userarray[i]);
                            detail.Status = 0;
                            detail.InformationID = (InfomationDataForm.CurrentItem as Sys_Information).InformationID;
                            (InfomationDataForm.CurrentItem as Sys_Information).Sys_InformationDetail.Add(detail);
                        }
                    }
                }
                #endregion
                //添加Url地址信息,参数中不包括携带的信息编号，接收时，通告InformationType判断区别进行拼接
                Sys_Information informaition = (this.InfomationDataForm.CurrentItem) as Sys_Information;
                if (informaition != null)
                {
                    Sys_Module menuData = menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["MessagePage"]);
                    informaition.Uri = string.Format("/Views/PersonalManagement/MessageInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, "true");
                }
                this.InfomationDataForm.CommitEdit();
                _sdc.SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        MessageBox.Show(PageStrings.SystemInformationPage, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                       InformationToolbar.DeleteButton.IsEnabled = true;
                       InformationToolbar.SaveButton.IsEnabled = false;
                       InformationBusyIndicator.IsBusy = false;
                       if ((InfomationDataForm.CurrentItem as Sys_Information).InformationID==0  || id==0) 
                       {
                           if (chkSendEmail.IsChecked == true)
                           {
                               InitAndSendUserEmail();
                           }
                           if (chkSendSMS.IsChecked == true)
                           {
                               InitAndSendUserPhone();
                           }
                       }
                       else if((InfomationDataForm.CurrentItem as Sys_Information).InformationID!=0)
                       {
                           if (_sendInfo == true)
                           {
                               if (chkSendEmail.IsChecked == true )
                               {
                                   InitAndSendUserEmail();
                               }
                               if (chkSendSMS.IsChecked == true )
                               {
                                   InitAndSendUserPhone();
                               }
                           }
                           else if(whetherSendEmail==true)
                           {
                               if (chkSendEmail.IsChecked == true)
                               { 
                                InitAndSendUserEmail();
                               }
                           }
                           else if (whetherSendSMS == true)
                           {
                               if (chkSendSMS.IsChecked == true)
                               {
                                   InitAndSendUserPhone();
                               }
                           }
                       }
                    }
                    else if (c.HasError)
                    {
                        InformationToolbar.SaveButton.IsEnabled = false;
                        ErrorWindow.CreateNew(c.Error.InnerException);
                    }
                }, null);
            }
        }
        public void ModifyData()
        {
            if (InfomationDataForm.CurrentItem != null)
            {
                InfomationDataForm.BeginEdit();
                this.InformationToolbar.SaveButton.IsEnabled = true;
            }
        }
        private void SetControlData()
        {
            LoadOperation<Sys_Information> lo = _sdc.Load(this._sdc.Get_SysInfomationByKeyQuery(_informationID));

            lo.Completed += (s, ev) =>
            {
                IEnumerator<Sys_Information> ie = lo.Entities.GetEnumerator();
                if (lo.Entities.Count() > 0)
                {
                    InfomationDataForm.CurrentItem = lo.Entities.FirstOrDefault();
                }
            };
        }
        public bool DeleteData()
        {
            bool isDeleted = false;
            if ((InfomationDataForm.CurrentItem as Sys_Information) != null)
            {
                   Sys_Information selectItem = InfomationDataForm.CurrentItem as Sys_Information;
                   MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.SystemInformation_DeleteingItem, selectItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                        _sdc.Sys_Informations.Remove(selectItem);
                        _sdc.SubmitChanges(c =>
                        {
                            if (c.IsComplete)
                            {
                                isDeleted = true;
                                string strUri = string.Format("/Views/PersonnelManagement/InformationListPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}", _moduleID, Title, _modulePath, _allowOpen);
                                this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                            }
                        }, null);
                    }
            }
            return isDeleted;
        }
        //获取combox多选列表中用户ID数组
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
        //获取combox多选列表中用户ID数组
        #endregion

        #region 设置控件状态
        private void SetToobar()
        {
            this.InformationToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions[1])
            {
                //有新增权限
                InformationToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                InformationToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            }
            if (_userPermissions[2])
            {
                //有修改权限
                InformationToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                InformationToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            }
            if (_userPermissions[3])
            {
                //有删除权限
                InformationToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            }
            //初始化操作按钮状态
            InformationToolbar.BackButton.Visibility = Visibility.Visible;
            SetButtonStatus();
        }
        private void SetButtonStatus()
        {
            InformationToolbar.CreateButton.IsEnabled = true;
            InformationToolbar.ModifyButton.IsEnabled = true;
            InformationToolbar.SaveButton.IsEnabled = false;
            InformationToolbar.DeleteButton.IsEnabled = true;
            InformationToolbar.CancelButton.IsEnabled = false;
            if (this._sdc.HasChanges) InformationToolbar.CancelButton.IsEnabled = true;
            InformationBusyIndicator.IsBusy = false;
        }
        #endregion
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
    }
}
