using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.Serialization;
using System.ComponentModel.DataAnnotations;
using SageLightApplication.Lib.Helper;
using System.Windows.Controls;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.ComponentModel;
using SageLightApplication.Lib.Definitions;
using System.Windows.Threading;
using SageLightApplication.Views;

namespace SageLightApplication.Models
{
    //头像处理类型
    public class HeadImageModel : INotifyPropertyChanged
    {
        #region 事件

        
        public delegate void ImageFileLoaded(object sender, ImageFileLoadEventArgs e);
        public event ImageFileLoaded ImageFileLoadComplete;

        #endregion

        #region 属性
        private ImageSource _currentHeadImage;
        public ImageSource CurrentHeadImage
        {
            get
            {
                if (_currentHeadImage == null)
                {
                    _currentHeadImage = _defaultHeadImage;
                }
                return _currentHeadImage; 
            }
        }

        //实例
        private static readonly HeadImageModel _hIMSingleton = new HeadImageModel();
        public static HeadImageModel Instance
        {
            get { return _hIMSingleton; }
        }
        #endregion

        //默认头像
        private ImageSource _defaultHeadImage;

        private Image _tempHeadImage;

        private FileInfo _tempUploadFileFullName;

        private string _sysPath = "/";

        public HeadImageModel()
        {
            _defaultHeadImage = new BitmapImage(new Uri("/Assets/Images/Internal/menu-user-photo.png",UriKind.Relative));
            _sysPath = AppConfigModel.Instance.HeadImagePath;
        }

   
        #region 方法

        //从内存读取image
        public void LoadImageFile(byte[] fileStream)
        {
            bool isbmp = false;

            //判断是否为BMP文件
            if (fileStream.Length >= 2)
            {
                if (fileStream[0] == 66 && fileStream[1] == 77)
                {
                    isbmp = true;
                }
            }
            if (isbmp)
            {
                BMPDecoder.ImageFileLoadComplete += new BMPDecoder.ImageFileLoaded(BMPDecoder_ImageFileLoadComplete);
                BMPDecoder.LoadBMPFile(fileStream);
            }
            else
            {
                if (ImageFileLoadComplete != null)
                {
                    MemoryStream ms = new System.IO.MemoryStream(fileStream);
                    BitmapImage tempbi = new BitmapImage();
                    tempbi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    tempbi.SetSource(ms);
                    ImageFileLoadComplete(null, new ImageFileLoadEventArgs(tempbi));
                }
            }
            
        }

        //从文件读取image
        #region 从文件读取image
        public void LoadImageFile(FileInfo fileName)
        {
            FileInfo tempfi = fileName;
            FileStream tempfs = tempfi.OpenRead();
            byte[] tempbytes = { 0, 0 };
            tempfs.Read(tempbytes, 0, 2);

            //判断是否为BMP文件
            if (tempbytes[0] == 66 && tempbytes[1] == 77)
            {
                BMPDecoder.ImageFileLoadComplete += new BMPDecoder.ImageFileLoaded(BMPDecoder_ImageFileLoadComplete);
                BMPDecoder.LoadBMPFile(fileName);
            }
            else
            {
                if (ImageFileLoadComplete != null)
                {
                    BitmapImage tempbi = new BitmapImage();
                    tempbi.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    tempbi.SetSource(tempfs);
                    ImageFileLoadComplete(null, new ImageFileLoadEventArgs(tempbi));
                }
            }
            tempfs.Close();
        }
        #endregion

        private void BMPDecoder_ImageFileLoadComplete(object sender, ImageFileLoadEventArgs e)
        {
            BMPDecoder.ImageFileLoadComplete -= new BMPDecoder.ImageFileLoaded(BMPDecoder_ImageFileLoadComplete);
            if (ImageFileLoadComplete != null)
            {
                ImageFileLoadComplete(null, new ImageFileLoadEventArgs(e.Image));
            }
        }

        #region 上传头像
  
