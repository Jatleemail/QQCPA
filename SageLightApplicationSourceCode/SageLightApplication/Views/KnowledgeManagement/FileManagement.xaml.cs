using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Windows;
using SageLightApplication.Models;
using SageLightApplication.Helpers;


namespace SageLightApplication.Views.KnowledgeManagement
{
    public partial class FileManagement : UserControl
    {
        #region event

        public delegate void SearchListFileDeleteCompleted(object sender, SearchListFileDeleteCompletedEventArgs e);
        /// <summary>
        /// 文件删除完成
        /// </summary>    
        public event SearchListFileDeleteCompleted FileDeleteComplete;

        public delegate void SearchListFileDirectoryChanged(object sender, EventArgs e);
        /// <summary>
        /// 文件删除完成
        /// </summary>    
        public event SearchListFileDirectoryChanged FileDirectoryChanged;

        #endregion

        #region Fields
        /// <summary>
        /// 双击操作处理模块
        /// </summary>
        private DoubleClickHelper fileBoxDoubleClickHelper = new DoubleClickHelper();

        /// <summary>
        /// 文件集合
        /// </summary>
        public FileCollection DisplayFileCollection;
        /// <summary>
        /// 当前文件路径
        /// </summary>
        private string _currentDirectory = string.Empty;

        public string CurrentDirectory
        {
            get { return _currentDirectory; }
            set 
            {
                _currentDirectory = value;
                DisplayFileCollection.GetDirectoryContents(_currentDirectory);

                //如果不是刚转到此页面
                if (!_currentDirectory.Equals(this.Directory))
                {
                    if (_initialized == 0)
                    {
                        GetAllFileinfDB();
                    }
                }
            }
        }

        //储存控件在哪个父窗体上
        public FileSearchPage ParentFileSearchPage;
            
        private static string moduleID;
        private bool _allowDownload = true;
        private bool _allowUpload = true;
        private bool _allowDelete = true;
        private bool _allowModify = true;

        //记录实体文件是否已被删除
        private bool _fileDeleted = false;
        //用户录入文件信息子窗体
        private FileInformationWindow _tempFIW = new FileInformationWindow();
        //记录尝试操作数据库失败的次数
        private int _DBFailNo = 0;
        //要删除的文件在列表中的位置
        private UserFile _rDelFileCollectionItem = null;
        //要删除的文件在数据库中的元素
        private List<File_Management> _rDelFileDB;
        //要删除的目录信息
        private UserFile _rDelUserFile;
        //访问数据库的RIA服务
        private KnowledgeDomainContext _kdc = new KnowledgeDomainContext();
        //建立timer 用于延时操作数据库
        private static DispatcherTimer _anDTimer = new DispatcherTimer();
        //记录是否已经初始化文件信息
        int _initialized = 0;
        // 含有搜索信息的文件集合
        private List<File_Management> _fileCollectionDB;

        private ObservableCollection<Sys_FileDictionary> _allFileDictionary;
        public ObservableCollection<Sys_FileDictionary> AllFileDictionary
        {
            get { return _allFileDictionary; }
            set { _allFileDictionary = value; }
        }

        #endregion

        public FileManagement()
        {
            InitializeComponent();
            fileBoxDoubleClickHelper.OnDoubleClick += new EventHandler<DoubleClickEventArgs>(fileBoxDoubleClickHelper_OnDoubleClick);

            _anDTimer.Interval = new TimeSpan(0, 0, 0, 2 ,0);
            _anDTimer.Stop();

            if (DisplayFileCollection == null)
            {
                DisplayFileCollection = new FileCollection();
                DisplayFileCollection.UIDispatcher = this.Dispatcher;
                FileList.ItemsSource = DisplayFileCollection;
            }

            DisplayFileCollection.FolderLoadComplete += new EventHandler<EventArgs>(UpdateFolderName);

            //初始化列表样式
            //FileList.Style = (Style)Application.Current.Resources["WrapListBox"];
            FileList.Style = null;
            FileList.SetValue(ItemsControl.ItemTemplateProperty, ListTemplate);
        }
        
        #region Properties

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            ListStyleCombo.SelectedIndex = 1;
            if(FileList.SelectedItem==null)
            {
                this.DownloadFileButton.IsEnabled = false;
                this.DeleteFileButton.IsEnabled = false;
                this.ModifyFileButton.IsEnabled = false;
            }
        }
        

        #region 注册Directory依赖属性，FileBox的默认路径
        public string Directory
        {
            get { return (string)this.GetValue(DirectoryProperty); }
            set { this.SetValue(DirectoryProperty, value); }
        }

        public static readonly DependencyProperty DirectoryProperty = DependencyProperty.Register(
          "Directory", typeof(string), typeof(FileManagement), new PropertyMetadata(null, new PropertyChangedCallback(OnDirectoryChanged)));

