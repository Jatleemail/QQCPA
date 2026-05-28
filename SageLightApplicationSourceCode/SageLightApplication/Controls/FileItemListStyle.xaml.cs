using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Lib.Definitions;
using System.Windows.Media;
using SageLightApplication.Lib.Helper;

namespace SageLightApplication.Controls
{
    /// <summary>
    /// Description for FileView.
    /// </summary>
    public partial class FileItemListStyle : UserControl
    {
        /// <summary>
        /// Initializes a new instance of the FileView class.
        /// </summary>
        public FileItemListStyle()
        {
            InitializeComponent();
            this.Loaded += new RoutedEventHandler(FileItem_Loaded);
        }

        #region Properties
        private UserFile UserFile
        {
            get
            {
                if (this.DataContext != null)
                    return ((UserFile)this.DataContext);
                else
                    return null;
            }
        }

        #endregion

        #region Methods
        private void FileItem_Loaded(object sender, RoutedEventArgs e)
        {
            UserFile.PropertyChanged += new System.ComponentModel.PropertyChangedEventHandler(FileItem_PropertyChanged);
        }

        private void FileItem_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "State")
            {
                //Show grey text when the upload is finished
                if (this.UserFile.State == Constants.FileStates.Display)
                {
                    FileProgress.Visibility = Visibility.Collapsed;
                }

                //Show error message when the upload failed:
                if (this.UserFile.State == Constants.FileStates.Error)
                {
                    ErrorMessageText.Visibility = Visibility.Visible;

                    if (!string.IsNullOrEmpty(this.UserFile.ErrorMessage))
                        ErrorMessageText.Text = this.UserFile.ErrorMessage;
                }
            }
            else if (e.PropertyName == "Percentage")
            {
                FileProgress.Visibility = Visibility.Visible;

                // if the percentage is decreasing, don't use an animation
                if (UserFile.Percentage < FileProgress.Value)
                    FileProgress.Value = UserFile.Percentage;
                else
                {
                    sbProgressFrame.Value = UserFile.Percentage;
                    sbProgress.Begin();
                }
            }
        }
        #endregion

        private void UserControl_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            //根据宽度决定显示内容
            if (this.ActualWidth < 190)
            {
                if (CreateTimeText.Visibility == Visibility.Visible)
                {
                    CreateTimeText.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                if (CreateTimeText.Visibility == Visibility.Collapsed )
                {
                    CreateTimeText.Visibility = Visibility.Visible;
                }
                if (this.ActualWidth < 260)
                {
                    if (FileSizeText.Visibility == Visibility.Visible)
                    {
                        FileSizeText.Visibility = Visibility.Collapsed;
                    }
                }
                else
                {
                    if (FileSizeText.Visibility == Visibility.Collapsed)
                    {
                        FileSizeText.Visibility = Visibility.Visible;
                    }
                    if (this.ActualWidth < 405)
                    {
                        if (DirectoryText.Visibility == Visibility.Visible)
                        {
                            DirectoryText.Visibility = Visibility.Collapsed;
                        }
                    }
                    else
                    {
                        if (DirectoryText.Visibility == Visibility.Collapsed)
                        {
                            DirectoryText.Visibility = Visibility.Visible;
                        }
                    }
                }
            }
        }
    }
}