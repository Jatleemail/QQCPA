using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class LogPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private Dictionary<int, string> _userMap = new();

    public LogPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        if (!UserLogAccess.CanView)
        {
            gridControl.Visibility = Visibility.Collapsed;
            DataCountText.Text = "无权限查看用户日志";
            return;
        }

        _userMap = _db.SysUsers.AsNoTracking().ToDictionary(u => u.UserId, u => u.Name);

        var users = new List<SysUser> { new SysUser { UserId = 0, Name = "<全部用户>" } };
        users.AddRange(_db.SysUsers.AsNoTracking().OrderBy(u => u.Name).ToList());
        CmbUser.ItemsSource = users;
        CmbUser.EditValue = 0;

        DtFrom.EditValue = DateTime.Today.AddDays(-30);
        DtTo.EditValue = DateTime.Today;

        LoadData();
    }

    private void LoadData()
    {
        if (!UserLogAccess.CanView) return;

        var q = _db.SysUserLogs.AsNoTracking().AsQueryable();

        if (CmbUser.EditValue is int uid && uid != 0)
            q = q.Where(l => l.UserId == uid);

        var wt = TxtWorkType.Text?.Trim();
        if (!string.IsNullOrEmpty(wt))
            q = q.Where(l => l.WorkType != null && l.WorkType.Contains(wt));

        var kw = TxtKeyword.Text?.Trim();
        if (!string.IsNullOrEmpty(kw))
            q = q.Where(l => l.WorkContent != null && l.WorkContent.Contains(kw));

        if (DtFrom.EditValue is DateTime from)
            q = q.Where(l => l.CreateTime >= from);

        if (DtTo.EditValue is DateTime to)
            q = q.Where(l => l.CreateTime <= to.AddDays(1));

        var logs = q.OrderByDescending(l => l.CreateTime).Take(2000).ToList();
        var list = logs.Select(l => new LogViewModel
        {
            UserLogId = l.UserLogId,
            UserId = l.UserId,
            UserName = _userMap.TryGetValue(l.UserId, out var n) ? n : l.UserId.ToString(),
            WorkType = l.WorkType,
            WorkContent = l.WorkContent,
            BeginTime = l.BeginTime,
            EndTime = l.EndTime,
            CreateTime = l.CreateTime
        }).ToList();

        gridControl.ItemsSource = list;
        DataCountText.Text = $"共 {list.Count} 条日志 (最多 2000 条)";
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e) => LoadData();

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        CmbUser.EditValue = 0;
        TxtWorkType.Text = string.Empty;
        TxtKeyword.Text = string.Empty;
        DtFrom.EditValue = DateTime.Today.AddDays(-30);
        DtTo.EditValue = DateTime.Today;
        LoadData();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadData();

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        if (!UserLogAccess.CanView) return;

        string? path = null;
        var exported = GridExportHelper.ExportWithFieldSelection(
            (TableView)gridControl.View,
            "选择导出字段",
            () =>
            {
                var dlg = new SaveFileDialog
                {
                    Filter = "Excel 文件 (*.xlsx)|*.xlsx",
                    FileName = $"系统日志_{DateTime.Now:yyyyMMddHHmmss}.xlsx"
                };
                if (dlg.ShowDialog() != true) return null;
                path = dlg.FileName;
                return path;
            });
        if (!exported) return;

        MessageBox.Show($"已导出到\n{path}", "导出成功");
    }

    public sealed class LogViewModel
    {
        public int UserLogId { get; set; }
        public int UserId { get; set; }
        public string UserName { get; set; }
        public string WorkType { get; set; }
        public string WorkContent { get; set; }
        public DateTime? BeginTime { get; set; }
        public DateTime? EndTime { get; set; }
        public DateTime? CreateTime { get; set; }
    }
}
