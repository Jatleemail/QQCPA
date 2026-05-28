using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class MessageInfoPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private readonly MessageService _msgService;
    private SysMessage? _msg;

    public event Action? MessageChanged;

    public MessageInfoPage()
    {
        InitializeComponent();
        _msgService = new MessageService(_db);
    }

    public MessageInfoPage(int messageId)
    {
        InitializeComponent();
        _db = new SageLightDbContext();
        _msgService = new MessageService(_db);
        LoadMessage(messageId);
    }

    private void LoadMessage(int messageId)
    {
        _msg = _db.SysMessages.FirstOrDefault(m => m.MessageId == messageId);
        if (_msg != null)
        {
            TxtTitle.Text = _msg.Title;
            TxtContent.Text = _msg.LinkUrl ?? "";
            TxtToUserId.Text = _msg.UserId?.ToString();
            TxtStatus.Text = _msg.ReadFlag == true ? "已读" : "未读";

            _msgService.MarkAsRead(messageId);
            MessageChanged?.Invoke();
        }
    }

    private void BtnSend_Click(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(TxtToUserId.Text, out var uid))
        {
            _msgService.Send(uid, TxtTitle.Text, TxtContent.Text, "");
            MessageBox.Show("消息发送成功");
        }
        else
        {
            MessageBox.Show("请输入有效的收件人ID");
        }
    }

    private void BtnMarkRead_Click(object sender, RoutedEventArgs e)
    {
        if (_msg != null)
        {
            _msgService.MarkAsRead(_msg.MessageId);
            TxtStatus.Text = "已读";
            MessageChanged?.Invoke();
            MessageBox.Show("已标记为已读");
        }
    }

    private void BtnReply_Click(object sender, RoutedEventArgs e)
    {
        if (_msg != null && _msg.CreateUserId.HasValue)
        {
            TxtToUserId.Text = _msg.CreateUserId.Value.ToString();
            TxtTitle.Text = $"回复: {_msg.Title}";
            TxtContent.Text = "";
        }
    }
}
