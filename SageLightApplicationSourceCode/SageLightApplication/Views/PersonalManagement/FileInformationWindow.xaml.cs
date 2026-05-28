using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Collections.ObjectModel;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Models;
using System.ComponentModel;

namespace SageLightApplication.Views.PersonalManagement
{
    public partial class FileInformationWindow : ChildWindow
    {
        private ObservableCollection<FileInformation> _fileInf = new ObservableCollection<FileInformation>();

        private ObservableCollection<FileInformation> _refileInf = new ObservableCollection<FileInformation>();

        //保存是否确认操作
        private bool _isConfirmChanges = false;

        public ObservableCollection<FileInformation> FileInf
        {
            get { return _fileInf; }
            set { _fileInf = value; }
        }

        public FileInformationWindow()
        {
            InitializeComponent();
            myDataForm.AutoEdit = true;
            myDataForm.AutoCommit = true;
            myDataForm.ItemsSource = _fileInf;
            this.Title = WindowStrings.FileInformationWindow_Title;

        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            if (myDataForm.ValidateItem())
            {
                _isConfirmChanges = true;
                this.DialogResult = true;
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            _isConfirmChanges = false;
            this.DialogResult = false;
        }


        private void ChildWindow_Loaded(object sender, RoutedEventArgs e)
        {
            //备份_fileInf用于数据回滚
            _refileInf.Clear();
            foreach (FileInformation tempFI in _fileInf)
            {
                _refileInf.Add(tempFI.DeepCopy());
            }

        }

        //如果操作没有被确认则取消操作
        private void ChildWindow_Closing(object sender, CancelEventArgs e)
        {
            if (_isConfirmChanges == false)
            {
                List<int> backFileId = new List<int>();
                //FileID有可能在覆盖文件查询时被代码修改，故先备份FileId不还原此属性
                foreach (FileInformation tempFi in FileInf)
                {
                    backFileId.Add(tempFi.FileID);
                }
                FileInf.Clear();
                foreach (FileInformation tempFI in _refileInf)
                {
                    FileInf.Add(tempFI);
                    FileInf[FileInf.Count - 1].FileID = backFileId[FileInf.Count - 1];
                }
            }
        }
    }
}

