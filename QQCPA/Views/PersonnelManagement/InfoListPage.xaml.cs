using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonnelManagement;

public partial class InfoListPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public InfoListPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.SysInformations
            .OrderByDescending(i => i.CreateTime)
            .ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var win = new InfoListEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var info = gridControl.GetFocusedRow() as SysInformation;
        if (info == null) return;
        var win = new InfoListEditWindow(info);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var info = gridControl.GetFocusedRow() as SysInformation;
        if (info == null) return;

        if (MessageBox.Show($"确认删除通知 \"{info.Title}\"?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var entity = _db.SysInformations.Find(info.InformationId);
            if (entity != null)
            {
                _db.SysInformations.Remove(entity);
                _db.SaveChanges();
                LoadData();
            }
        }
    }

    private void BtnViewDetail_ItemClick(object sender, ItemClickEventArgs e)
    {
        var info = gridControl.GetFocusedRow() as SysInformation;
        if (info == null) return;

        var detailPage = new InformationInfoPage(info.InformationId);
        new Window
        {
            Title = "通知详情",
            Content = detailPage,
            Width = 600,
            Height = 500,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var info = gridControl.GetFocusedRow() as SysInformation;
        if (info == null) return;

        var win = new InfoListEditWindow(info);
        if (win.ShowDialog() == true) LoadData();
    }
}
