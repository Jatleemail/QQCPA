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
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Windows.Data;
using System.Collections.ObjectModel;
using SageLightApplication.Models;
using SageLightApplication.Controls;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Helpers;
using System.ServiceModel.DomainServices.Client;
using System.ComponentModel;
using SageLightApplication.Assets.Resources;


namespace SageLightApplication.Views.SystemManagement
{
    public partial class DictionaryPage : Page
    {

        #region å±æ€§å®šä¹‰
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        public string FinanceModulePath
        {
            get { return _modulePath; }
            set { _modulePath = value; }
        }
        public bool AllowOpen
        {
            get { return _allowOpen; }
            set { _allowOpen = value; }
        }
       
        SystemDomainContext _sysContext = new SystemDomainContext();
        public ObservableCollection<Sys_Dictionary> _dictionaryList =
              new ObservableCollection<Sys_Dictionary>();
        //è‡ªå®šä¹‰å­—å…¸é›†åˆ
        List<_sysDictionaryListInfo> dicList = new List<_sysDictionaryListInfo>();
        private PagedCollectionView _dictionaryView;
        /// <summary>
        /// å­—å…¸åˆ—è¡¨ä¿¡æ¯
        /// </summary>
        public PagedCollectionView DictionaryView
        {
            get
            {
                if (_dictionaryView == null)
                {
                    this._dictionaryView = new PagedCollectionView(this._dictionaryList);
                    this._dictionaryView.PageSize = 20;
                }
                return _dictionaryView;
            }
        }
        #endregion

        public DictionaryPage()
        {
            InitializeComponent();
            this.myToolbar.ToolbarAction += new Toolbar.ToolbarClick(myToolbar_ToolbarAction);
        }

        void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if(e.ToolbarAction==Constants.ToolbarAction.Save)
            {
                if (ParentDataform.ValidateItem())
                {
                    this.ParentDataform.CommitEdit();
                    _sysContext.SubmitChanges(c =>
                    {
                        if (c.IsComplete)
                        {
                            MessageBox.Show(PageStrings.FinancePage_SavePayableInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else if (c.HasError)
                        {
                            ErrorWindow.CreateNew(c.Error.InnerException);
                        }
                    }, null);
                }
            }
            else if(e.ToolbarAction==Constants.ToolbarAction.Cancel)
            {
                this.ParentDataform.CancelEdit();
            }
            else if(e.ToolbarAction==Constants.ToolbarAction.Create)
            {
                Sys_Dictionary sys_Dic = new Sys_Dictionary();
                sys_Dic.TableName = "123";
                _dictionaryList.Add(sys_Dic);
            }
        }

        // Executes when the user navigates to this page.
     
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
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToolbar();
            LoadOperation<Sys_Dictionary> lo = _sysContext.Load(_sysContext.GetSys_DictionaryQuery());
            lo.Completed += (s, ev) => 
            {
                IEnumerator<Sys_Dictionary> ie = lo.Entities.GetEnumerator();
                if (lo.Entities.Count() > 0)
                {
                   // ObservableCollection<Sys_Dictionary> DicList = new ObservableCollection<Sys_Dictionary>();
                    while (ie.MoveNext())
                    {
                        _dictionaryList.Add(ie.Current);
                        _sysDictionaryListInfo mydic = new _sysDictionaryListInfo();
                        mydic.DictionaryID = ie.Current.DictionaryID;
                        mydic.Name = ie.Current.Name;
                        mydic.Type = ie.Current.Type;
                        mydic.TableName = ie.Current.TableName;
                        dicList.Add(mydic);
                    }
                   // this.SysDataGrid.ItemsSource = _dictionaryView;
                    this.ParentDataform.CurrentItem = DictionaryView;
                    DictionaryDataPager.Source = DictionaryView;
                    ParentDataform.BeginEdit();
                }
               
                //this.ParentDataform.CurrentItem = _dictionaryList;
                //this.ParentDataform.BeginEdit();
                //this.SysDataGrid.ItemsSource = DictionaryView;
                //RealPayableDataForm.ItemsSource = DictionaryView;
                //DictionaryDataPager.Source = DictionaryView;
            };

        }

        private void SysDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            //if ((SysDataForm.CurrentItem as Sys_Dictionary).DictionaryID != 0) 
            //{

            //    TextBox txtName = (TextBox)this.SysDataForm.FindNameInContent("Name");
            //    txtName.Text = "123465789";
            //}
        }

        private void SysDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            
        }
        private void SetToolbar()
        {  
            //éšè—æ“ä½œæŒ‰é’®
            myToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions[1])
            {
                //æ— æ–°å¢æƒé™
                myToolbar.CreateButton.Visibility = Visibility.Visible;
            }
            if (_userPermissions[3])
            {
                //æ— åˆ é™¤æƒé™
                myToolbar.DeleteButton.Visibility = Visibility.Visible;
            }
            myToolbar.RefreshButton.Visibility = Visibility.Visible;
            myToolbar.SaveButton.Visibility = Visibility.Visible;
        }

    }
    #region è‡ªå®šä¹‰ç±»
    //è‡ªå®šä¹‰ç±»ï¼Œè´Ÿè´£æ”¶é›†Listboxæ˜¾ç¤ºæ•°æ®ï¼Œå’Œé¡µé¢è·³è½¬å‚æ•°
    public class _sysDictionaryListInfo : INotifyPropertyChanged
    {
        public int DictionaryID { get; set; }
        public string Type { get; set; }
        public string TableName { get; set; }
        public string Name { get; set; }
        //æ¥å£å®ç°
        public ev¸nD¼¬~éÖœÍ%µ ¼ ²ºİéMÆ†{P“)ùïÔ–ç1@‚4ÛOöõ%¬;Èk»B? ±ílƒBVYdAËIÌDHè²$ÆMÜIšøGëdéu¬³RÄä¤d¾à¹™Df›rJÉEmKÔÑas‘»*wñ†…ÁÕ^×p+¹˜0u$l(f]1Æö¨/ÇşU¥a-§JºkFa[Ëq9ÃyÕßÚ	1ª¾ñš\ÇîV{R¥úH„éfç‚³ĞÍ÷©_FuNkåAÊûho)mZĞá)¦ãÉä6+$$]©Â4kJ¤-©hVKà;<äµM=…k:Ê5Ò¢MÎ,Ç¢Ìÿ˜)ş5Æ½Æn÷ZLÔ0ÚwlLÍ×yå¦‹¡ğ•08Êy3˜ƒAnQj>¬g¢¾”µ