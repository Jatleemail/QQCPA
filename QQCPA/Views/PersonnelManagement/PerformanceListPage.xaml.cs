using DevExpress.Xpf.Bars;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using System;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.PersonnelManagement;

public partial class PerformanceListPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public PerformanceListPage()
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

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();
}