        private void HeadImage_UploadFinished(object sender, EventArgs e)
        {
            UserFile tempuf = (UserFile)sender;

            ImageFileLoadComplete += new ImageFileLoaded(SetTempHeadImage);
            LoadImageFile(_tempUploadFileFullName);

            if (tempuf.UpLoadFileName.Equals(WebContext.Current.User.UserGUID))
            {
                HeadImageModel.Instance.UpdateCurrentUser(tempuf.UpLoadFileName, _tempHeadImage.Dispatcher);
            }
        }

        private void SetTempHeadImage(object sender, ImageFileLoadEventArgs e)
        {
            ImageFileLoadComplete -= new ImageFileLoaded(SetTempHeadImage);
            if (_tempHeadImage != null)
            {
                _tempHeadImage.Source = e.Image;
            }
        }

        /// <summary>
        /// 根据文件流上传头像
        /// </summary>
        /// <param name="guid">用户GUID</param>
        /// <param name="displayImage">负责显示的image</param>
        public void UpLoadHeadImageFiles(string guid, FileInfo fileName, Image displayImage)
        {
            if (displayImage.Dispatcher != null)
            {
                _tempHeadImage = displayImage;

                FileInfo file = fileName;
                if (file.OpenRead().Length <= AppConfigModel.Instance.FileMaxSize)
                {
                    //判断文件大小是否在规定的范围内
                    _tempUploadFileFullName = file;
                    UserFile tempuf = new UserFile();
                    tempuf.State = Constants.FileStates.PreUpload;
                    tempuf.Directory = _sysPath;
                    tempuf.FileName = file.Name;
                    tempuf.UpLoadFileName = guid;
                    tempuf.FileExtension = file.Extension;
                    tempuf.UIDispatcher = displayImage.Dispatcher;
                    tempuf.FileStream = file.OpenRead();

                    tempuf.Upload();
                    tempuf.UploadFinished += new EventHandler<EventArgs>(HeadImage_UploadFinished);
                }
            }
        }

        /// <summary>
        /// 根据文件名上传头像
        /// </summary>
        /// <param name="guid">用户GUID</param>
        /// <param name="displayImage">负责显示的image</param>
        public void UpLoadHeadImageFiles(string guid, string fileName, Image displayImage)
        {
            if (displayImage.Dispatcher != null)
            {
                if (System.IO.File.Exists(fileName))
                {
                    _tempHeadImage = displayImage;

                    FileInfo file = new FileInfo(fileName);
                    if (file.OpenRead().Length <= AppConfigModel.Instance.FileMaxSize)
                    {
                        //判断文件大小是否在规定的范围内
                        _tempUploadFileFullName = file;
                        UserFile tempuf = new UserFile();
                        tempuf.State = Constants.FileStates.PreUpload;
                        tempuf.Directory = _sysPath;
                        tempuf.FileName = file.Name;
                        tempuf.UpLoadFileName = guid;
                        tempuf.FileExtension = file.Extension;
                        tempuf.UIDispatcher = displayImage.Dispatcher;
                        tempuf.FileStream = file.OpenRead();

                        tempuf.Upload();
                        tempuf.UploadFinished += new EventHandler<EventArgs>(HeadImage_UploadFinished);
                    }
                }
            }
        }