        private static void OnDirectoryChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            FileManagement fb = (sender as FileManagement);
            if(fb != null)
            {
                fb.CurrentDirectory = (string)e.NewValue;
            }
        }
        #endregion
        #region 注册AllowFileOpen依赖属性，设置是否可以直接打开文件
        public bool AllowFileOpen
        {
            get { return (bool)GetValue(AllowFileOpenProperty); }
            set { SetValue(AllowFileOpenProperty, value); }
        }
        
        public static readonly DependencyProperty AllowFileOpenProperty = DependencyProperty.Register(
            "AllowFileOpen", typeof(bool), typeof(FileManagement), new PropertyMetadata(true, new PropertyChangedCallback(OnAllowFileOpenChanged)));

        private static void OnAllowFileOpenChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            FileManagement fb = (sender as FileManagement);
            if (fb != null)
            {
                fb.DisplayFileCollection.AllowFileOpen = (bool)e.NewValue;
            }
        }
        #endregion
        #region 注册Directory依赖属性，模块ID
        public string ModuleID
        {
            get { return (string)this.GetValue(ModuleIDProperty); }
            set { this.SetValue(ModuleIDProperty, value); }
        }

        public static readonly DependencyProperty ModuleIDProperty = DependencyProperty.Register(
          "ModuleID", typeof(string), typeof(FileManagement), new PropertyMetadata(null, new PropertyChangedCallback(OnModuleIDChanged)));

        private static void OnModuleIDChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            FileManagement fb = (sender as FileManagement);
            if (fb != null)
            {
                moduleID = (string)e.NewValue;
                fb.SetFilePermission();
            }
        }
        #endregion
        #endregion

        private void SetFilePermission()
        {
            bool[] _userPermissions = GetUserPermission.GetModulePermission(moduleID);
            if (_userPermissions.Length > 0)
            {
                if (!_userPermissions[0])
                {
                    _allowDownload = false;
                    DownloadFileButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[1])
                {
                    _allowUpload = false;
                    NewFolderButton.Visibility = System.Windows.Visibility.Collapsed;
                    UploadFileButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[2])
                {
                    _allowModify = false;
                    ModifyFileButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[3])
                {
                    _allowDelete = false;
                    DeleteFileButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }
        }

        #region Event Methods

        /// <summary>
        /// 样式改变
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ListStyleCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox tempcombo = (ComboBox)sender;
            if (tempcombo != null)
            {
                switch (tempcombo.SelectedIndex)
                {
                    case 0:
                        FileList.Style = null;
                        FileList.SetValue(ItemsControl.ItemTemplateProperty, ListTemplate);
                        break;
                    case 1:
                        FileList.Style = (Style)Application.Current.Resources["WrapListBox"];
                        FileList.SetValue(ItemsControl.ItemTemplateProperty, WrapTemplate);
                        break;
                }
            }
        }

        /// <summary>
        /// 新建文件夹
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void NewFolderButton_Click(object sender, RoutedEventArgs e)
        {
            string ParentFolderID = string.Empty;
      
            if (!isSystemFolder(_currentDirectory))
            {

                if (!string.IsNullOrEmpty(_currentDirectory.Trim()))
                {
                    ParentFolderID = GetFolderIDByPath(_currentDirectory, Directory);
                    ParentFolderID = _currentDirectory.Split('\\').Reverse().ToList()[0];
                    if (FileDictionaryConverter.GetFolderByID(ParentFolderID) != ParentFolderID)
                    {
                        PopupWindow pw = new PopupWindow();
                        pw.Title = WindowStrings.PopupWindow_Title;
                        pw.Image = "folder";
                        pw.Lable = ControlStrings.FileBox_NewFolder;
                        pw.Closed += new EventHandler(pw_Closed);
                        if (DisplayFileCollection != null)
                        {
                            pw.Names = DisplayFileCollection.FileNames;
                        }
                        pw.Show();
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.FileSearchPage_DataBaseLoadError + "," + PageStrings.FileSearchPage_CannotAddFolder, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                    }
                }
                else
                {
                    MessageBox.Show(ControlStrings.FileBox_InvalidDirectory, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                }
 
            }
            else 
            {
                MessageBox.Show(PageStrings.FileSearchPage_CannotAddFolder, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
            }
        }

        //根据路径获取目录ID
        private string GetFolderIDByPath(string path,string rootPath)
        {
            string folderType = string.Empty;
            path = path.Replace("/", "\\");

            if (rootPath.Length + 1 < path.Length)
            {
                folderType = path.Substring(rootPath.Length + 1);
                
                if (folderType.IndexOf("\\") != -1)
                {
                    folderType = folderType.Substring(0, folderType.IndexOf("\\"));
                }
            }
            else
            {
                folderType = "";
            }
            return folderType;
        }

        //打开了新的文件夹，将文件夹内的路径ID转换成路径名
        private void UpdateFolderName(object sender, EventArgs e)
        {
            //string folderType = string.Empty;
            //if (DisplayFileCollection.Count >= 1)
            //{
            //    folderType = GetFolderIDByPath(DisplayFileCollection[0].Directory, Directory);
            //}
            File_Management tempfm;
            List<UserFile> tempufs = new List<UserFile>();
            //获取当前目录下的文件夹
            int parentFolderID;
            List<string> paths = _currentDirectory.Split('\\').Reverse().ToList();
            ObservableCollection<Sys_FileDictionary> tempDictionary = null;
            string tempCurrentDirectory;
            if (_currentDirectory.Substring(_currentDirectory.Length - 1).Equals("\\"))
            {
                tempCurrentDirectory = _currentDirectory.Substring(0, _currentDirectory.Length - 1);
            }
            else
            {
                tempCurrentDirectory = _currentDirectory;
            }

            if (!tempCurrentDirectory.Equals(this.Directory))
            {
                if (int.TryParse(paths[0], out parentFolderID))
                {
                    tempDictionary = new ObservableCollection<Sys_FileDictionary>(_allFileDictionary.Where(c => c.ParentID.Equals(parentFolderID)));
                }
                else
                {
                    tempDictionary = new ObservableCollection<Sys_FileDictionary>(_allFileDictionary.Where(c => c.ParentID.Equals(null)));
                }
            }

            foreach (UserFile parent in DisplayFileCollection)
            {
                if (parent.FileExtension.ToLower().Equals("folder"))
                {
                    parent.DisplayName = FileDictionaryConverter.GetFolderByID(parent.FileName);
                    tempufs.Add(parent);
                }
                else
                {
                    //从数据库信息更新文件信息
                    string cpath = _currentDirectory.Replace("\\", "/");
                    cpath = cpath.ToLower();
                    if (!cpath.Substring(cpath.Length - 1).Equals("/"))
                    {
                        cpath += "/";
                    }

                    if (_initialized == 1)
                    {
                        if (_fileCollectionDB.Count > 0)
                        {
                            //查找数据库中文件信息
                            tempfm = _fileCollectionDB.FirstOrDefault(delegate(File_Management c)
                                {
                                    bool result = false;
                                    if (!string.IsNullOrEmpty(c.Path))
                                    {
                                        string tempstr = c.Path.ToLower();
                                        if (!tempstr.Substring(tempstr.Length - 1).Equals("/"))
                                        {
                                            tempstr += "/";
                                        }
                                        if ((tempstr + c.Name.ToLower()).Equals(cpath + parent.FileName.ToLower()))
                                        {
                                            result = true;
                                        }
                                    }
                                    return result;
                                });

                            if (tempfm != null)
                            {
                                if (!string.IsNullOrEmpty(tempfm.Name))
                                {
                                    parent.CreateTime = tempfm.CreateTime;
                                    parent.Keyword = tempfm.Keyword;
                                }
                            }
                        }
                    }
                }
            }

            //检查是否有没显示出来的文件夹
            if (tempDictionary != null)
            {
                bool tempbool = false;
                foreach (Sys_FileDictionary tempsd in tempDictionary)
                {
                    tempbool = false;
                    if (tempufs.Count > 0)
                    {
                        if (tempufs.Any(c => c.FileName.Equals(tempsd.FileDictionaryID.ToString())))
                        {
                            tempbool = true;
                        }
                    }

                    //文件夹不存在则加入
                    if (!tempbool)
                    {
                        UserFile userFile = new UserFile();
                        userFile.State = Constants.FileStates.Display;
                        userFile.FileName = tempsd.FileDictionaryID.ToString();
                        userFile.DisplayName = tempsd.Name;
                        if (tempsd.CreateTime != null)
                        {
                            userFile.CreateTime = (DateTime)tempsd.CreateTime;
                        }
                        else
                        {
                            userFile.CreateTime = DateTime.Now;
                        }
                        userFile.FileExtension = "folder";

                        DisplayFileCollection.Add(userFile);
                    }
                }
            }
        }

        //检查目录是否小于3层
        private bool isSystemFolder(string path)
        {
            bool tempbool = true;
            int tempint = 0 ;
            int pathno = -1;

            path = path.Replace("\\", "/");

            do
            {
                pathno++;
                if (tempint <= path.Length - 2)
                {
                    tempint = path.IndexOf("/", tempint+1);
                }
                else
                {
                    tempint = -1;
                }


            } while (tempint != -1);

            if (pathno > 2)
            {
                tempbool = false; 
            }
            else
            {
                tempbool = true;
            }
            return tempbool;
        }

        private void ModifyFileButton_Click(object sender, RoutedEventArgs e)
        {
            if (_allowModify)
            {
                if (FileList.SelectedItem != null)
                {
                    UserFile uf = (UserFile)FileList.SelectedItem;

                    if (!_kdc.IsSubmitting )
                    {
                        if (uf.FileExtension.ToLower().Equals("folder"))
                        {
                            //判断是否为允许修改的文件夹
                            if (!isSystemFolder(_currentDirectory))
                            {
                                string FolderID = string.Empty;
                                int tempint = -1;
                                FolderID = uf.FileName;
                                

                                int.TryParse(FolderID, out tempint);
                                if (FileDictionaryConverter.GetFolderByID(FolderID) != FolderID)
                                {
                                    PopupWindow pw = new PopupWindow();
                                    List<string> tempListstr=new List<string>();
                                    pw.Title = WindowStrings.PopupWindow_Title;
                                    pw.Image = "folder";
                                    pw.Lable = ControlStrings.FileBox_NewFolder;
                                    pw.tbName.Text = FileDictionaryConverter.GetFolderByID(FolderID);
                                    pw.Closed += new EventHandler(pwModify_Closed);
                                    if (DisplayFileCollection != null)
                                    {
                                        tempListstr.AddRange(DisplayFileCollection.FileNames);
                                        if (tempListstr.Contains(pw.tbName.Text))
                                        {
                                            tempListstr.Remove(pw.tbName.Text);
                                        }
                                        pw.Names = DisplayFileCollection.FileNames;
                                    }
                                    pw.Show();
                                }
                                else
                                {
                                    MessageBox.Show(PageStrings.FileSearchPage_DataBaseLoadError + "," + PageStrings.FileSearchPage_CannotModifyFolder, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                                }
                            }
                            else
                            {
                                MessageBox.Show(PageStrings.FileSearchPage_CannotModifyFolder, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                            }

                        }
                        else
                        {
                            //如果是修改文件则调用修改文件的相应方法
                            UpdateFileinfDB(uf);
                        }
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.FileSearchPage_ISSubmitting, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                    }

                }
            }
        }

        //更新文件在数据库中的信息
        private void UpdateFileinfDB(UserFile uf)
        {
            //如果是修改文件则调用修改文件的相应方法
            FileInformation tempfi = new FileInformation();
            List<string> coverPaths = new List<string>();
            List<string> coverFilenames = new List<string>();
            //向文件信息编辑窗口提交数据
            _tempFIW.FileInf.Clear();
            tempfi.CreateTime = DateTime.Now;

            if (string.IsNullOrEmpty(uf.Keyword))
            {
                tempfi.Keyword = uf.FileName.Substring(0, uf.FileName.LastIndexOf("."));
            }
            else
            {
                tempfi.Keyword = uf.Keyword;
            }

            tempfi.FileName = uf.FileName;
            tempfi.FilePath = uf.Directory.Replace("\\", "/").ToLower();
            //标记为覆盖
            tempfi.Cover = true;
            if (WebContext.Current.User.UserID != 0)
            {
                tempfi.CreatePerson = WebContext.Current.User.UserName;
                tempfi.CreatePersonID = WebContext.Current.User.UserID;
            }
            else
            {
                tempfi.CreatePerson = "";
                tempfi.CreatePersonID = 0;
            }
            _tempFIW.FileInf.Add(tempfi);

            //将覆盖文件记录
            coverPaths.Add(uf.Directory);
            coverFilenames.Add(uf.FileName);

            if (coverFilenames.Count >= 1)
            {
                OverwriteFileDB(coverPaths, coverFilenames);
            }

            _tempFIW.myDataForm.CurrentIndex = 0;
            if (_tempFIW.FileInf.Count >= 1)
            {
                _tempFIW.Show();
                _tempFIW.Closed += new EventHandler(UpdateFileInformation_Closed);
            }
        }

        private void pw_ToDBComplete(object sender, UpdateFolderCompleteEventArgs e)
        {
            FileDictionaryConverter.NFolderComplete -= new FileDictionaryConverter.NewFolderCompleteHandler(pw_ToDBComplete);
            DisplayFileCollection.FileAction(Constants.FileAction.NewFolder, _currentDirectory, e.NewFolderName);
            //刷新
            if (FileDirectoryChanged != null)
            {
                FileDirectoryChanged(null, new EventArgs());
            }
            UpdateFolderName(null,new EventArgs());
            NewFolderButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }

        private void pw_Closed(object sender,EventArgs e)
        {
            int parentFolderID = 0;
            string fileType=string.Empty;
            string tempstr = string.Empty;
            List<string> paths;
            byte le =0;
            PopupWindow pw = (PopupWindow)sender;
            if (pw.DialogResult == true && pw.tbName.Text != string.Empty)
            {
                if (DisplayFileCollection != null)
                {
                    fileType = GetFolderIDByPath(_currentDirectory, Directory);

                    tempstr = _currentDirectory;
                    if (Directory.Length + 1 < tempstr.Length)
                    {
                        tempstr = tempstr.Substring(Directory.Length + 1);
                    }

                    paths = tempstr.Split('\\').Reverse().ToList();
                    int.TryParse(paths[0],out parentFolderID);
                    le = Convert.ToByte(paths.Count);

                    FileDictionaryConverter.NFolderComplete += new FileDictionaryConverter.NewFolderCompleteHandler(pw_ToDBComplete);
                    FileDictionaryConverter.NewFolderToDB(fileType, pw.tbName.Text, parentFolderID, le);
                    NewFolderButton.IsEnabled = false;
                    //myBusyIndicator.Content = OtherStrings.BusyIndicator_SavingData;
                    myBusyIndicator.IsBusy = true;
                }
            }
        }


        private void pwModify_ToDBComplete(object sender, UpdateFolderCompleteEventArgs e)
        {
            FileDictionaryConverter.MFolderComplete -= new FileDictionaryConverter.ModifyFolderCompleteHandler(pwModify_ToDBComplete);
            DisplayFileCollection.GetDirectoryContents(_currentDirectory);
            if (ParentFileSearchPage != null)
            {
                ParentFileSearchPage.UpdateFolderTree();
            }
            ModifyFileButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }

        private void pwModify_Closed(object sender, EventArgs e)
        {
            int folderID = -1;
            string tempstr = string.Empty;
            PopupWindow pw = (PopupWindow)sender;

            if (pw.DialogResult == true && pw.tbName.Text != string.Empty)
            {
                UserFile uf = (UserFile)FileList.SelectedItem;
               
                if (DisplayFileCollection != null)
                {
                    int.TryParse(uf.FileName, out folderID);

                    if (folderID >= 0)
                    {
                        FileDictionaryConverter.MFolderComplete += new FileDictionaryConverter.ModifyFolderCompleteHandler(pwModify_ToDBComplete);
                        FileDictionaryConverter.ModifyFolderToDB(pw.tbName.Text, folderID);
                        ModifyFileButton.IsEnabled = false;
                        //myBusyIndicator.Content = OtherStrings.BusyIndicator_SavingData;
                        myBusyIndicator.IsBusy = true;
                    }
                }
            }
        }
        /// <summary>
        /// 上传文件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void UploadFileButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_kdc.IsSubmitting)
            {
                if (!string.IsNullOrEmpty(_currentDirectory.Trim()))
                {
                    SelectFiles();
                }
                else
                {
                    MessageBox.Show(ControlStrings.FileBox_InvalidDirectory, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                }
            }
            else
            {
                MessageBox.Show(PageStrings.FileSearchPage_ISSubmitting, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
            }
        }

       

        /// <summary>
        /// 拖拽文件并上传
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void FileList_Drop(object sender, DragEventArgs e)
        {
            if (UploadFileButton.Visibility == Visibility.Visible)
            {
                if (!string.IsNullOrEmpty(_currentDirectory.Trim()))
                {
                    AddFiles((FileInfo[])e.Data.GetData(System.Windows.DataFormats.FileDrop));
                }
                else
                {
                    MessageBox.Show(ControlStrings.FileBox_InvalidDirectory, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                }
            }
        }

        /// <summary>
        /// 下载文件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void DownloadFileButton_Click(object sender, RoutedEventArgs e)
        {
            if (_allowDownload)
            {
                if (FileList.SelectedItem != null)
                {
                    UserFile uf = (UserFile)FileList.SelectedItem;
                    if (uf != null & uf.FileExtension.ToLower() != "folder")
                    {
                        string sfp = SelectFolder(uf);
                        if (sfp != null)
                        {
                            uf.State = Constants.FileStates.PreDownload;
                            uf.DownloadSafeFileName = sfp;
                            DownloadFiles();
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 删除文件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void DeleteFileButton_Click(object sender, RoutedEventArgs e)
        {
            if (_allowDelete)
            {
                if (FileList.SelectedItem != null)
                {
                    UserFile uf = (UserFile)FileList.SelectedItem;
                    MessageBoxResult result;

                    if (!_kdc.IsSubmitting && !_fileDeleted)
                    {
                        if (uf.FileExtension.ToLower().Equals("folder"))
                        {
                            //判断是否为允许删除的文件夹
                            if (!isSystemFolder(_currentDirectory))
                            {
                                result = MessageBox.Show(string.Format(ControlStrings.FileBox_FolderDeleteConfirm, uf.DisplayName), WindowStrings.PopupWindow_Title, MessageBoxButton.OKCancel);
                            }
                            else
                            {
                                result = MessageBoxResult.Cancel;
                                MessageBox.Show(PageStrings.FileSearchPage_CannotDelFolder, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                            }

                        }
                        else
                        {
                            result = MessageBox.Show(string.Format(ControlStrings.FileBox_FileDeleteComfirm, uf.DisplayName), WindowStrings.PopupWindow_Title, MessageBoxButton.OKCancel);
                        }

                        if (result == MessageBoxResult.OK)
                        {
                            _rDelFileCollectionItem = uf;
                            deleteFile(uf);
                        }
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.FileSearchPage_ISSubmitting, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                    }

                }
            }
        }

        /// <summary>
        /// 向上一级目录
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            //返回上级目录
            if (!_currentDirectory.Equals(Directory))
            {
                if (_currentDirectory.Contains(Directory))
                {
                    _currentDirectory = _currentDirectory.Substring(0, _currentDirectory.LastIndexOf('\\'));
                    this.DisplayFileCollection.GetDirectoryContents(_currentDirectory);
                }
            }
        }       

        /// <summary>
        /// 双击事件方法
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void fileBoxDoubleClickHelper_OnDoubleClick(object sender, DoubleClickEventArgs e)
        {
            UserFile uf = (e.CurrentFrameworkElement as System.Windows.Controls.ListBoxItem).Content as UserFile;
            if (uf.FileExtension.ToLower().Equals("folder"))
            {
                _currentDirectory = System.IO.Path.Combine(_currentDirectory, uf.FileName);
                this.DisplayFileCollection.GetDirectoryContents(_currentDirectory);
                if (_initialized == 0)
                {
                    GetAllFileinfDB();
                }
            }
            else
            {
                if (AllowFileOpen)
                {//直接打开远程文件 

                }
                else
                {//下载后在本机打开文件
                       
                }                
            }
        }

        /// <summary>
        /// 鼠标左键点击事件方法
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void FileList_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            FrameworkElement fe = e.OriginalSource as FrameworkElement;
            fileBoxDoubleClickHelper.SendMessage(fe.ParentOfType<ListBoxItem>());
        }
        #endregion        

        #region Methods

        //从数据库中读取文件信息
        private void GetAllFileinfDB()
        {
            _initialized = 2;
            var query = _kdc.Load(_kdc.GetFile_ManagementQuery());
            query.Completed += new EventHandler(Query_Completed);

        }

        //返回搜索结果，进行处理
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                myBusyIndicator.IsBusy = false;
                LoadOperation<File_Management> result = (LoadOperation<File_Management>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        List<File_Management> tempsu;
                        tempsu = result.Entities.ToList<File_Management>();
                        _fileCollectionDB = tempsu;
                        _initialized = 1;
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
        /// 选择文件夹
        /// </summary>
        private string SelectFolder(UserFile userFile)
        {
            SaveFileDialog ofd = new SaveFileDialog();
            if (userFile.FileExtension.Contains("."))
            {
                ofd.Filter = userFile.FileExtension.Substring(userFile.FileExtension.LastIndexOf(".") + 1)
                    + "|*." + userFile.FileExtension.Substring(userFile.FileExtension.LastIndexOf(".") + 1) + "|*.*|*.*";
            }
            else
            {
                ofd.Filter = userFile.FileExtension + "|*." + userFile.FileExtension + "|*.*|*.*";
            }
            ofd.DefaultFileName = userFile.FileName;
            ofd.DefaultExt = userFile.FileExtension;

            if (ofd.ShowDialog() == true)
            {
                userFile.DownloadSafeFileStream = ofd.OpenFile();
                return ofd.SafeFileName;
            }
            else
            {
                return null;
            }
        }

        /// <summary>
        /// 选择需要上传的文件
        /// </summary>
        private void SelectFiles()
        {
            OpenFileDialog ofd = new OpenFileDialog();
            ofd.Multiselect = true;

            try
            {
                //Check the file filter (filter is used to filter file extensions to select, for example only .jpg files)
                if (!string.IsNullOrEmpty(AppConfigModel.Instance.FileFilter))
                {
                    ofd.Filter = AppConfigModel.Instance.FileFilter;
                    ofd.FilterIndex = 5;
                }
            }
            catch (ArgumentException ex)
            {
                //User supplied a wrong configuration file
                ErrorWindow.CreateNew(ex.Message);
            }

            if (ofd.ShowDialog() == true)
            {
                AddFiles((FileInfo[])ofd.Files);
            }
        }

        /// <summary>
        /// 新增并上传多个文件
        /// </summary>
        /// <param name="files"></param>
        private void AddFiles(FileInfo[] files)
        {
            //判断文件数量是否在规定范围内
            if (files.Length <= 1) //AppConfigModel.Instance.MaxUploads)
            {

                List<string> coverFilename = new List<string>();
                List<string> coverPath = new List<string>();

                _tempFIW.FileInf.Clear();

                foreach (FileInfo file in files)
                {
                    AddFileToFileCollection(file, _tempFIW.FileInf, coverPath, coverFilename);
                }

                //如果有需要覆盖的文件则读取文件在数据库中的信息
                if (coverFilename.Count >= 1)
                {
                    OverwriteFileDB(coverPath, coverFilename);
                }

                _tempFIW.myDataForm.CurrentIndex = 0;
                if (_tempFIW.FileInf.Count >= 1)
                {
                    _tempFIW.Show();
                    _tempFIW.Closed += new EventHandler(FileInformation_Closed);
                }

            }
            else
                MessageBox.Show(string.Format(ControlStrings.FileBox_MaxUploads,AppConfigModel.Instance.FileMaxUploads), WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
        }

        //文件信息录入完成，开始执行操作
        private void FileInformation_Closed(object sender, EventArgs e)
        {
            FileInformationWindow tempFIW = (FileInformationWindow)sender;
            tempFIW.Closed -= new EventHandler(FileInformation_Closed);
            UploadFiles(tempFIW.FileInf); 
        }

        //文件信息录入完成，更新数据库数据
        private void UpdateFileInformation_Closed(object sender, EventArgs e)
        {
            FileInformationWindow tempFIW = (FileInformationWindow)sender;
            tempFIW.Closed -= new EventHandler(UpdateFileInformation_Closed);
            if (tempFIW.DialogResult.Equals(true))
            {
                File_Management docFile = new File_Management();
                File_Management mfile = new File_Management();
                bool fileCover;
                bool withUserFileInf;

                //读取用户录入的文件信息
                fileCover = false;
                withUserFileInf = false;
                if (tempFIW.FileInf != null)
                {
                    foreach (FileInformation tempFI in tempFIW.FileInf.ToList())
                    {
                        withUserFileInf = true;
                        fileCover = tempFI.Cover;
                        if (fileCover)
                        {
                            MessageBoxResult msgre = MessageBoxResult.None;
                            do
                            {
                                docFile.FileID = tempFI.FileID;
                                if (docFile.FileID == 0)
                                {
                                    msgre = MessageBox.Show(PageStrings.FileSearchPage_DataBaseLoadNotComplete, WindowStrings.PopupWindow_Title, MessageBoxButton.OKCancel);
                                }

                            } while (msgre != MessageBoxResult.Cancel && docFile.FileID == 0);

                            if (docFile.FileID == 0)
                            {

                                break;
                            }

                            //已经在读取过程中获得对象，无需在添加改变
                            docFile = _kdc.File_Managements.FirstOrDefault(c => c.FileID == docFile.FileID);
                            //更新内存中文件信息
                            mfile = _fileCollectionDB.FirstOrDefault(c => c.FileID == docFile.FileID);
                        }
                        docFile.Keyword = tempFI.Keyword;
                        docFile.CreateTime = tempFI.CreateTime;
                        docFile.CreateUserID = tempFI.CreatePersonID;

                        if (mfile != null)
                        {
                            mfile.Keyword = tempFI.Keyword;
                            mfile.CreateTime = tempFI.CreateTime;
                            mfile.CreateUserID = tempFI.CreatePersonID;
                        }
                    }


                    try
                    {
                        myBusyIndicator.IsBusy = true;
                        ModifyFileButton.IsEnabled = false;
                        SubmitOperation result = _kdc.SubmitChanges((submitOperation) =>
                        {
                            if (submitOperation.IsComplete)
                            {
                                if (submitOperation.HasError)
                                {
                                    _kdc.RejectChanges();
                                }
                                else
                                {
                                    //刷新
                                    UpdateFolderName(null, new EventArgs());
                                    myBusyIndicator.IsBusy = false;
                                    ModifyFileButton.IsEnabled = true;
                                }
                            }
                            else
                            {
                                _kdc.RejectChanges();
                            }
                        }
                            , null);
                    }
                    catch (Exception ex)
                    {
                        _kdc.RejectChanges();
                        myBusyIndicator.IsBusy = false;
                        ModifyFileButton.IsEnabled = true;
                        ErrorWindow.CreateNew(ex.Message);
                    }
                }


                if (withUserFileInf == false)
                {
                    docFile.CreateTime = DateTime.Now;
                    docFile.CreateUserID = 1;
                }
            }
        }
 
        /// <summary>
        /// 新增文件到文件集合中
        /// </summary>
        /// <param name="file"></param>
        private void AddFileToFileCollection(FileInfo file, ObservableCollection<FileInformation> fileInfs, List<string> coverPaths, List<string> coverFilenames)
        {
            FileInformation tempfi = new FileInformation();
            User currentUser = WebContext.Current.User;

            if (!DisplayFileCollection.FileNames.Contains(file.Name))
            {//判断文件是否重名
                if (file.OpenRead().Length <= AppConfigModel.Instance.FileMaxSize)
                {//判断文件大小是否在规定的范围内
                    UserFile userFile = new UserFile();
                    userFile.State = Constants.FileStates.PreUpload;
                    userFile.FileName = file.Name;
                    userFile.CreateTime = DateTime.Now;
                    userFile.FileExtension = file.Extension;
                    userFile.FileStream = file.OpenRead();

                    //向文件信息编辑窗口提交数据
                    tempfi.CreateTime = DateTime.Now;
                    tempfi.Keyword = file.Name.Substring(0,file.Name.LastIndexOf("."));
                    tempfi.FileName = file.Name;
                    tempfi.FilePath = _currentDirectory.Replace("\\", "/").ToLower();
                    if (currentUser.UserID != 0)
                    {
                        tempfi.CreatePerson = currentUser.UserName;
                        tempfi.CreatePersonID = currentUser.UserID;
                    }
                    else
                    {
                        tempfi.CreatePerson = "";
                        tempfi.CreatePersonID = 0;
                    }
                    fileInfs.Add(tempfi);

                    DisplayFileCollection.Add(userFile);
                }
                else
                {
                    MessageBox.Show(string.Format(ControlStrings.FileBox_MaxFileSize, file.Name, AppConfigModel.Instance.FileMaxSize), WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                }
            }
            else
            {//重名
                MessageBoxResult result = MessageBox.Show(string.Format(ControlStrings.FileBox_FileNameRepeat, file.Name), WindowStrings.PopupWindow_Title, MessageBoxButton.OKCancel);
                if (result == MessageBoxResult.OK)
                {
                    if (file.OpenRead().Length <= AppConfigModel.Instance.FileMaxSize)
                    {
                        foreach (UserFile uf in DisplayFileCollection.FileList)
                        {
                            if (uf.FileName.Equals(file.Name))
                            {
                                uf.State = Constants.FileStates.PreUpload;
                                uf.FileStream = file.OpenRead();

                                //向文件信息编辑窗口提交数据
                                tempfi.CreateTime = DateTime.Now;
                                tempfi.Keyword = file.Name.Substring(0, file.Name.LastIndexOf("."));
                                tempfi.FileName = file.Name;
                                tempfi.FilePath = uf.Directory.Replace("\\", "/").ToLower();
                                //标记为覆盖
                                tempfi.Cover = true;
                                if (currentUser.UserID != 0)
                                {
                                    tempfi.CreatePerson = currentUser.UserName;
                                    tempfi.CreatePersonID = currentUser.UserID;
                                }
                                else
                                {
                                    tempfi.CreatePerson = "";
                                    tempfi.CreatePersonID = 0;
                                }
                                fileInfs.Add(tempfi);

                                //将覆盖文件记录
                                coverPaths.Add(uf.Directory);
                                coverFilenames.Add(uf.FileName);

                                break;
                            }
                        }
                    }
                    else
                    {
                        MessageBox.Show(string.Format(ControlStrings.FileBox_MaxFileSize, file.Name, AppConfigModel.Instance.FileMaxSize), WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                    }
                }
            }
        }

        //从数据库覆盖文件信息数据,准备覆盖文件信息
        private void OverwriteFileDB(List<string> paths, List<string> filenames)
        {
            try
            {
                if (paths.Count != filenames.Count)
                {
                    throw new Exception("Unexpected error");
                }
                var query = _kdc.Load(_kdc.GetFileByPathFileNameListQuery(filenames, paths));
                query.Completed += new EventHandler(OverwriteFileQuery_Completed);
            }
            catch (Exception ex)
            {
                CancelUpload();
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        //查询完需要覆盖的文件开始准备从数据库修改
        private void OverwriteFileQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<File_Management> result = (LoadOperation<File_Management>)sender;
                Collection<FileInformation> fileInfs = _tempFIW.FileInf;

                if (result.TotalEntityCount >= 1)
                {
                    List<File_Management> tempFl = new List<File_Management>(result.Entities);
                    foreach (var q in tempFl)
                    {
                        if (fileInfs != null)
                        {
                            List<FileInformation> tempFI = fileInfs.Where(
                                c => c.FileName.ToLower() == q.Name.ToLower() 
                                    && c.FilePath.ToLower()==q.Path.ToLower()
                                ).ToList();
                            if (tempFI.Count >= 1)
                            {
                                tempFI[0].FileID = q.FileID;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                CancelUpload();
                ErrorWindow.CreateNew(ex.Message);
            }
        }


        /// <summary>
        /// 开始上传文件
        /// </summary>
        private void UploadFiles(Collection<FileInformation> fileInfs)
        {
            File_Management docFile = new File_Management();
            bool fileCover = false;
            bool withUserFileInf = false;
 
            try
            {
                DisplayFileCollection.FileUpLoadComplete += new EventHandler<EventArgs>(uploadFileComplete);

                foreach (UserFile file in DisplayFileCollection)
                {
                    if (file.State == Constants.FileStates.PreUpload)
                    {
                        docFile = new File_Management();

                        //读取用户录入的文件信息
                        fileCover = false;
                        withUserFileInf = false;
                        if (fileInfs != null)
                        {
                            List<FileInformation> tempFI = fileInfs.Where(c => c.FileName.ToLower() == file.FileName.ToLower()).ToList();
                            if (tempFI.Count >= 1)
                            {
                                withUserFileInf = true;
                                fileCover = tempFI[0].Cover;
                                if (fileCover)
                                {
                                    MessageBoxResult msgre= MessageBoxResult.None;
                                    do
                                    {
                                        docFile.FileID = tempFI[0].FileID;
                                        if (docFile.FileID == 0)
                                        {
                                            msgre = MessageBox.Show(PageStrings.FileSearchPage_DataBaseLoadNotComplete, WindowStrings.PopupWindow_Title, MessageBoxButton.OKCancel);
                                        }
                                        
                                    } while (msgre != MessageBoxResult.Cancel && docFile.FileID==0);

                                    if (docFile.FileID == 0)
                                    {
                                        DisplayFileCollection.FileUpLoadComplete -= new EventHandler<EventArgs>(uploadFileComplete);
                                        throw new Exception(PageStrings.FileSearchPage_DataBaseLoadError);
                                    }

                                    //已经在读取过程中获得对象，无需在添加改变
                                    docFile = _kdc.File_Managements.FirstOrDefault(c => c.FileID == docFile.FileID);
                                    //_kdc.File_Managements.Attach(docFile);
                                }
                                docFile.Keyword = tempFI[0].Keyword;
                                docFile.CreateTime = tempFI[0].CreateTime;
                                docFile.CreateUserID = tempFI[0].CreatePersonID;
                            }
                        }

                        docFile.Name = file.FileName;
                        docFile.FileSize = (Int32)file.FileSize;
                        docFile.Path = file.Directory;
                        docFile.FileType = file.FileExtension;
  
                        if (withUserFileInf == false)
                        {
                            docFile.CreateTime = DateTime.Now;
                            docFile.CreateUserID = 1;
                        }

                        //如果文件不是已存在则向数据库中添加记录
                        if (fileCover == false)
                        {
                            _kdc.File_Managements.Add(docFile);
                            _fileCollectionDB.Add(docFile);
                            //发送通知
                            List<string> toUserList = new List<string>();
                            foreach (Sys_User user in CommonDataModel.Instance.ActiveUser)
                            {
                                toUserList.Add(user.UserID.ToString());
                            }
                            sdc.Sys_SendMessageOld(toUserList.ToArray(), WebContext.Current.User.RealName, file.FileName, false, false, string.Empty, WebContext.Current.User.UserID);
                            //弹出短信框，用户操作发送短信
                            SendMessWindow smw = new SendMessWindow();
                            smw.Show();
                        }
                    }
                }

                //上传文件
                DisplayFileCollection.UploadFiles();

            }
            catch (Exception ex)
            {
                CancelUpload();
                ErrorWindow.CreateNew(ex.Message);
            }
            
        }
        SystemDomainContext sdc = new SystemDomainContext();
         //数据库添加失败取消上传操作
        private void CancelUpload()
        {
            if (DisplayFileCollection != null)
            {
                for (int i = 0; i < DisplayFileCollection.Count; i++)
                {
                    if (DisplayFileCollection[i].DBtate == false)
                    {
                        DisplayFileCollection[i].DBtate = true;
                        DisplayFileCollection.FileAction(Constants.FileAction.DeleteFile, DisplayFileCollection[i].Directory, DisplayFileCollection[i].FileName);
                    }
                }
            }
        }

        //数据库添加完成确认上传操作
        private void ConfirmUpload()
        {
            if (DisplayFileCollection != null)
            {
                for (int i = 0; i < DisplayFileCollection.Count; i++)
                {
                    if (DisplayFileCollection[i].DBtate == false)
                    {
                        DisplayFileCollection[i].DBtate = true;
                    }
                }
            }
        }

        /// <summary>
        /// 开始下载文件
        /// </summary>
        private void DownloadFiles()
        {
            DisplayFileCollection.DownloadFiles();
        }

        /// <summary>
        /// 删除指定文件或文件夹
        /// </summary>
        private void deleteFile(UserFile userFile)
        {
            if (DisplayFileCollection.Contains(userFile))
            {
                _DBFailNo = 0;
                _fileDeleted = false;
                //myBusyIndicator.Content = OtherStrings.BusyIndicator_DeleteData;
                myBusyIndicator.IsBusy = true;
                DisplayFileCollection.DeleteComplete += new EventHandler<EventArgs>(DeleteFileComplete);
                if (userFile.FileExtension.ToLower().Equals("folder"))
                {//删除文件夹及其文件
                    _rDelUserFile = userFile;

                    int parentFolderID = 0;

                    if (int.TryParse(userFile.FileName, out parentFolderID))
                    {
                        FileDictionaryConverter.DFolderComplete += new FileDictionaryConverter.DeleteFolderCompleteHandler(DelFolderToDBComplete);
                        FileDictionaryConverter.DelFolderToDB(parentFolderID);
                    }
                    else
                    {
                        myBusyIndicator.IsBusy = false;
                    }
                }
                else
                {//删除文件
                    DisplayFileCollection.FileAction(Constants.FileAction.DeleteFile, userFile.Directory, userFile.FileName);
                    deleteFileDB(Constants.FileAction.DeleteFile, userFile.Directory, userFile.FileName);
                }
            }
        }

        //从数据库删除目录信息成功，可进行实际文件删除
        private void DelFolderToDBComplete(object sender, UpdateFolderCompleteEventArgs e)
        {
            FileDictionaryConverter.NFolderComplete -= new FileDictionaryConverter.NewFolderCompleteHandler(pw_ToDBComplete);
            UserFile userFile = _rDelUserFile;
            //从所有文件夹中清除删除的文件夹
            if (_allFileDictionary.Any(c=>c.FileDictionaryID.ToString().Equals(userFile.FileName)))
            {
                _allFileDictionary.Remove(_allFileDictionary.First(c => c.FileDictionaryID.ToString().Equals(userFile.FileName)));
            }
            //发布文件夹改变事件
            if (FileDirectoryChanged != null)
            {
                FileDirectoryChanged(null, new EventArgs());
            }

            DisplayFileCollection.FileAction(Constants.FileAction.DeleteFolder, userFile.Directory, userFile.FileName);
            deleteFileDB(Constants.FileAction.DeleteFolder, userFile.Directory, userFile.FileName); 
        }

        //从数据库删除文件信息数据
        private void deleteFileDB(Constants.FileAction fileAction, string path, string filename)
        {
            bool delFolder = false;
            if (fileAction == Constants.FileAction.DeleteFolder)
            {
                delFolder = true;
            }
            var query = _kdc.Load(_kdc.GetFileByPathFileNameQuery(filename, path, delFolder));
            query.Completed += new EventHandler(delFileQuery_Completed);
        }

        //查询完需要删除的文件开始准备从数据库删除
        private void delFileQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<File_Management> result = (LoadOperation<File_Management>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    List<File_Management> tempFl = new List<File_Management>(result.Entities);
                    //标记要删除的数据供事件使用
                    _rDelFileDB = tempFl;
                    foreach (var q in tempFl)
                    {
                        _kdc.File_Managements.Remove(q);
                    }
                }
                _anDTimer.Tick += new EventHandler(canDelFileDB);
                _anDTimer.Start();
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }


        //等待文件实体删除，开始删除数据库记录
        private void canDelFileDB(object sender, EventArgs e)
        {
            if (_fileDeleted == true)
            {
                try
                {
                    SubmitOperation result = _kdc.SubmitChanges(delFileDBCallBack,null);

                    _DBFailNo = 0;
                    _fileDeleted = false;
                    _anDTimer.Tick -= new EventHandler(canDelFileDB);
                    _anDTimer.Stop();

                }
                catch (Exception ex)
                {
                    _DBFailNo++;
                    ErrorWindow.CreateNew(ex.Message);
                }
            }
            else
            {
                _DBFailNo++;
                if (_DBFailNo > 10)
                {
                    _kdc.RejectChanges();
                    _DBFailNo = 0;
                    _fileDeleted = false;
                    _anDTimer.Tick -= new EventHandler(canDelFileDB);
                    _anDTimer.Stop();
                }
            }
        }

        //删除数据库数据回调函数
        private void delFileDBCallBack(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {
                myBusyIndicator.IsBusy = false;
                //删除成功
                if(submitOperation.IsComplete)
                {
                    //发布删除成功事件
                    if (FileDeleteComplete != null)
                    {
                        if (_rDelFileCollectionItem != null)
                        {
                            DisplayFileCollection.Remove(_rDelFileCollectionItem);
                        }
                        FileDeleteComplete(null, new SearchListFileDeleteCompletedEventArgs(_rDelFileDB));
                    }
                }
                else if (submitOperation.HasError)
                {
                    _DBFailNo++;
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        //上传数据库数据回调函数
        private void upLoadFileDBCallBack(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {
                if (submitOperation.HasError)
                {
                    _kdc.RejectChanges();
                    CancelUpload();
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
                else if (submitOperation.IsComplete)
                {
                    ConfirmUpload();
                }
            }
        }

        //文件上传完成，可以进行数据库处理
        private void uploadFileComplete(object sender, EventArgs e)
        {
            DisplayFileCollection.FileUpLoadComplete -= new EventHandler<EventArgs>(uploadFileComplete);
            try
            {
                SubmitOperation result = _kdc.SubmitChanges(upLoadFileDBCallBack,null);
                //result.Completed += new EventHandler(accredUpload);
            }
            catch (Exception ex)
            {
                _kdc.RejectChanges();
                CancelUpload();
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        //文件删除完成，可以进行数据库处理
        private void DeleteFileComplete(object sender, EventArgs e)
        {
            DisplayFileCollection.DeleteComplete -= new EventHandler<EventArgs>(DeleteFileComplete);
            _fileDeleted = true;
        }
        /// <summary>
        /// 清空目录内容
        /// </summary>
        private void ClearContents()
        {
            DisplayFileCollection.Clear();
        }        
        #endregion

        private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            this.DownloadFileButton.IsEnabled = true;
            this.DeleteFileButton.IsEnabled = true;
            this.ModifyFileButton.IsEnabled = true;
        }


    }

    /// <summary>
    /// 文件列表选删除文件完成事件
    /// </summary>
    public class SearchListFileDeleteCompletedEventArgs : EventArgs
    {
        private List<File_Management> _deleteFile;

        public List<File_Management> DeleteFile
        {
            get { return _deleteFile; }
            set { _deleteFile = value; }
        }


        public SearchListFileDeleteCompletedEventArgs(List<File_Management> deleteFile)
        {
            DeleteFile = deleteFile;
        }
    }

}
