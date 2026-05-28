using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Windows;
using SageLightApplication.Views;
using SageLightApplication.Helpers;
using SageLightApplication.Models;
using System.Windows.Data;
using System.ComponentModel;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;

namespace SageLightApplication.Controls
{
    public partial class FileBox : UserControl, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public void OnPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }
        #region Fields
        /// <summary>
        /// 双击操作处理模块
        /// </summary>
        private DoubleClickHelper fileBoxDoubleClickHelper = new DoubleClickHelper();
        /// <summary>
        /// 文件集合
        /// </summary>
        private FileCollection _fileCollection;
        /// <summary>
        /// 当前文件路径
        /// </summary>
        private static string currentDirectory;
        private static string moduleID;
        private bool _allowDownload = false;
        private bool _allNewFolder = false;
        private bool _allowUpload = false;
        private bool _allowDelete = false;
        private string secondTitle=string.Empty;
        /// <summary>
        /// 次标题
        /// </summary>
        public string SecondTitle
        {
            get { return secondTitle; }
            set { secondTitle = value; }
        }

        private bool _isSaveToDB = false;
        /// <summary>
        /// 是否保存到数据库
        /// </summary>
        public bool IsSaveToDB
        {
            get { return _isSaveToDB; }
            set { _isSaveToDB = value; }
        }
        #endregion

        public FileBox()
        {
            InitializeComponent();
            fileBoxDoubleClickHelper.OnDoubleClick += new EventHandler<DoubleClickEventArgs>(fileBoxDoubleClickHelper_OnDoubleClick);
            
            if (_fileCollection == null)
            {
                _fileCollection = new FileCollection();
                _fileCollection.UIDispatcher = this.Dispatcher;
                FileList.ItemsSource = _fileCollection;
            }

            //初始化列表样式
            //FileList.Style = (Style)Application.Current.Resources["WrapListBox"];
            FileList.Style = null;
            FileList.SetValue(ItemsControl.ItemTemplateProperty, ListTemplate);
        }
        
        #region Properties
        #region 注册Directory依赖属性，FileBox的默认路径
        public string Directory
        {
            get { return (string)this.GetValue(DirectoryProperty); }
            set { this.SetValue(DirectoryProperty, value); }
        }

        public static readonly DependencyProperty DirectoryProperty = DependencyProperty.Register(
          "Directory", typeof(string), typeof(FileBox), new PropertyMetadata(null, new PropertyChangedCallback(OnDirectoryChanged)));

        private static void OnDirectoryChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            FileBox fb = (sender as FileBox);
            if(fb != null)
            {
                if (e.NewValue == null)
                {
                    fb._fileCollection.Clear();
                    fb.IsEnabled = false;
                }
                else
                {
                    currentDirectory = (string)e.NewValue;
                    fb._fileCollection.GetDirectoryContents(currentDirectory);
                }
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
            "AllowFileOpen", typeof(bool), typeof(FileBox), new PropertyMetadata(true, new PropertyChangedCallback(OnAllowFileOpenChanged)));

        private static void OnAllowFileOpenChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            FileBox fb = (sender as FileBox);
            if (fb != null)
            {
                fb._fileCollection.AllowFileOpen = (bool)e.NewValue;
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
          "ModuleID", typeof(string), typeof(FileBox), new PropertyMetadata(null, new PropertyChangedCallback(OnModuleIDChanged)));

        private static void OnModuleIDChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            FileBox fb = (sender as FileBox);
            if (fb != null)
            {
                moduleID = (string)e.NewValue;
                fb.SetPermissionAndButton(moduleID);
            }
        }
        #endregion
        #endregion

        #region Event Methods
        public void SetPermissionAndButton(string moduleID)
        {
            DisableAllOperation();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(moduleID);

            if (_userPermissions.Length == 0)
            {
                return;
            }

            if (_userPermissions[0])
            {
                _allowDownload = true;
                DownloadFileButton.Visibility = System.Windows.Visibility.Visible;
            }

            if (_userPermissions[1] || _userPermissions[2])
            {
                _allNewFolder = true;
                NewFolderButton.Visibility = System.Windows.Visibility.Visible;
                _allowUpload = true;
                UploadFileButton.Visibility = System.Windows.Visibility.Visible;
            }           

            if (_userPermissions[3])
            {
                _allowDelete = true;
                DeleteFileButton.Visibility = System.Windows.Visibility.Visible;
            }
        }



        /// <summary>
        /// 禁用所有操作
        /// </summary>
        public void DisableAllOperation()
        {
            NewFolderButton.Visibility = System.Windows.Visibility.Collapsed;
            UploadFileButton.Visibility = System.Windows.Visibility.Collapsed;
            DeleteFileButton.Visibility = System.Windows.Visibility.Collapsed;
            DownloadFileButton.Visibility = System.Windows.Visibility.Collapsed;
            this._allowDownload = false;
            this._allNewFolder = false;
            this._allowUpload = false;
            this._allowDelete = false;
        }

        /// <summary>
        /// 开发所有操作
        /// </summary>
        public void AllowAllOperation()
        {
            NewFolderButton.Visibility = System.Windows.Visibility.Visible;
            UploadFileButton.Visibility = System.Windows.Visibility.Visible;
            DeleteFileButton.Visibility = System.Windows.Visibility.Visible;
            DownloadFileButton.Visibility = System.Windows.Visibility.Visible;
            this._allowDownload = true;
            this._allNewFolder = true;
            this._allowUpload = true;
            this._allowDelete = true;
        }
        /// <summary>
        /// 允许上传文件
        /// </summary>
        public void AllowUploadFile()
        {
            this._allowUpload = true;
            UploadFileButton.Visibility = System.Windows.Visibility.Visible;
        }

        /// <summary>
        /// 允许创建文件夹
        /// </summary>
        public void AllowCreateFolder()
        {
            this._allNewFolder = true;
            NewFolderButton.Visibility = System.Windows.Visibility.Visible;
        }

        /// <summary>
        /// 允许删除文件
        /// </summary>
        public void AllowDeleteFile()
        {
            this._allowDelete = true;
            DeleteFileButton.Visibility = System.Windows.Visibility.Visible;
        }

        /// <summary>
        /// 允许下载文件
        /// </summary>
        public void AllowDownFile()
        {
            this._allowDownload = true;
            DownloadFileButton.Visibility = System.Windows.Visibility.Visible;
        }

        private void UserControl_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (this.ActualWidth < 330)
            {
                if (ListStyleCombo.Visibility == Visibility.Visible)
                {
                    ListStyleCombo.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                if (ListStyleCombo.Visibility == Visibility.Collapsed )
                {
                    ListStyleCombo.Visibility = Visibility.Visible;
                }
            }
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            ListStyleCombo.SelectedIndex = 1;
            SecondTitleTextBlock.Text = SecondTitle;
            //Binding tempBinding = new Binding();
            //tempBinding = new Binding();
            //tempBinding.Path = new PropertyPath("ToolsVisibility");
            //tempBinding.Mode = BindingMode.TwoWay;
            //NewFolderButton.SetBinding(Button.VisibilityProperty, tempBinding);
            //UploadFileButton.SetBinding(Button.VisibilityProperty, tempBinding);
            //DownloadFileButton.SetBinding(Button.VisibilityProperty, tempBinding);
            //DeleteFileButton.SetBinding(Button.VisibilityProperty, tempBinding);
        }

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
                        if (FileList != null)
                        {
                            FileList.Style = null;
                            FileList.SetValue(ItemsControl.ItemTemplateProperty, ListTemplate);
                        }
                        break;
                    case 1:
                        if (FileList != null)
                        {
                            FileList.Style = (Style)Application.Current.Resources["WrapListBox"];
                            FileList.SetValue(ItemsControl.ItemTemplateProperty, WrapTemplate);
                        }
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
            if (_allNewFolder)
            {
                if (!string.IsNullOrEmpty(currentDirectory))
                {
                    PopupWindow pw = new PopupWindow();
                    pw.Title = WindowStrings.PopupWindow_Title;
                    pw.Image = "folder";
                    pw.Lable = ControlStrings.FileBox_NewFolder;
                    pw.Closed += new EventHandler(pw_Closed);
                    if (_fileCollection != null)
                    {
                        pw.Names = _fileCollection.FileNames;
                    }
                    pw.Show();
                }
                else
                {
                    MessageBox.Show(ControlStrings.FileBox_InvalidDirectory, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                }
            }
        }

        private void pw_Closed(object sender,EventArgs e)
        {
            PopupWindow pw = (PopupWindow)sender;
            if (pw.DialogResult == true && pw.tbName.Text != string.Empty)
            {
                if (_fileCollection != null)
                {
                    _fileCollection.FileAction(Constants.FileAction.NewFolder, currentDirectory, pw.tbName.Text);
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
            if (_allowUpload)
            {
                if (!string.IsNullOrEmpty(currentDirectory.Trim()))
                {
                    SelectFiles();
                }
                else
                {
                    MessageBox.Show(ControlStrings.FileBox_InvalidDirectory, WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                }
            }
        }

        /// <summary>
        /// 拖拽文件并上传
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void FileList_Drop(object sender, DragEventArgs e)
        {
            if (_allowUpload)
            {
                if (!string.IsNullOrEmpty(currentDirectory.Trim()))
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
                    if (uf.FileExtension.ToLower().Equals("folder"))
                        result = MessageBox.Show(string.Format(ControlStrings.FileBox_FolderDeleteConfirm, uf.FileName), WindowStrings.PopupWindow_Title, MessageBoxButton.OKCancel);
                    else
                        result = MessageBox.Show(string.Format(ControlStrings.FileBox_FileDeleteComfirm, uf.FileName), WindowStrings.PopupWindow_Title, MessageBoxButton.OKCancel);

                    if (result == MessageBoxResult.OK)
                        DeleteFile(uf);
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
            if (currentDirectory != null && Directory != null)
            {
                //返回上级目录
                if (!currentDirectory.Equals(Directory))
                {
                    if (currentDirectory.Contains(Directory))
                    {
                        currentDirectory = currentDirectory.Substring(0, currentDirectory.LastIndexOf('\\'));
                        this._fileCollection.GetDirectoryContents(currentDirectory);
                    }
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
                currentDirectory = System.IO.Path.Combine(currentDirectory, uf.FileName);
                this._fileCollection.GetDirectoryContents(currentDirectory);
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
                    ofd.Filter = AppConfigModel.Instance.FileFilter;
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
            if (files.Length <= AppConfigModel.Instance.FileMaxUploads)
            {
                foreach (FileInfo file in files)
                {
                    AddFileToFileCollection(file);
                }

                UploadFiles();
            }
            else
                MessageBox.Show(string.Format(ControlStrings.FileBox_MaxUploads, AppConfigModel.Instance.FileMaxUploads), WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
        }

        /// <summary>
        /// 新增文件到文件集合中
        /// </summary>
        /// <param name="file"></param>
        private void AddFileToFileCollection(FileInfo file)
        {
            if (!_fileCollection.FileNames.Contains(file.Name))
            {//判断文件是否重名
                if (file.OpenRead().Length <= AppConfigModel.Instance.FileMaxSize)
                {//判断文件大小是否在规定的范围内
                    UserFile userFile = new UserFile();
                    userFile.State = Constants.FileStates.PreUpload;
                    userFile.FileName = file.Name;
                    userFile.FileExtension = file.Extension;
                    userFile.FileStream = file.OpenRead();
                    _fileCollection.Add(userFile);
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
                        foreach (UserFile uf in _fileCollection.FileList)
                        {
                            if (uf.FileName.Equals(file.Name))
                            {
                                uf.State = Constants.FileStates.PreUpload;
                                uf.FileStream = file.OpenRead();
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

        /// <summary>
        /// 开始上传文件
        /// </summary>
        private void UploadFiles()
        {
            _fileCollection.UploadFiles();
            if (IsSaveToDB)
            {
                _fileCollection.FileUpLoadComplete += _fileCollection_FileUpLoadComplete;
            }
        }
        private KnowledgeDomainContext _kdc = new KnowledgeDomainContext();
        void _fileCollection_FileUpLoadComplete(object sender, EventArgs e)
        {
            FileCollection fileInfos = sender as FileCollection;
            foreach (UserFile uf in fileInfos)
            {
                if (!uf.FileExtension.Equals("folder"))
                {
                    File_Management file = new File_Management();
                    file.CreateTime = System.DateTime.Now;
                    file.CreateUserID = WebContext.Current.User.UserID;
                    file.FileSize = (Int32)uf.FileSize;
                    file.Path = uf.Directory;
                    file.FileType = uf.FileExtension;
                    file.Name = uf.FileName;
                    file.ServiceType = 0;
                    file.Profession = 0;
                    _kdc.File_Managements.Add(file);
                }
            }
            _kdc.SubmitChanges();
            //if (fileInfos != null && fileInfos.Count > 0)
            //{
            //    File_Management file = new File_Management();
            //    file.CreateTime = System.DateTime.Now;
            //    file.CreateUserID = WebContext.Current.User.UserID;
            //    file.FileSize = (Int32)fileInfos[0].FileSize;
            //    file.Path = fileInfos[0].Directory;
            //    file.FileType = fileInfos[0].FileExtension;
            //    file.Name = fileInfos[0].FileName;
            //    file.ServiceType = 0;
            //    file.Profession = 0;
            //    _kdc.File_Managements.Add(file);
            //    _kdc.SubmitChanges();
                //try
                //{
                //    SubmitOperation result = _kdc.SubmitChanges((submitOperation) =>
                //    {
                //        if (submitOperation.IsComplete)
                //        {
                //            if (submitOperation.HasError)
                //            {
                //                _kdc.RejectChanges();
                //            }
                //        }
                //        else
                //        {
                //            _kdc.RejectChanges();
                //        }
                //    }, null);
                //}
                //catch (Exception ex)
                //{
                //    _kdc.RejectChanges();
                //}
            //}
        }

        /// <summary>
        /// 开始下载文件
        /// </summary>
        private void DownloadFiles()
        {
            _fileCollection.DownloadFiles();
        }

        /// <summary>
        /// 删除指定文件或文件夹
        /// </summary>
        private void DeleteFile(UserFile userFile)
        {
            if (_fileCollection.Contains(userFile))
            {
                if (userFile.FileExtension.ToLower().Equals("folder"))
                {//删除文件夹及其文件
                    _fileCollection.FileAction(Constants.FileAction.DeleteFolder, currentDirectory, userFile.FileName);
                }
                else
                {//删除文件
                    _fileCollection.FileAction(Constants.FileAction.DeleteFile, currentDirectory, userFile.FileName);
                }
            }
        }

        /// <summary>
        /// 清空目录内容
        /// </summary>
        private void ClearContents()
        {
            _fileCollection.Clear();
        }        
        #endregion

    }
}