        /// <summary>
        /// 选择头像文件
        /// </summary>
        /// <param name="guid">用户GUID</param>
        /// <param name="displayImage">负责显示的image</param>
        public void SelectHeadImageFiles(string guid, Image displayImage)
        {
            if (displayImage.Dispatcher != null)
            {
                OpenFileDialog ofd = new OpenFileDialog();
                ofd.Multiselect = false;
                _tempHeadImage = displayImage;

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
                        _tempUploadFileFullName = file;
                        UserFile tempuf = new UserFile();
                        tempuf.State = Constants.FileStates.PreUpload;
                        tempuf.Directory = _sysPath;
                        tempuf.FileName = file.Name;
                        tempuf.UpLoadFileName = guid;
                        tempuf.FileExtension = file.Extension;
                        tempuf.UIDispatcher = displayImage.Dispatcher;
                        tempuf.FileStream = file.OpenRead();

                        tempuf.Upload();
                        tempuf.UploadFinished += new EventHandler<EventArgs>(HeadImage_UploadFinished);
                    }
                }
            }
        }
        #endregion

        #region 获取头像
        /// <summary>
        /// 根据用户GUID获取头像
        /// </summary>
        /// <param name="guid">用户GUID</param>
        /// <param name="displayImage">负责显示的image</param>
        public void GetHeadImageByUserGUID(string guid,Image displayImage)
        {
            if (displayImage.Dispatcher != null)
            {
                UserFile tempuf = new UserFile();
                tempuf.State = Constants.FileStates.PreDownload;
                _tempHeadImage = displayImage;

                tempuf.Directory = _sysPath;
                tempuf.FileName = guid;
                tempuf.UIDispatcher = displayImage.Dispatcher;
                tempuf.DownloadSafeFileName = null;
                //if (!Directory.Exists(_tempPath))
                //{//目录不存在
                //    new DirectoryInfo(_tempPath).Create();
                //}
                tempuf.Download();
                tempuf.DownloadFinished += new EventHandler<EventArgs>(HeadImage_DownloadFinished);
                tempuf.DownloadError += new EventHandler<EventArgs>(HeadImage_DownloadError);
            }
        }

        private void HeadImage_DownloadError(object sender, EventArgs e)
        {
            _tempHeadImage.Source = _defaultHeadImage;
        }

        private void HeadImage_DownloadFinished(object sender, EventArgs e)
        {
            UserFile tempuf = (UserFile)sender;
            
            ImageFileLoadComplete += new ImageFileLoaded(SetTempHeadImage);
            LoadImageFile(tempuf.DownloadFileStream);
        }
        #endregion

        #region 下载当前用户头像
        /// <summary>
        /// 更新当前用户头像
        /// </summary>
        /// <param name="guid">用户GUID</param>
        /// <param name="UIdispatcher">需要使用的线程 填写this.dispatcher</param>
        public void UpdateCurrentUser(string guid,Dispatcher UIdispatcher)
        {
            if (UIdispatcher != null)
            {
                UserFile tempuf = new UserFile();
                tempuf.State = Constants.FileStates.PreDownload;
                tempuf.Directory = "/HeadImage/";
                tempuf.FileName = guid;
                tempuf.UIDispatcher = UIdispatcher;
                tempuf.DownloadSafeFileName = null;

                //判断是否需要下载头像
                if (guid == null)
                {
                    ImageFileLoadComplete += new ImageFileLoaded(SetCurrentHeadImage);
                    SetCurrentHeadImage(null,new ImageFileLoadEventArgs(_defaultHeadImage));
                }
                else
                {
                    tempuf.Download();
                    tempuf.DownloadFinished += new EventHandler<EventArgs>(CurrentHeadImage_DownloadFinished);
                }
            }
        }

        private void CurrentHeadImage_DownloadFinished(object sender, EventArgs e)
        {
            UserFile tempuf = (UserFile)sender;
            ImageFileLoadComplete += new ImageFileLoaded(SetCurrentHeadImage);
            LoadImageFile(tempuf.DownloadFileStream);
           
        }

        private void SetCurrentHeadImage(object sender, ImageFileLoadEventArgs e)
        {
            ImageFileLoadComplete -= new ImageFileLoaded(SetCurrentHeadImage);
            _currentHeadImage = e.Image;
            NotifyPropertyChanged("CurrentHeadImage");
        }
        #endregion
        #endregion

        #region INotifyPropertyChanged Members
        private void NotifyPropertyChanged(string prop)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(prop));
            }
        }
        public event PropertyChangedEventHandler PropertyChanged;
        #endregion
    }

}
