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
using SageLightApplication.Models;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Web.Models;
using SageLightApplication.Helpers;
using SageLightApplication.Assets.Resources;

namespace SageLightApplication.Views.KnowledgeManagement
{
    public partial class OverviewPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        /// <summary>
        /// 文件集合
        /// </summary>
        public FileCollection DisplayFileCollection;
        /// <summary>
        /// 双击操作处理模块
        /// </summary>
        private DoubleClickHelper fileBoxDoubleClickHelper = new DoubleClickHelper();

        //访问数据库的RIA服务
        private KnowledgeDomainContext _kdc = new KnowledgeDomainContext();
        public OverviewPage()
        {
            InitializeComponent();
            CommonDataModel.Instance.InitSupperUser();
            DisplayFileCollection = new FileCollection();
            DisplayFileCollection.UIDispatcher = this.Dispatcher;
            NewFileList.Style = (Style)Application.Current.Resources["WrapListBox"];
            NewFileList.SetValue(ItemsControl.ItemTemplateProperty, ListTemplate);
            SearchNewFiles();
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
        private void SearchNewFiles()
        {
            var query = _kdc.Load(_kdc.GetFileByKeywordQuery(string.Empty).Take(10).OrderByDescending(it=>it.CreateTime));
            query.Completed += new EventHandler(Query_Completed);
        }

        private void Query_Completed(object sender, EventArgs e)
        {
            LoadOperation<File_Management> result = (LoadOperation<File_Management>)sender;
            if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error);
            }
            else
            {
                if (result.Entities.Count() >= 1)
                {
                    if (result.IsComplete)
                    {
                        List<File_Management> tempFl = new List<File_Management>(result.Entities);
                        foreach (var q in tempFl)
                        {
                            AddFileToFileCollection(q);
                        }
                        NewFileList.ItemsSource = DisplayFileCollection;
                    }
                }
            }
        }
        /// <summary>
        /// 新增文件到文件集合中
        /// </summary>
        /// <param name="file"></param>
        private void AddFileToFileCollection(File_Management file, bool handle = false)
        {
            bool fileRe = false;
            //判断文件是否重复
            if (DisplayFileCollection.FileNames.Contains(file.Name))
            {
                var rFileName = DisplayFileCollection.FileList.Where(p => p.FileName == file.Name);
                foreach (var temprfn in rFileName)
                {
                    if (temprfn.Directory == file.Path)
                    {
                        fileRe = true;
                        break;
                    }
                }
            }
            if (!fileRe)
            {
                UserFile userFile = new UserFile();
                userFile.State = 0;
                userFile.FileName = file.Name;
                userFile.FileSize = (double)file.FileSize;
                userFile.CreateTime = file.CreateTime;
                userFile.FileExtension = file.Name.Substring(file.Name.LastIndexOf(".") + 1);
                DisplayFileCollection.Add(userFile);
                string[] temppath = file.Path.Split('/');
                if (temppath.Length > 0)
                {
                    string tempstr = temppath[temppath.Length - 1];
                    userFile.DisplayDirectory = FileDictionaryConverter.GetFolderByID(tempstr);
                }
                DisplayFileCollection[DisplayFileCollection.Count - 1].Directory = file.Path;
            }
            else
            {
                //重名
                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.FileSearchPage_DataBaseFileReError, file.Name), WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
            }
        }

        private void HyperlinkButton_Click(object sender, RoutedEventArgs e)
        {
            string strUri = "/Views/" + string.Format("KnowledgeManagement/FileSearchPage.xaml?ID={0}&Name={1}&Path={2}&Open={3}", _moduleID + "001", "文件管理", "/Knowledge/File", _allowOpen);
            this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
        }
    }
}
