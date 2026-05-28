using System;

namespace SageLightApplication.Lib.Helper
{
        public interface IFileDownloader
        {
            void StartDownload();
            void CancelDownload();

            event EventHandler DownloadFinished;
            event EventHandler DownloadError;
        }
}
