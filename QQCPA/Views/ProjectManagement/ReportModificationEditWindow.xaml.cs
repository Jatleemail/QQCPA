using DevExpress.Xpf.Core;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Windows;

namespace QQCPA.Views.ProjectManagement;

/// <summary>新增/编辑报告修改记录（Proj_SignReport）。
/// 新建保存后确保“历史文件/报告修改 # {SignReportID}”目录存在并发送类型3群聊通知；
/// 目录/通知失败不回滚已保存的记录，只提示。</summary>
public partial class ReportModificationEditWindow : DXWindow
{
    private readonly ProjReportInfo _report;
    private readonly ProjSignReport? _existing;
    private readonly ReportModificationService _service = new();

    public ReportModificationEditWindow(ProjReportInfo report, ProjSignReport? existing = null)
    {
        InitializeComponent();
        _report = report;
        _existing = existing;

        if (existing != null)
        {
            Title = "编辑报告修改记录";
            TxtTitle.Text = existing.Title ?? "";
            DatSignTime.EditValue = existing.SignTime ?? DateTime.Now;
            TxtOpinion.Text = existing.Opinion ?? "";
            ChkReceive.IsChecked = existing.IsReceiveReport == true;
        }
        else
        {
            Title = "新增报告修改记录";
            DatSignTime.EditValue = DateTime.Now;
        }
    }

    private async void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var title = TxtTitle.Text?.Trim() ?? "";
        if (title.Length == 0)
        {
            MessageBox.Show("修改原因不能为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var signTime = DatSignTime.EditValue as DateTime?;

        try
        {
            if (_existing == null)
            {
                // 先保存记录（校验/数据库错误在这里抛出），再单独尝试目录/通知。
                var sign = _service.Create(_report, title, signTime, TxtOpinion.Text,
                    ChkReceive.IsChecked == true);
                try
                {
                    await _service.EnsureFolderAsync(_report, sign);
                }
                catch (Exception folderEx)
                {
                    MessageBox.Show(
                        $"修改记录已保存，但修改文件夹/群聊通知创建失败：{folderEx.Message}\n\n可在项目文件管理中手动打开或稍后重试。",
                        "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else
            {
                _service.Update(_existing.SignReportId, title, signTime, TxtOpinion.Text,
                    ChkReceive.IsChecked == true);
            }

            DialogResult = true;
            Close();
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show(ex.Message, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"保存修改记录失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
