using System;
using System.Net;
using System.IO;
using SageLightApplication.Lib.Definitions;
using mpost.SilverlightFramework;

namespace SageLightApplication.Lib.Helper
{
    public class HttpFileDownloader : IFileDownloader
    {
        private UserFile _file;
        private string _tempExtension = "_temp";
        private long _dataLength;
        private long _dataReceived;
        private bool _firstChunk;
        private string DownloadUrl;

        public HttpFileDownloader(UserFile file)
        {
            _file = file;
            _dataLength = (long)_file.FileSize;
            _dataReceived = 0;
            _firstChunk = true;
            DownloadUrl = new CustomUri("HttpHandlers/HttpFileDownloadHandler.ashx").ToString();
        }

        #region IFileDownloader Members
        public void StartDownload()
        {
            UriBuilder httpHandlerUrlBuilder = new UriBuilder(DownloadUrl);
            httpHandlerUrlBuilder.Query = string.Format("{4}file={0}&offset={1}&directory={2}&param={3}",
                                                        _file.FileName, _dataReceived, _file.Directory, AppConfigModel.Instance.FileCustomParams, string.IsNullOrEmpty(httpHandlerUrlBuilder.Query) ? "" : httpHandlerUrlBuilder.Query.Remove(0, 1) + "&");
            HttpWebRequest webRequest = (HttpWebRequest)WebRequest.Create(httpHandlerUrlBuilder.Uri);
            webRequest.Method = "GET";
            webRequest.BeginGetResponse(new AsyncCallback(ReadHttpResponseCallback), webRequest);
        }

        public void CancelDownload()
        {
            //throw new NotImplementedException();
        }

        public event EventHandler DownloadFinished;
        public event EventHandler DownloadError;
        #endregion

        private void ReadHttpResponseCallback(IAsyncResult asynchronousResult)
        {
            try
            {
                // State of request is asynchronous.
                HttpWebRequest webRequest = (HttpWebRequest)asynchronousResult.AsyncState;
                HttpWebResponse webResponse = (HttpWebResponse)webRequest.EndGetResponse(asynchronousResult);
                
                string tempFileName = _file.FileName + _tempExtension;
                string fullFileName = string.Empty;
                if (_file.DownloadSafeFileName != null)
                {
                    //如果有路径则存在文件中
                    fullFileName = _file.DownloadSafeFileName;
                    //var localDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    //fullFileName = localDirectory + "/" + _file.FileName;
                    if (_firstChunk)
                    {
                        //Delete target file
                        //if (File.Exists(fullFileName))

                        //    File.Delete(fullFileName);

                        _firstChunk = false;
                    }

                    SaveFile(webResponse.GetResponseStream(), _file.DownloadSafeFileStream);
                    _file.DownloadSafeFileStream.Flush();
                   
                }
                else
                {
                    //没路径存在内存中
                    if (_firstChunk)
                    {
                        //Delete target Stream
                        _file.DownloadFileStream = new byte[webResponse.GetResponseStream().Length];

                        _firstChunk = false;
                    }

                    SaveMemory(webResponse.GetResponseStream(), _file.DownloadFileStream);
                       
                }

                if (_dataReceived < _dataLength)
                {
                    //Not finished yet, continue uploading
                    if (_file.State != Constants.FileStates.Error)
                        StartDownload();
                }
                else
                {
                    //Finished event
                    _file.UIDispatcher.BeginInvoke(delegate()
                    {
                        if (DownloadFinished != null)
                            DownloadFinished(this, null);
                    });
                }
            }
            catch (WebException e)
            {
                _file.UIDispatcher.BeginInvoke(delegate()
                {
                    if (DownloadError != null)
                        DownloadError(this, null);
                });
            }
        }

        private void SaveMemory(Stream stream, byte[] ms)
        {
            byte[] buffer = new byte[4096];
            int bytesRead = 0;

            while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) != 0
                && _file.State == Constants.FileStates.Downloading)
            {
                for (int i = 0; i < bytesRead; i++)
                {
                    ms[_dataReceived + i] = buffer[i];
                }
                _dataReceived += bytesRead;
                //Notify progress change of data received
                _file.UIDispatcher.BeginInvoke(delegate()
                {
                    OnDownloadProgressChanged();
                });
            }

            stream.Close();
        }

        private void SaveFile(Stream stream, Stream fs)
        {
            byte[] buffer = new byte[4096];
            int bytesRead = 0;

            while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) != 0
                && _file.State == Constants.FileStates.Downloading)
            {
                fs.Write(buffer, 0, bytesRead);
                _dataReceived += bytesRead;
                //Notify progress change of data received
                _file.UIDispatcher.BeginInvoke(delegate()
                {
                    OnDownloadProgressChanged();
                });
            }

            stream.Close();
        }

        private void OnDownloadProgressChanged()
        {
            _file.BytesUploaded = _dataReceived;
        }
    }
}
