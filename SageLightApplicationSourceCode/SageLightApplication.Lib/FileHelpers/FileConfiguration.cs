using System.Collections.Generic;

namespace SageLightApplication.Lib.Helper
{
    public class FileConfiguration
    {
        public static string CustomParams { get; set; }
        public static string FileFilter { get; set; }
        public static string UploadHandlerName { get; set; }
        public static int MaxUploads { get; set; }
        public static int MaxFileSize { get; set; }
        public static long ChunkSize { get; set; }
        public static long WcfChunkSize { get; set; }
        private int _testInt;
        private long _testLong;
        private const string CustomParamsParam = "CustomParams";
        private const string MaxUploadsParam = "MaxUploads";
        private const string MaxFileSizeKBParam = "MaxFileSizeKB";
        private const string ChunkSizeParam = "ChunkSize";
        private const string FileFilterParam = "FileFilter";
        private const string UploadHandlerNameParam = "UploadHandlerName";

        /// <summary>
        /// Load configuration first from initParams, then from .Config file
        /// </summary>
        /// <param name="initParams"></param>
        public FileConfiguration(IDictionary<string, string> initParams)
        {
            //Defaults:
            MaxUploads = 1;
            ChunkSize = 1024 * 4096;
            WcfChunkSize = 16 * 1024;
            MaxFileSize = int.MaxValue;

            //Load settings from Init Params (if available)
            LoadFromInitParams(initParams);
        }

        /// <summary>
        ///  Load settings from Init Params (if available)
        /// </summary>
        /// <param name="initParams"></param>
        private void LoadFromInitParams(IDictionary<string, string> initParams)
        {
            //Load Custom Config String
            if (initParams.ContainsKey(CustomParamsParam) && !string.IsNullOrEmpty(initParams[CustomParamsParam]))
                CustomParams = initParams[CustomParamsParam];

            if (initParams.ContainsKey(MaxUploadsParam) && !string.IsNullOrEmpty(initParams[MaxUploadsParam]))
            {
                if (int.TryParse(initParams[MaxUploadsParam], out _testInt))
                    MaxUploads = int.Parse(initParams[MaxUploadsParam]);
            }

            if (initParams.ContainsKey(MaxFileSizeKBParam) && !string.IsNullOrEmpty(initParams[MaxFileSizeKBParam]))
            {
                if (int.TryParse(initParams[MaxFileSizeKBParam], out _testInt))
                    MaxFileSize = int.Parse(initParams[MaxFileSizeKBParam]) * 1024;
            }

            if (initParams.ContainsKey(ChunkSizeParam) && !string.IsNullOrEmpty(initParams[ChunkSizeParam]))
            {
                if (long.TryParse(initParams[ChunkSizeParam], out _testLong))
                {
                    //Minimum Chunksize is 4096 bytes
                    if(_testLong >= 4096)
                        ChunkSize = int.Parse(initParams[ChunkSizeParam]);
                }
            }

            if (initParams.ContainsKey(FileFilterParam) && !string.IsNullOrEmpty(initParams[FileFilterParam]))
                FileFilter = initParams[FileFilterParam];

            if (initParams.ContainsKey(UploadHandlerNameParam) && !string.IsNullOrEmpty(initParams[UploadHandlerNameParam]))
                UploadHandlerName = initParams[UploadHandlerNameParam];
        }
    }
}
