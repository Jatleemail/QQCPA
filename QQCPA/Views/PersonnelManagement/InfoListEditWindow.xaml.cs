using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Windows;

namespace QQCPA.Views.PersonnelManagement;

public partial class InfoListEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly SysInformation? _editInfo;

    public InfoListEditWindow(SysInformation? info = null)
    {
        InitializeComponent();
        _editInfo = info;

        if (info != null)
        {
            TxtTitle.Text = info.Title;
            TxtContent.Text = info.Information;
            TxtToUser.Text = info.ToUser;
            ChkIsNotice.IsChecked = info.IsNotice;
            ChkSendEmail.IsChecked = info.SendEmail;
            ChkSendSms.IsChecked = info.SendSms;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editInfo != null)
        {
            var info = _db.SysInformations.Find(_editInfo.InformationId);
            if (info != null)
            {
                info.Title = TxtTitle.Text;
                info.Information = TxtContent.Text;
                info.ToUser = TxtToUser.Text;
                info.IsNotice = ChkIsNotice.IsChecked;
                info.SendEmail = ChkSendEmail.IsChecked;
                info.SendSms = ChkSendSms.IsChecked;
                _db.SaveChanges();
                NotifyDingTalk();
            }
        }
        else
        {
            _db.SysInformations.Add(new SysInformation
            {
                Title = TxtTitle.Text,
                Information = TxtContent.Text,
                ToUser = TxtToUser.Text,
                IsNotice = ChkIsNotice.IsChecked,
                SendEmail = ChkSendEmail.IsChecked,
                SendSms = ChkSendSms.IsChecked,
                CreateUserId = Session.CurrentUser?.UserId,
                CreateTime = DateTime.Now
            });
            _db.SaveChanges();
            NotifyDingTalk();
        }
        DialogResult = true;
        Close();
    }

    /// <summary>保存成功后经 QQCPA 钉钉机器人推送（设计 2026-12-16 §2，新增/编辑都推）。
    /// fire-and-forget：服务构造与发送都收在 catch 内——ChatServerUrl 非法/连接串缺失等
    /// 构造期异常也不得冒泡出 BtnSave_Click（否则窗口不关、重试会插重复行）。</summary>
    private void NotifyDingTalk()
        => FireDingTalkNotification(DingTalkNotifyService.Create,
            TxtToUser.Text, Session.CurrentUser?.UserId ?? 0, TxtTitle.Text, TxtContent.Text);

    /// <summary>推送接线（fire-and-forget）：任何异常只写 Debug，绝不向调用方抛出（评审 Important #2）。</summary>
    public static void FireDingTalkNotification(
        Func<DingTalkNotifyService> createService,
        string? toUser, int senderId, string noticeTitle, string noticeContent)
    {
        try
        {
            _ = createService().NotifyInformationAsync(toUser, senderId, noticeTitle, noticeContent);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(
                $"[DingTalkNotify] 通知推送启动异常（不影响保存，senderId={senderId}, title={noticeTitle}）：{ex}");
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
