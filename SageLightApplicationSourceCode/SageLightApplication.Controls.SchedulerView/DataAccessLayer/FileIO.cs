using System;
using System.Net;
using System.Windows;
using System.IO;

namespace SageLightApplication.Controls.SchedulerView.DataAccessLayer
{
    public class FileIO
    {
        #region Variables
        private Stream fileStream;
        private int ChunkSize = 4194304;
        private long dataLength;
        private long dataSent;
        private byte[] UploadBuffer = null;
        private string AppointmentProfile = "";
        #endregion

        #region Event Variables
        public event EventHandler Downloaded;
        public event EventHandler Uploaded;
        #endregion

        #region Constructor
        public FileIO(string AppointmentProfile)
        {
            this.AppointmentProfile = AppointmentProfile;
        }
        #endregion

        #region Methods
        #region DownloadFile
        public void DownloadFile()
        {
            WebClient wc = new WebClient();
            wc.DownloadStringAsync(new Uri(AppointmentProfile + "AppointmentOptions.xml", UriKind.RelativeOrAbsolute));
            wc.DownloadStringCompleted += (sender, e) =>
            {
                if (Downloaded != null)
                    Downloaded(e.Result.ToString(), null);
            };
        }
        #endregion

        #region StartUpload
        public void StartUpload(byte[] buffer)
        {
            UploadBuffer = buffer;
            fileStream = new MemoryStream(UploadBuffer);
            dataLength = fileStream.Length;

            long dataToSend = dataLength - dataSent;
            bool isLastChunk = dataToSend <= ChunkSize;
            bool isFirstChunk = dataSent == 0;

            Uri appHost = Application.Current.Host.Source;
            string baseUri = appHost.AbsoluteUri.Substring(0, appHost.AbsoluteUri.IndexOf("/ClientBin"));

            UriBuilder ub = new UriBuilder(string.Format("{0}/HttpHandlers/HttpAppointmentHandler.ashx", baseUri));
            ub.Query = string.Format("{4}file={0}&offset={1}&last={2}&first={3}", AppointmentProfile + "AppointmentOptions.xml", dataSent, isLastChunk, isFirstChunk, string.IsNullOrEmpty(ub.Query) ? "" : ub.Query.Remove(0, 1) + "&");

            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ub.Uri);
            req.Method = "POST";
            req.BeginGetRequestStream(new AsyncCallback(WriteToStreamCallback), req);
        }
        #endregion

        #region WriteToStreamCallback
        private void WriteToStreamCallback(IAsyncResult asynchronousResult)
        {
            HttpWebRequest webRequest = (HttpWebRequest)asynchronousResult.AsyncState;
            Stream requestStream = webRequest.EndGetRequestStream(asynchronousResult);

            byte[] buffer = new Byte[4096];
            int bytesRead = 0;
            int tempTotal = 0;

            fileStream.Position = dataSent;

            while ((bytesRead = fileStream.Read(buffer, 0, buffer.Length)) != 0 && tempTotal + bytesRead < ChunkSize)
            {
                requestStream.Write(buffer, 0, bytesRead);
                requestStream.Flush();

                dataSent += bytesRead;
                tempTotal += bytesRead;
            }

            requestStream.Close();
            webRequest.BeginGetResponse(new AsyncCallback(ReadHttpResponseCallback), webRequest);
        }
        #endregion

        #region ReadHttpResponseCallback
        private void ReadHttpResponseCallback(IAsyncResult asynchronousResult)
        {
            try
            {
                HttpWebRequest webRequest = (HttpWebRequest)asynchronousResult.AsyncState;
                HttpWebResponse webResponse = (HttpWebResponse)webRequest.EndGetResponse(asynchronousResult);
                StreamReader reader = new StreamReader(webResponse.GetResponseStream());

                string responsestring = reader.ReadToEnd();
                reader.Close();
            }
            catch (Exception)
            {
            }

            if (dataSent < dataLength)
                StartUpload(UploadBuffer);
            else
            {
                fileStream.Close();
                fileStream.Dispose();

                UploadBuffer = null;
                dataSent = 0;
                dataLength = 0;
                fileStream = null;

                if (Uploaded != null)
                    Uploaded(this, null);
            }
        }
        #endregion
        #endregion
    }
}
