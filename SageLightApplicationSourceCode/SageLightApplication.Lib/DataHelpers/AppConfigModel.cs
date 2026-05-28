using System;
using System.Net;
using System.Windows.Browser;
using System.Xml;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using System.Collections;
using System.Collections.Generic;

namespace SageLightApplication.Lib.Helper
{
    public class AppConfigModel
    {
        #region 客户相关信息字段
        /// <summary>
        /// 客户名称
        /// </summary>
        private string _customerName;
        public string CustomerName
        {
            get { return _customerName; }            
        }

        /// <summary>
        /// 客户Logo
        /// </summary>
        private string _customerLogo;
        public string CustomerLogo
        {
            get { return _customerLogo; }
        }

        /// <summary>
        /// 客户网址
        /// </summary>
        private string _customerWebsite;
        public string CustomerWebsite
        {
            get { return _customerWebsite; }
        }
        #endregion

        #region 头像相关信息字段
        private string _headImagePath;
        public string HeadImagePath
        {
            get { return _headImagePath; }
        }
        #endregion

        #region 文件相关信息字段
        /// <summary>
        /// 最大文件尺寸(KB)
        /// </summary>
        private int _fileMaxSize;
        public int FileMaxSize
        {
            get { return _fileMaxSize; }
        }

        private string _fileCustomParams;
        public string FileCustomParams
        {
            get { return _fileCustomParams; }
            set { _fileCustomParams = value; }
        }

        /// <summary>
        /// 最多上传数量
        /// </summary>
        private int _fileMaxUploads;
        public int FileMaxUploads
        {
            get { return _fileMaxUploads; }
        }

        /// <summary>
        /// 允许文件类型
        /// </summary>
        private string _fileFilter;
        public string FileFilter
        {
            get { return _fileFilter; }
        }

        /// <summary>
        /// 文件分块大小(KB)
        /// </summary>
        private int _fileChunkSize;
        public int FileChunkSize
        {
            get { return _fileChunkSize; }
        }
        #endregion

        #region BBS配置信息
        private string _bbsForumURL;
        public string BbsForumURL
        {
            get { return _bbsForumURL; }
            set { _bbsForumURL = value; }
        }
        #endregion

        #region QQ配置信息
        private string _tencentQQURL;
        public string TencentQQURL
        {
            get { return _tencentQQURL; }
            set { _tencentQQURL = value; }
        }

        #region BBS跳转信息
        private string _companyBBSURL;
        public string CompanyBBSURL
        {
            get { return _companyBBSURL; }
            set { _companyBBSURL = value; }
        }

        #endregion
        #endregion

        #region 任务相关信息
        private int _taskMonitoringTimeSpan;
        /// <summary>
        /// 任务管理监控程序池间隔时间
        /// </summary>
        public int TaskMonitoringTimeSpan
        {
            get { return _taskMonitoringTimeSpan; }
            set { _taskMonitoringTimeSpan = value; }
        }
        private int _popupMessageTaskTimeSpan;
        /// <summary>
        /// Popup接收消息任务间隔时间
        /// </summary>
        public int PopupMessageTaskTimeSpan
        {
            get { return _popupMessageTaskTimeSpan; }
            set { _popupMessageTaskTimeSpan = value; }
        }
        private int _canDelayTimeSpan;
        /// <summary>
        /// 容错时间
        /// </summary>
        public int CanDelayTimeSpan
        {
            get { return _canDelayTimeSpan; }
            set { _canDelayTimeSpan = value; }
        }
        private int _popUPDownTimeSpan;
        /// <summary>
        /// 消息框消失的时间
        /// </summary>
        public int PopUPDownTimeSpan
        {
            get { return _popUPDownTimeSpan; }
            set { _popUPDownTimeSpan = value; }
        }
        #endregion
        private static readonly AppConfigModel _dataSingleton = new AppConfigModel();
        public static AppConfigModel Instance
        {
            get { return _dataSingleton; }
        }

        private AppConfigModel()
        {
            InitConfigData();
        }

        #region 初始化AppConfig数据
        private void InitConfigData()
        {
            WebClient client = new WebClient();
            client.DownloadStringAsync(new Uri(HtmlPage.Document.DocumentUri, "AppConfig.xml"));
            client.DownloadStringCompleted += new DownloadStringCompletedEventHandler(client_DownloadStringCompleted);
         }

        private void client_DownloadStringCompleted(object sender, DownloadStringCompletedEventArgs e)
        {
            XmlReader reader = XmlReader.Create(new StringReader(e.Result));
            XDocument document = XDocument.Load(reader);
            IEnumerable<XElement> childElements = from x in document.Descendants("appSettings").Elements()
                                                  select x;
            foreach (XElement xe in childElements)
            {
                switch (xe.Attribute("key").Value.ToLower())
                {
                    case "headimage_path":
                        this._headImagePath = xe.Attribute("value").Value.ToString();
                        break;
                    case "customer_name":
                        this._customerName = xe.Attribute("value").Value.ToString();
                        break;
                    case "customer_logo":
                        this._customerLogo = xe.Attribute("value").Value.ToString();
                        break;
                    case "customer_website":
                        this._customerWebsite = xe.Attribute("value").Value.ToString();
                        break;
                    case "file_maxsize":
                        int.TryParse(xe.Attribute("value").Value.ToString(), out this._fileMaxSize);
                        if (this._fileMaxSize == 0)
                        {
                            this._fileMaxSize = int.MaxValue;
                        }
                        break;
                    case "File_CustomParams":
                        this._fileCustomParams = xe.Attribute("value").Value.ToString();
                        break;
                    case "file_maxuploads":
                        int.TryParse(xe.Attribute("value").Value.ToString(), out this._fileMaxUploads);
                        break;
                    case "file_filter":
                        this._fileFilter = xe.Attribute("value").Value.ToString();
                        break;
                    case "file_chunksize":
                        int.TryParse(xe.Attribute("value").Value.ToString(), out this._fileChunkSize);
                        break;
                    case "sagelightbbsurl":
                        _bbsForumURL = xe.Attribute("value").Value.ToString();
                        break;
                    case "tencenturl":
                        _tencentQQURL = xe.Attribute("value").Value.ToString();
                        break;
                    case "companybbsurl":
                        _companyBBSURL = xe.Attribute("value").Value.ToString();
                        break;
                    case "taskmonitoringtimespan":
                        int.TryParse(xe.Attribute("value").Value.ToString(), out this._taskMonitoringTimeSpan);
                        break;
                    case "popupmessagetasktimespan":
                        int.TryParse(xe.Attribute("value").Value.ToString(), out this._popupMessageTaskTimeSpan);
                        break;
                    case "candelaytimespan":
                        int.TryParse(xe.Attribute("value").Value.ToString(), out this._canDelayTimeSpan);
                        break;
                    case "popupdowntimespan":
                        int.TryParse(xe.Attribute("value").Value.ToString(), out this._popUPDownTimeSpan);
                        break;
                    default: break;
                }
            }            
        }
        #endregion
    }
}
