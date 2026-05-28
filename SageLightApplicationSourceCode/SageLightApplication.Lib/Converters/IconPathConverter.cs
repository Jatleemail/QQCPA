using SageLightApplication.Lib.Definitions;
using System.Windows.Data;

namespace SageLightApplication.Lib.Converters
{
    public class IconPathConverter : IValueConverter
    {
        static string iconRootPath = "/Assets/Resources/Icons/";
        static string fileIconPath = iconRootPath + "FileIcon/";
        static string actionIconPath = iconRootPath + "ActionIcon/";
        static string menuIconPath = iconRootPath + "MenuIcon/";

        /// <summary>
        /// 获得文件图标资源
        /// </summary>
        /// <param name="fileExtension"></param>
        /// <returns></returns>
        public static string GetFileIconSource(string fileExtension)
        {
            string path = fileIconPath;
            switch (fileExtension)
            {
                case "folder": path += "folder.png";
                    break;
                //Office icon
                case "doc": path += "docx.png";
                    break;
                case "docx": path += "docx.png";
                    break;
                case "xls": path += "xlsx.png";
                    break;
                case "xlsx": path += "xlsx.png";
                    break;
                case "ppt": path += "pptx.png";
                    break;
                case "pptx": path += "pptx.png";
                    break;
                case "mdb": path += "accdb.png";
                    break;
                case "mdbx": path += "accdb.png";
                    break;
                case "pub": path += "pub.png";
                    break;
                case "vsd": path += "vsd.png";
                    break;
                case "pst": path += "pst.png";
                    break;
                case "eml": path += "eml.png";
                    break;
                //Video icon
                case "avi": path += "avi.png";
                    break;
                case "mov": path += "mov.png";
                    break;
                case "mpeg": path += "mpeg.png";
                    break;
                case "wmv": path += "wmv.png";
                    break;
                //Audio icon
                case "midi": path += "midi.png";
                    break;                
                case "mp3": path += "mp3.png";
                    break;                
                case "wav": path += "wav.png";
                    break;
                case "wma": path += "wma.png";
                    break;                
                //Image icon
                case "bmp": path += "bmp.png";
                    break;
                case "gif": path += "gif.png";
                    break;
                case "jpeg": path += "jpeg.png";
                    break;
                case "jpg": path += "jpeg.png";
                    break;
                case "png": path += "png.png";
                    break;
                case "psd": path += "psd.png";
                    break;
                case "tiff": path += "tiff.png";
                    break;
                //Other icon
                case "fla": path += "fla.png";
                    break;
                case "swf": path += "fla.png";
                    break;
                case "html": path += "html.png";
                    break;
                case "htm": path += "html.png";
                    break;
                case "pdf": path += "pdf.png";
                    break;
                case "rar": path += "rar.png";
                    break;
                case "zip": path += "zip.png";
                    break;
                case "text": path += "text.png";
                    break;
                default: path += "file.png";
                    break;
            }

            return path;
        }

        /// <summary>
        /// 获得文件状态图标资源
        /// </summary>
        /// <param name="fileState"></param>
        /// <returns></returns>
        public static string GetFileStateIconSource(Constants.FileStates fileState)
        {
            string path = actionIconPath;
            switch (fileState)
            {
                case Constants.FileStates.Display: path += "success.png";
                    break;
                case Constants.FileStates.PreUpload: path += "upload.png";
                    break;
                case Constants.FileStates.Uploading: path += "upload.png";
                    break;
                case Constants.FileStates.PreDownload: path += "download.png";
                    break;
                case Constants.FileStates.Downloading: path += "download.png";
                    break;
                case Constants.FileStates.PreDelete: path += "delete.png";
                    break;
                case Constants.FileStates.Deleting: path += "delete.png";
                    break;
                case Constants.FileStates.Error: path += "alert.png";
                    break;
                default: path += "alert.png";
                    break;
            }
            return path;
        }

        /// <summary>
        /// 获得系统菜单图标资源
        /// </summary>
        /// <param name="iconName"></param>
        /// <returns></returns>
        public static string GetMenuIconSource(string iconName)
        {
            return menuIconPath + iconName;
        }

        #region Implement IValueConverter interface
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if(value == null) 
                return value;            
            else
                return actionIconPath + value.ToString();
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            throw new System.NotImplementedException();
        }
        #endregion
    }
}
