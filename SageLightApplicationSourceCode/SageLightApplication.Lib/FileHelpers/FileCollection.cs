using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using mpost.SilverlightFramework;
using System.Net;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using System.Windows.Threading;

namespace SageLightApplication.Lib.Helper
{
    public class FileCollection : ObservableCollection<UserFile>
    {
        /// <summary>
        /// 文件删除完成
        /// </summary>
        public event EventHandler<EventArgs> DeleteComplete;

        /// <summary>
        /// 文件夹内容获取完成
        /// </summary>
        public event EventHandler<EventArgs> FolderLoadComplete;

        /// <summary>
        /// 文件上传完成
        /// </summary>
        public event EventHandler<EventArgs> FileUpLoadComplete;

        #region Fields
        /// <summary>
        /// 当前目录（相对路径）
        /// </summary>
        private string _directory;
        /// <summary>
        /// 检索文件调用的URL
        /// </summary>
        /// 

        //记录总共上传文件的数量
        private int UploadCount = 0;
        private string _fileFinderUrl;
        private Constants.FileAction _fileAction;
        #endregion

        #region Properties
        /// <summary>
        /// 是否允许直接打开文件
        /// </summary>
        public bool AllowFileOpen { get; set; }
        /// <summary>
        /// UI线程服务
        /// </summary>
        public Dispatcher UIDispatcher { get; set; }
        /// <summary>
        /// 文件列表
        /// </summary>
        public IList<UserFile> FileList
        {
            get { return this.Items; }
        }
        /// <summary>
        /// 文件/文件夹名称列表
        /// </summary>
        private List<string> _fileNames = new List<string>();
        public List<string> FileNames
        {
            get { return _fileNames; }
        }
        #endregion

        #region Events
        public event EventHandler FileAddedEvent;
        public event EventHandler FileRemovedEvent;
        #endregion
        /// <summary>
        /// FileCollection constructor
        /// </summary>
        /// <param name="customParams"></param>
        /// <param name="maxUploads"></param>
        public FileCollection()
        {

        }

        #region Methods
        #region 获得指定目录的内容
        /// <summary>
        /// 初始化目录内容
        /// </summary>
        /// <param name="directory">当前路径（相对路径）</param>
        public void GetDirectoryContents(string directory)
        {
            if (string.IsNullOrEmpty(_fileFinderUrl))
                _fileFinderUrl = new CustomUri("HttpHandlers/HttpFileManageHandler.ashx").ToString();

            this.Clear();
            _fileAction = Constants.FileAction.BrowseDirectory;
            _directory = directory.Replace('\\', '/');
            UriBuilder httpHandlerUrlBuilder = new UriBuilder(_fileFinderUrl);
            httpHandlerUrlBuilder.Query = string.Format("{4}path={0}&action={1}&name={2}&param={3}", _directory, (int)_fileAction, "", AppConfigModel.Instance.FileCustomParams, string.IsNullOrEmpty(httpHandlerUrlBuilder.Query) ? "" : httpHandlerUrlBuilder.Query.Remove(0, 1) + "&");
            HttpWebRequest webRequest = (HttpWebRequest)WebRequest.Create(httpHandlerUrlBuilder.Uri);
            webRequest.Method = "POST";
            webRequest.ContentType = "application/x-www-form-urlencoded";
            webRequest.BeginGetResponse(new AsyncCallback(GetResponseContent), webRequest);
        }

        /// <summary>
        /// 获得HTTP响应的内容
        /// </summary>
        /// <param name="asyncResult"></param>
        private void GetResponseContent(IAsyncResult asyncResult)
        {
            WebRequest request = asyncResult.AsyncState as WebRequest;
            WebResponse response = request.EndGetResponse(asyncResult);
            this.UIDispatcher.BeginInvoke(() =>
                {
                    if (response.GetResponseStream().Length > 0)
                    {
                        List<DirectoryContent> contentList = (DataDeserializer.Deserialize<DirectoryContents>(response.GetResponseStream()) as DirectoryContents).DirectoryList;
                        if (contentList.Count >= 1)
                        {
                            foreach (DirectoryContent content in contentList)
                            {
                                UserFile userFile = new UserFile();
                                userFile.FileName = content.Name;
                                userFile.State = Constants.FileStates.Display;
                                userFile.CreateTime = content.CreateTime;
                                if (content.Type == Constants.DirectoryType.Folder)
                                {
                                    userFile.FileExtension = "folder";
                                }
                                else if (content.Type == Constants.DirectoryType.File)
                                {
                                    userFile.FileExtension = content.Extension;
                                    userFile.FileSize = content.Length;
                                }

                                Add(userFile);
                            }
                        }

                        //触发完成事件
                        if (FolderLoadComplete != null)
                        {
                            FolderLoadComplete(this, new EventArgs());
                        }

                    }
                });
        }
        #endregion

        #region 新建/删除文件/文件夹

