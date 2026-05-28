using DevExpress.Xpf.Bars;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonnelManagement;

public partial class ReportListPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public ReportListPage()
    {
        InitializeComponent();

        CmbUser.ItemsSource = _db.SysUsers.OrderBy(u => u.Name).ToList();
        CmbUser.DisplayMember = "Name";
        CmbUser.ValueMember = "UserId";

        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.PersDailyReports
            .Include(r => r.User)
            .OrderByDescending(r => r.ReportDate)
            .ToList();
    }

    private void BtnSearch_ItemClick(object sender, ItemClickEventArgs e)
    {
        var query = _db.PersDailyReports.Include(r => r.User).AsQueryable();

        if (CmbUser.EditValue != null && CmbUser.EditValue is int userId)
            query = query.Where(r => r.UserId == userId);

        if (DtFrom.DateTime != DateTime.MinValue)
            query = query.Where(r => r.ReportDate >= DateOnly.FromDateTime(DtFrom.DateTime));

        if (DtTo.DateTime != DateTime.MinValue)
            query = query.Where(r => r.ReportDate <= DateOnly.FromDateTime(DtTo.DateTime));

        gridControl.ItemsSource = query.OrderByDescending(r => r.ReportDate).ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var report = new PersDailyReport
        {
            ReportContent = "新日报内容",
            ReportDate = DateOnly.FromDateTime(DateTime.Now),
            ReportType = "日报",
            CreateDateTime = DateTime.Now
        };
        _db.PersDailyReports.Add(report);
        _db.SaveChanges();
        LoadData();
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var report = gridControl.GetFocusedRow() as PersDailyReport;
        if (report == null) return;

        var entity = _db.PersDailyReports.Find(report.DailyReportId);
        if (entity != null)
        {
            var newContent = Microsoft.VisualBasic.Interaction.InputBox(
                "编辑报告内容:", "编辑日报", entity.ReportContent ?? "");
            if (!string.IsNullOrWhiteSpace(newContent))
            {
                entity.ReportContent = newContent;
                _db.SaveChanges();
                LoadData();
            }
        }
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var report = gridControl.GetFocusedRow() as PersDailyReport;
        if (report == null) return;

        if (MessageBox.Show($"确认删除日报?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var entity = _db.PersDailyReports.Find(report.DailyReportId);
            if (entity != null)
            {
                _db.PersDailyReports.Remove(entity);
                _db.SaveChanges();
                LoadData();
            }
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();
}
