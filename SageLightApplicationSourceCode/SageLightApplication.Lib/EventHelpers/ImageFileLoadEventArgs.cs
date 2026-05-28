using System;
using SageLightApplication.Lib.Definitions;
using System.Windows.Media;

namespace SageLightApplication.Lib.Helper
{ 
        /// <summary>
        /// 读取图片事件
        /// </summary>
        public class ImageFileLoadEventArgs : EventArgs
        {
            private ImageSource _image;

            public ImageSource Image
            {
                get { return _image; }
                set { _image = value; }
            }

            public ImageFileLoadEventArgs(ImageSource imageSource)
            {
                _image = imageSource;
            }
        }
    }

