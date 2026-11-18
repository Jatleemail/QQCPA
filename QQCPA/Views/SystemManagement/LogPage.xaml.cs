using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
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

        CmbWorkType.DisplayMember = "Text";
        CmbWorkType.ValueMember = "Value";
        CmbWorkType.ItemsSource = new[]
        {
            new ComboOption { Value = "", Text = "全部" },
            new ComboOption { Value = "登录", Text = "登录" },
            new ComboOption { Value = "退出", Text = "退出" },
            new ComboOption { Value = "新增", Text = "新增" },
            new ComboOption { Value = "修改", Text = "修改" },
            new ComboOption { Value = "删除", Text = "删除" }
        };
        CmbWorkType.EditValue = "";

        CmbModule.DisplayMember = "Text";
        CmbModule.ValueMember = "Value";
        var modules = _db.SysUserLogs.AsNoTracking()
            .Where(l => l.ModuleName != null && l.ModuleName != "")
            .Select(l => l.ModuleName).Distinct().OrderBy(m => m).ToList();
        CmbModule.ItemsSource = new[] { new ComboOption { Value = "", Text = "全部模块" } }
            .Concat(modules.Select(m => new ComboOption { Value = m, Text = m })).ToList();
        CmbModule.EditValue = "";

        DtFrom.EditValue = DateTime.Today.AddDays(-30);
        DtTo.EditValue = DateTime.Today;

        LoadData();
    }

    private void LoadData()
    {
        if (!UserLogAccess.CanView) return;

        var filter = new UserLogFilter
        {
            UserId = CmbUser.EditValue is int uid && uid != 0 ? uid : null,
            WorkType = CmbWorkType.EditValue as string,
            ModuleName = CmbModule.EditValue as string,
            Keyword = TxtKeyword.Text,
            From = DtFrom.EditValue as DateTime?,
            To = DtTo.EditValue as DateTime?
        };
        var list = UserLogQueryService.Load(_db, filter)
            .Select(l => new LogViewModel
            {
                UserLogId = l.UserLogId,
                UserId = l.UserId,
                UserName = _userMap.TryGetValue(l.UserId, out var n) ? n : "#" + l.UserId,
                ModuleName = UserLogQueryService.NormalizeModuleName(l.ModuleName, l.WorkType) ?? "",
                WorkType = UserLogQueryService.NormalizeWorkType(l.WorkType) ?? "",
                WorkContent = l.WorkContent,
                CreateTime = l.CreateTime
            }).ToList();

        gridControl.ItemsSource = list;
        DataCountText.Text = $"共 {list.Count} 条（最多 2000 条）";
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e) => LoadData();

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        CmbUser.EditValue = 0;
        CmbWorkType.EditValue = "";
        CmbModule.EditValue = "";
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
                    FileName = $"用户日志_{DateTime.Now:yyyyMMddHHmmss}.xlsx"
                };
                if (dlg.ShowDialog() != true) return null;
                path = dlg.FileName;
                return path;
            });
        if (!exported) return;

        MessageBox.Show($"已导出到\n{path}", "导出成功");
    }

    private sealed class ComboOption
    {
        public string Value { get; set; }
        public string Text { get; set; }
    }

    public sealed class LogViewModel
    {
        public int UserLogId { get; set; }
        public int UserId { get; set; }
        public string UserName { get; set; }
        public string ModuleName { get; set; }
        public string WorkType { get; set; }
        public string WorkContent { get; set; }
        public DateTime? CreateTime { get; set; }
    }
}
