using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class ReportInfoControl : UserControl
{
    private readonly SageLightDbContext _db = new();
    private int _projectId;

    public ReportInfoControl() => InitializeComponent();

    public ReportInfoControl(int projectId)
    {
        InitializeComponent();
        _projectId = projectId;
        LoadData();
    }

    private void LoadData() =>
        gridControl.ItemsSource = _db.ProjReportInfos
            .Where(r => r.ProjectId == _projectId)
            .OrderByDescending(r => r.CreateTime)
            .ToList();

    private void BtnAdd_Click(object s, ItemClickEventArgs e)
    {
        var w = new ReportEditWindow(_projectId);
        if (w.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as ProjReportInfo;
        if (sel != null)
        {
            var r = _db.ProjReportInfos.Find(sel.ReportId);
            if (r != null)
            {
                var w = new ReportEditWindow(_projectId, r);
                if (w.ShowDialog() == true) LoadData();
            }
        }
    }

    private void BtnDelete_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as ProjReportInfo;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除 {sel.SunReportNumber}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            _db.ProjReportInfos.Remove(sel);
            _db.SaveChanges();
            LoadData();
        }
    }

    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();

    private void BtnHistory_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as ProjReportInfo;
        if (sel != null)
            new ReportHistoryWindow(sel.ReportId).ShowDialog();
    }
}
