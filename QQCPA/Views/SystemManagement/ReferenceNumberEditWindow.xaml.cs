using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class ReferenceNumberEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly SysReferenceNumber? _editRef;

    public ReferenceNumberEditWindow(SysReferenceNumber? refNum = null)
    {
        InitializeComponent();
        _editRef = refNum;

        CmbParent.ItemsSource = _db.SysReferenceNumbers.OrderBy(r => r.Name).ToList();
        CmbParent.DisplayMember = "Name";
        CmbParent.ValueMember = "ReferenceId";

        if (refNum != null)
        {
            TxtName.Text = refNum.Name;
            TxtShortName.Text = refNum.ShortName;
            CmbParent.EditValue = refNum.ParentId;
            TxtDescription.Text = refNum.Description;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editRef != null)
        {
            var refNum = _db.SysReferenceNumbers.Find(_editRef.ReferenceId);
            if (refNum != null)
            {
                refNum.Name = TxtName.Text;
                refNum.ShortName = TxtShortName.Text;
                refNum.ParentId = CmbParent.EditValue as short?;
                refNum.Description = TxtDescription.Text;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.SysReferenceNumbers.Add(new SysReferenceNumber
            {
                Name = TxtName.Text,
                ShortName = TxtShortName.Text,
                ParentId = CmbParent.EditValue as short?,
                Description = TxtDescription.Text,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
