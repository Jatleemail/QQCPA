using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class ProjectNumberEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly ProjNumberRule _editRule;

    public ProjectNumberEditWindow(ProjNumberRule rule = null)
    {
        InitializeComponent();
        _editRule = rule;
        LoadDropdowns();

        if (rule != null)
        {
            TxtAnnual.Text = rule.Annual;
            CmbInstitution.EditValue = rule.InstitutionId;
            CmbReference.EditValue = rule.ReferenceId;
            CmbServiceType.EditValue = rule.ServiceTypeId;
            TxtMarkName.Text = rule.MarkName;
            SpnDigit.Value = rule.DigitCapacity;
            SpnInitial.Value = rule.InitialNumber;
            SpnSeq.Value = rule.SequenceNumber ?? 1;
            TxtReserveNumber.Text = rule.ReserveNumber;
            SpnSort.Value = rule.Sort ?? 1;
            TxtExpression.Text = rule.Expression;
        }
        else
        {
            TxtAnnual.Text = DateTime.Now.Year.ToString();
            SpnDigit.Value = 4;
            SpnInitial.Value = 1;
            SpnSeq.Value = 1;
            SpnSort.Value = 1;
        }
    }

    private void LoadDropdowns()
    {
        CmbInstitution.ItemsSource = _db.SysInstitutions.AsNoTracking()
            .OrderBy(i => i.Sort).ThenBy(i => i.Name).ToList();

        var refs = new List<SysReferenceNumber>
        {
            new SysReferenceNumber { ReferenceId = 0, Name = "<无>", ShortName = "" }
        };
        refs.AddRange(_db.SysReferenceNumbers.AsNoTracking().OrderBy(r => r.Name).ToList());
        CmbReference.ItemsSource = refs;

        var svcs = _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "Service" || d.FileType == "ServiceType")
            .OrderBy(d => d.Sort).ThenBy(d => d.Name)
            .ToList();
        if (svcs.Count == 0)
        {
            svcs = _db.SysFileDictionaries.AsNoTracking()
                .OrderBy(d => d.Sort).ThenBy(d => d.Name).Take(200).ToList();
        }
        var svcList = new List<SysFileDictionary>
        {
            new SysFileDictionary { FileDictionaryId = 0, Name = "<无>" }
        };
        svcList.AddRange(svcs);
        CmbServiceType.ItemsSource = svcList;
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtAnnual.Text) || string.IsNullOrWhiteSpace(TxtMarkName.Text))
        {
            MessageBox.Show("年度和字号为必填项", "提示");
            return;
        }
        if (_editRule != null)
        {
            var rule = _db.ProjNumberRules.Find(_editRule.NumberRoleId);
            if (rule != null)
            {
                Apply(rule);
                _db.SaveChanges();
            }
        }
        else
        {
            var rule = new ProjNumberRule();
            Apply(rule);
            rule.CreateTime = DateTime.Now;
            rule.CreateUserId = Session.CurrentUser?.UserId;
            _db.ProjNumberRules.Add(rule);
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void Apply(ProjNumberRule rule)
    {
        rule.Annual = TxtAnnual.Text;
        rule.InstitutionId = (byte)(CmbInstitution.EditValue is byte b ? b : 0);
        rule.ReferenceId = (short)(CmbReference.EditValue is short s ? s : 0);
        rule.ServiceTypeId = CmbServiceType.EditValue is int i ? i : 0;
        rule.MarkName = TxtMarkName.Text;
        rule.DigitCapacity = (byte)SpnDigit.Value;
        rule.InitialNumber = (int)SpnInitial.Value;
        rule.SequenceNumber = (int?)SpnSeq.Value;
        rule.ReserveNumber = TxtReserveNumber.Text;
        rule.Sort = (int?)SpnSort.Value;
        rule.Expression = TxtExpression.Text;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
