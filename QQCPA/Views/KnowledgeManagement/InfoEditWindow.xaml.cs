using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.KnowledgeManagement;

public partial class InfoEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly SysInformation? _editInfo;

    public InfoEditWindow(SysInformation? info = null)
    {
        InitializeComponent();
        _editInfo = info;

        CmbPublisher.ItemsSource = _db.SysUsers.OrderBy(u => u.Name).ToList();
        CmbPublisher.DisplayMember = "Name";
        CmbPublisher.ValueMember = "UserId";

        if (info != null)
        {
            TxtTitle.Text = info.Title;
            TxtContent.Text = info.Information;
            TxtToUser.Text = info.ToUser;
            CmbPublisher.EditValue = info.CreateUserId;
            if (info.CreateTime.HasValue) DtPublishTime.DateTime = info.CreateTime.Value;
            ChkIsNotice.IsChecked = info.IsNotice;
            ChkSendEmail.IsChecked = info.SendEmail;
            ChkSendSms.IsChecked = info.SendSms;
        }
        else
        {
            DtPublishTime.DateTime = DateTime.Now;
            CmbPublisher.EditValue = Session.CurrentUser?.UserId;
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
                info.CreateUserId = CmbPublisher.EditValue as int?;
                info.CreateTime = DtPublishTime.DateTime;
                info.IsNotice = ChkIsNotice.IsChecked;
                info.SendEmail = ChkSendEmail.IsChecked;
                info.SendSms = ChkSendSms.IsChecked;
                _db.SaveChanges();
            }
        }
        else
        {
            var info = new SysInformation
            {
                Title = TxtTitle.Text,
                Information = TxtContent.Text,
                ToUser = TxtToUser.Text,
                CreateUserId = CmbPublisher.EditValue as int? ?? Session.CurrentUser?.UserId,
                CreateTime = DtPublishTime.DateTime,
                IsNotice = ChkIsNotice.IsChecked,
                SendEmail = ChkSendEmail.IsChecked,
                SendSms = ChkSendSms.IsChecked,
                InstitutionId = 1
            };
            _db.SysInformations.Add(info);
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
