using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class MyProjectListPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public MyProjectListPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        var userId = Session.CurrentUser?.UserId;
        gridControl.ItemsSource = _db.ProjBaseInfos
            .Where(p => p.SalesUserId == userId || p.PmuserId == userId)
            .OrderByDescending(p => p.CreateTime)
            .ToList();
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();
}
