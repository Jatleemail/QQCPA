using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.PersonalManagement;

public partial class FileInformationWindow : DXWindow
{
    private readonly FileManagement? _file;
    public FileInformationWindow(int fileId) { InitializeComponent(); var db = new SageLightDbContext(); _file = db.FileManagements.FirstOrDefault(f => f.FileId == fileId); if (_file != null) { TxtFileName.Text = $"文件: {_file.Name}"; TxtFileSize.Text = $"大小: {_file.FileSize} bytes"; TxtUploadTime.Text = $"创建时间: {_file.CreateTime}"; } }
    private void BtnDownload_Click(object s, RoutedEventArgs e) => MessageBox.Show("下载功能开发中", "提示");
    private void BtnClose_Click(object s, RoutedEventArgs e) => Close();
}
