using DevExpress.Xpf.Bars;
using QQCPA.Data;
using System;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class LogPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public LogPage()
    {
        InitializeComponent();

        CmbUser.ItemsSource = _db.SysUsers.OrderBy(u => u.Name).ToList();
        CmbUser.DisplayMember = "Name";
        CmbUser.ValueMember = "UserId";

        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.SysUserLogs
            .OrderByDescending(l => l.CreateTime)
            .Take(500)
            .ToList();
    }

    private void BtnSearch_ItemClick(object sender, ItemClickEventArgs e)
    {
        var query = _db.SysUserLogs.AsQueryable();

        if (CmbUser.EditValue != null && CmbUser.EditValue is int userId)
            query = query.Where(l => l.UserId == userId);

        if (!string.IsNullOrWhiteSpace(TxtWorkType.Text))
            query = query.Where(l => l.WorkType != null && l.WorkType.Contains(TxtWorkType.Text));

        if (DtFrom.DateTime != DateTime.MinValue)
            query = query.Where(l => l.CreateTime >= DtFrom.DateTime);

        if (DtTo.DateTime != DateTime.MinValue)
            query = query.Where(l => l.CreateTime <= DtTo.DateTime.AddDays(1));

        gridControl.ItemsSource = query
            .OrderByDescending(l => l.CreateTime)
            .Take(500)
            .ToList();
    }

    private void BtnClear_ItemClick(object sender, ItemClickEventArgs e)
    {
        CmbUser.EditValue = null;
        TxtWorkType.Text = "";
        DtFrom.EditValue = null;
        DtTo.EditValue = null;
        LoadData();
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();
}
