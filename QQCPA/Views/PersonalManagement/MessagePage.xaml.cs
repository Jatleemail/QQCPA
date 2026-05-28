using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class MessagePage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private readonly MessageService _msgService;

    public MessagePage()
    {
        InitializeComponent();
        _msgService = new MessageService(_db);
        LoadData();
    }

    private void LoadData()
    {
        var userId = Session.CurrentUser?.UserId;
        gridControl.ItemsSource = _db.SysMessages
            .Where(m => m.UserId == userId && m.ShowFlag == true)
            .OrderByDescending(m => m.CreateTime)
            .ToList();

        var unread = _msgService.GetUnreadCount(userId ?? 0);
        TxtUnreadCount.Content = $"未读: {unread}";
    }

    private void BtnMarkRead_ItemClick(object sender, ItemClickEventArgs e)
    {
        var msg = gridControl.GetFocusedRow() as SysMessage;
        if (msg == null) return;

        _msgService.MarkAsRead(msg.MessageId);
        LoadData();
    }

    private void BtnViewDetail_ItemClick(object sender, ItemClickEventArgs e)
    {
        var msg = gridControl.GetFocusedRow() as SysMessage;
        if (msg == null) return;

        var detailPage = new MessageInfoPage(msg.MessageId);
        detailPage.MessageChanged += LoadData;

        new Window
        {
            Title = "消息详情",
            Content = detailPage,
            Width = 600,
            Height = 450,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var msg = gridControl.GetFocusedRow() as SysMessage;
        if (msg == null) return;

        if (MessageBox.Show("确认删除该消息?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            _msgService.Delete(msg.MessageId);
            LoadData();
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        BtnViewDetail_ItemClick(sender, null!);
    }
}
