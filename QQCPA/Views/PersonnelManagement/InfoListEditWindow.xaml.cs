using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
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
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
