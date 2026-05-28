using System;
using System.ComponentModel;
using System.IO;
using System.Windows.Threading;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Lib.Converters;

namespace SageLightApplication.Lib.Helper
{
    public class UserFile : INotifyPropertyChanged
    {
        private string _fileName;
        private string _displayName;
        private string _upLoadFileName;
        private string _directory;
        private string _fileExtension;
        private string _stateIcon;
        private string _keyword;
        private Stream _fileStream;
        private Constants.FileStates _state;
        private bool _dbState = true;
        private double _bytesUploaded = 0;
        private double _bytesUploadedFinished = 0;
        private double _fileSize = 0;
        private float _percentage = 0;
        private float _percentageFinished = 0;
        private DateTime _createTime;
        private string _downloadSafeFileName;
        private byte[] _downloadFileStream;
        private IFileUploader _fileUploader;
        private IFileDownloader _fileDownloader;

        public Dispatcher UIDispatcher { get; set; }

        /// <summary>
        /// 当此个文件上传完成时触发
        /// </summary>
        public event EventHandler<EventArgs> UploadFinished;

        public event EventHandler<EventArgs> DownloadFinished;
        public event EventHandler<EventArgs> DownloadError;


        public DateTime CreateTime
        {
            get { return _createTime; }
            set 
            {
                _createTime = value;
                NotifyPropertyChanged("CreateTime");
            }
        }

        public string FileName
        {
            get { return _fileName; }
            set
            {
                _fileName = value;
                NotifyPropertyChanged("FileName");
            }
        }

        public string Keyword
        {
            get { return _keyword; }
            set { _keyword = value; }
        }

        public string DisplayName
        {
            get 
            {
                if (_displayName == null)
                {
                    return _fileName;
                }
                else
                {
                    return _displayName;
                } 
            }
            set { _displayName = value; }
        }

        //下载文件如果存放在内存中的存储位置
        public byte[] DownloadFileStream
        {
            get { return _downloadFileStream; }
            set { _downloadFileStream = value; }
        }

        public string UpLoadFileName
        {
            get
            {
                if (_upLoadFileName == null)
                {
                    return _fileName;
                }
                else
                {
                    return _upLoadFileName;
                }
            }
            set { _upLoadFileName = value; }
        }

        public string DisplayDirectory { get; set; }

        public string Directory
        {
            get { return _directory; }
            set { _directory = value; }
        }

        public string FileExtension
        {
            get { return _fileExtension; }
            set { _fileExtension = value; }
        }

        public string FileIcon
        {
            get 
            { 
                return IconPathConverter.GetFileIconSource(_fileExtension.Trim(new char[] {'.'}));
            }
        }

        public string StateIcon
        {
            get { return _stateIcon; }
        }

        public Constants.FileStates State
        {
            get { return _state; }
            set
            {
                if (_state != value)
                {
                    _state = value;
                    NotifyPropertyChanged("State");
                    _stateIcon = IconPathConverter.GetFileStateIconSource(_state);
                    NotifyPropertyChanged("StateIcon");
                }
            }
        }

        public bool DBtate
        {
            get { return _dbState; }
            set { _dbState = value; }
        }

        public string StateString
        {
            get { return _state.ToString(); }           
        }

        /// <summary>
        /// 下载时保存的文件路径和名称
        /// </summary>
        public string DownloadSafeFileName
        {
            get { return _downloadSafeFileName; }
            set { _downloadSafeFileName = value; }
        }

        public Stream DownloadSafeFileStream
        {
            get { return _fileStream; }
            set
            {
                _fileStream = value;
            }
        }

        public Stream FileStream
        {
            get { return _fileStream; }
            set
            {
                _fileStream = value;

                if (_fileStream != null)
                    _fileSize = _fileStream.Length;
            }
        }

        public double FileSize
        {
            get 
            {
                return _fileSize;
            }
            set
            {
                if (_fileSize != value)
                {
                    _fileSize = value;
                    NotifyPropertyChanged("FileSize");
                }
            }
        }

        public string FileSizeString
        {
            get {
                string size = "0 KB";
                if (_fileSize != 0)
                {
                    double byteCount = (double)_fileSize;
                    if (byteCount >= 1073741824)
                        size = String.Format("{0:##.##}", byteCount / 1073741824) + " GB";
                    else if (byteCount >= 1048576)
                        size = String.Format("{0:##.##}", byteCount / 1048576) + " MB";
                    else if (byteCount >= 1024)
                        size = String.Format("{0:##.##}", byteCount / 1024) + " KB";
                    else if (byteCount > 0 && byteCount < 1024)
                        size = "1 KB";              

                }

                return size;
                }
        }

        public double BytesUploaded
        {
            get { return _bytesUploaded; }
            set
            {
                _bytesUploaded = value;
                NotifyPropertyChanged("BytesUploaded");
                Percentage = (float)(value / FileSize);
            }
        }

        public double BytesUploadedFinished
        {
            get { return _bytesUploadedFinished; }
            set
            {
                _bytesUploadedFinished = value;
                NotifyPropertyChanged("BytesUploadedFinished");
                PercentageFinished = (float)(value / FileSize);
            }
        }

        /// <summary>
        /// From 0 to 1
        /// </summary>        
        public float Percentage
        {
            get { return _percentage; }
            set
            {
                _percentage = value;
                NotifyPropertyChanged("Percentage");
            }
        }

        /// <summary>
        /// From 0 to 1
        /// </summary>        
        public float PercentageFinished
        {
            get { return _percentageFinished; }
            set
            {
                _percentageFinished = value;
                NotifyPropertyChanged("PercentageFinished");
            }
        }

        public string ErrorMessage { get; set; }
        public void Upload()
        {            
            this.State = Constants.FileStates.Uploading;
            _fileUploader = new HttpFileUploader(this);
            _fileUploader.StartUpload();
            _fileUploader.UploadFinished += new EventHandler(fileUploader_UploadFinished);
        }

        private void fileUploader_UploadFinished(object sender, EventArgs e)
        {
            if (UploadFinished != null)
            {
                UploadFinished(this, new EventArgs());
            }
            _fileUploader = null;
            this.State = Constants.FileStates.Display;
            this.DBtate = false;       
        }

        public void Download()
        {
            this.State = Constants.FileStates.Downloading;
            _fileDownloader = new HttpFileDownloader(this);
            _fileDownloader.StartDownload();
            _fileDownloader.DownloadFinished += new EventHandler(fileDownloader_DownloadFinished);
            _fileDownloader.DownloadError+=new EventHandler(_fileDownloader_DownloadError);
        }

        private void _fileDownloader_DownloadError(object sender, EventArgs e)
        {
            _fileDownloader = null;
            this.State = Constants.FileStates.Display;
            if (DownloadError != null)
            {
                DownloadError(this, new EventArgs());
            }
        }

        private void fileDownloader_DownloadFinished(object sender, EventArgs e)
        {
            _fileDownloader = null;
            this.State = Constants.FileStates.Display;
            if (this.DownloadSafeFileStream != null)
            {
                this.DownloadSafeFileStream.Close();
            }
            if (DownloadFinished != null)
            {
                DownloadFinished(this, new EventArgs());
            }
        }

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
