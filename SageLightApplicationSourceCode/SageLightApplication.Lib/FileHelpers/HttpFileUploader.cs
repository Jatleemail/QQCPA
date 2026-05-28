using System;
using System.IO;
using System.Net;
using mpost.SilverlightFramework;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Lib.Helper
{
    public class HttpFileUploader : IFileUploader
    {
        private UserFile _file;
        private long _dataLength;
        private long _dataSent;       
        private string UploadUrl; 

        public HttpFileUploader(UserFile file)
        {
            _file = file;
            _dataLength = _file.FileStream.Length;
            _dataSent = 0;
            UploadUrl = new CustomUri("HttpHandlers/HttpFileUploadHandler.ashx").ToString();
        }
               
        #region IFileUploader Members
        public void StartUpload()
        {
            long dataToSend = _dataLength - _dataSent;
            bool isLastChunk = true;
            if (AppConfigModel.Instance.FileChunkSize != 0)
            {
                isLastChunk = dataToSend <= AppConfigModel.Instance.FileChunkSize;
            }
            bool isFirstChunk = _dataSent == 0;

            UriBuilder httpHandlerUrlBuilder = new UriBuilder(UploadUrl);
            httpHandlerUrlBuilder.Query = string.Format("{6}file={0}&offset={1}&last={2}&first={3}&param={4}&directory={5}", _file.UpLoadFileName, _dataSent, isLastChunk, isFirstChunk, AppConfigModel.Instance.FileCustomParams,_file.Directory, string.IsNullOrEmpty(httpHandlerUrlBuilder.Query) ? "" : httpHandlerUrlBuilder.Query.Remove(0, 1) + "&");

            HttpWebRequest webRequest = (HttpWebRequest)WebRequest.Create(httpHandlerUrlBuilder.Uri);
            webRequest.Method = "POST";
            webRequest.BeginGetRequestStream(new AsyncCallback(WriteToStreamCallback), webRequest);
        }

        /// <summary>
        /// Cancel the file upload
        /// </summary>
        public void CancelUpload()
        {
            //Not implemented yet...
        }

        public event EventHandler UploadFinished;
        #endregion       

        private void WriteToStreamCallback(IAsyncResult asynchronousResult)
        {
            HttpWebRequest webRequest = (HttpWebRequest)asynchronousResult.AsyncState;
            Stream requestStream = webRequest.EndGetRequestStream(asynchronousResult);

            byte[] buffer = new Byte[4096];
            int bytesRead = 0;
            int tempTotal = 0;

            //Set the start position
            _file.FileStream.Position = _dataSent;

            long chunkSize = AppConfigModel.Instance.FileChunkSize;
            if (chunkSize == 0)
            {
                chunkSize = 4194304;
            }
            //Read the next chunk
            while ((bytesRead = _file.FileStream.Read(buffer, 0, buffer.Length)) != 0 
                && tempTotal + bytesRead <= chunkSize
                && _file.State == Constants.FileStates.Uploading)
            {
                requestStream.Write(buffer, 0, bytesRead);
                requestStream.Flush();
                _dataSent += bytesRead;
                tempTotal += bytesRead;
                //Notify progress change of data sent
                _file.UIDispatcher.BeginInvoke(delegate()
                {
                    OnUploadProgressChanged();
                });
            }

            requestStream.Close();
            //Get the response from the HttpHandler
            webRequest.BeginGetResponse(new AsyncCallback(ReadHttpResponseCallback), webRequest);
        }

        private void ReadHttpResponseCallback(IAsyncResult asynchronousResult)
        {    
            //Check if the response is OK
            try
            {
                HttpWebRequest webRequest = (HttpWebRequest)asynchronousResult.AsyncState;
                HttpWebResponse webResponse = (HttpWebResponse)webRequest.EndGetResponse(asynchronousResult);
                StreamReader reader = new StreamReader(webResponse.GetResponseStream());

                string responsestring = reader.ReadToEnd();
                reader.Close();

                if (_dataSent < _dataLength)
                {
                    //Not finished yet, continue uploading
                    if (_file.State != Constants.FileStates.Error)
                        StartUpload();
                }
                else
                {
                    _file.FileStream.Close();
                    _file.FileStream.Dispose();

                    //Finished event
                    _file.UIDispatcher.BeginInvoke(delegate()
                    {
                        if (UploadFinished != null)
                            UploadFinished(this, null);
                    });
                }

            }
            catch
            {
                _file.FileStream.Close();
                _file.FileStream.Dispose();

                _file.UIDispatcher.BeginInvoke(delegate()
               {
                   _file.State = Constants.FileStates.Error;
               });
            }          

        }

        private void OnUploadProgressChanged()
        {
            _file.BytesUploaded = _dataSent;
        }
    }
}
