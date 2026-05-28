using System;

/*
 * Copyright Michiel Post
 * http://www.michielpost.nl
 * contact@michielpost.nl
 * */

namespace SageLightApplication.Lib.Helper
{
    /// <summary>
    /// Interface for different kind of file uploaders
    /// </summary>
    public interface IFileUploader
    {
        void StartUpload();        
        void CancelUpload();

        event EventHandler UploadFinished;
    }
}