        /// <summary>
        /// 新建文件夹
        /// </summary>
        /// <param name="directory"></param>
        /// <param name="folderName"></param>
        public void FileAction(Constants.FileAction fileAction, string directory, string name)
        {
            _fileAction = fileAction;

            if (string.IsNullOrEmpty(_fileFinderUrl))
            {
                _fileFinderUrl = new CustomUri("HttpHandlers/HttpFileManageHandler.ashx").ToString();
            }

            UriBuilder httpHandlerUrlBuilder = new UriBuilder(_fileFinderUrl);
            httpHandlerUrlBuilder.Query = string.Format("{4}path={0}&action={1}&name={2}&param={3}", directory.Replace('\\', '/'), (int)_fileAction, name, AppConfigModel.Instance.FileCustomParams, string.IsNullOrEmpty(httpHandlerUrlBuilder.Query) ? "" : httpHandlerUrlBuilder.Query.Remove(0, 1) + "&");
            HttpWebRequest webRequest = (HttpWebRequest)WebRequest.Create(httpHandlerUrlBuilder.Uri);
            webRequest.Method = "POST";
            webRequest.ContentType = "application/x-www-form-urlencoded";
            webRequest.BeginGetResponse(new AsyncCallback(GetFileActionResponse), webRequest);
        }

        /// <summary>
        /// 获得文件操作的结果
        /// </summary>
        /// <param name="asyncResult"></param>
        private void GetFileActionResponse(IAsyncResult asyncResult)
        {
            WebRequest request = asyncResult.AsyncState as WebRequest;
            WebResponse response = request.EndGetResponse(asyncResult);
            this.UIDispatcher.BeginInvoke(() =>
                {
                    string result = DataDeserializer.Deserialize<string>(response.GetResponseStream()) as string;

                    //获取什么操作返回的结果
                    ///////////////////////////////////
                    string action = response.ResponseUri.Query;
                    int actionNo = 0;
                    int tempb = -1;
                    int tempe = -1;
                    action = action.ToLower();
                    tempb = action.IndexOf("action=");
                    if (tempb != -1)
                    {
                        tempe = action.IndexOf("&", tempb + 7);
                        if (tempe == -1)
                        {
                            tempe = action.Length - 1;
                        }
                        action = action.Substring(tempb + 7, tempe - tempb - 7);
                        actionNo = System.Convert.ToInt32(action);
                    }
                    ///////////////////////////////////////////

                    if (result.ToLower().Equals("true"))
                    {//操作成功
                        if (_directory != null)
                        {
                            GetDirectoryContents(_directory);
                        }

                        if (actionNo == 3 || actionNo == 4)
                        {
                            if (DeleteComplete != null)
                            {
                                DeleteComplete(null, new EventArgs());
                            }
                        }
                    }
                    else
                    {//操作失败

                    }
                });
        }
        #endregion

        /// <summary>
        /// 清空文件集合内容
        /// </summary>
        public new void Clear()
        {
            base.ClearItems();
            _fileNames.Clear();
        }

        /// <summary>
        /// Add a new file to the file collection
        /// </summary>
        /// <param name="item"></param>
        public new void Add(UserFile item)
        {
            item.Directory = this._directory;
            item.UIDispatcher = this.UIDispatcher;
            base.Add(item);
            _fileNames.Add(item.FileName);

            if (FileAddedEvent != null)
                FileAddedEvent(this, null);
        }

        /// <summary>
        /// Removed an existing user file to the collection
        /// </summary>
        /// <param name="item"></param>
        public new void Remove(UserFile item)
        {
            base.Remove(item);
            _fileNames.Remove(item.FileName);

            if (FileRemovedEvent != null)
                FileRemovedEvent(this, null);
        }

        /// <summary>
        /// 开始上传文件
        /// </summary>
        public void UploadFiles()
        {
            lock (this)
            {
                UploadCount = 0;
                foreach (UserFile file in this)
                {
                    if (file.State == Constants.FileStates.PreUpload)
                    {
                        UploadCount++;
                        file.UploadFinished += new EventHandler<EventArgs>(file_UploadFinished);
                        file.Upload();
                    }
                }
            }
        }
        /// <summary>
        /// 判断文件是否全部上传完成
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        public void file_UploadFinished(object sender, EventArgs e)
        {
            UploadCount--;
            UserFile tempUF = (UserFile)sender;
            tempUF.UploadFinished -= new EventHandler<EventArgs>(file_UploadFinished);
            if (UploadCount == 0)
            {
                if (FileUpLoadComplete != null)
                {
                    FileUpLoadComplete(this, new EventArgs());
                }
            }
        }

        /// <summary>
        /// 开始下载文件
        /// </summary>
        public void DownloadFiles()
        {
            lock (this)
            {
                foreach (UserFile file in this)
                {
                    if (file.State == Constants.FileStates.PreDownload)
                    {
                        file.Download();
                    }
                }
            }
        }
        #endregion
    }
}