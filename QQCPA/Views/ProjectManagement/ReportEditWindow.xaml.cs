using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.ProjectManagement;

public partial class ReportEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly ProjReportInfo? _editItem;
    private readonly int _projectId;
    private List<SysFileDictionary> _services = new();
    private List<SysProjectDictionary> _reportTypes = new();
    private List<SysProjectDictionary> _statuses = new();
    private List<SysProjectDictionary> _takenTypes = new();

    public ReportEditWindow(int projectId, ProjReportInfo? item = null)
    {
        InitializeComponent();
        _projectId = projectId;
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtSunNumber.Text = item.SunReportNumber;
            TxtServiceCompany.Text = item.ServiceCampanyId?.ToString();
            TxtSunServiceType.Text = item.SunServiceTypeId?.ToString();
            TxtOpinion.Text = item.Opinion;
            TxtServiceContent.Text = item.ServiceContent;
            TxtReportNum.Text = item.ReportNum?.ToString();
            DatBegin.DateTime = item.BeginTime ?? DateTime.Now;
            DatEnd.DateTime = item.EndTime ?? DateTime.Now;
            DatReportTime.DateTime = item.ReportTime ?? DateTime.Now;
            CmbService.SelectedItem = _services.FirstOrDefault(d => d.FileDictionaryId == item.Service);
            CmbReportType.SelectedItem = _reportTypes.FirstOrDefault(d => d.ProjectDictionaryId == item.ReportType);
            CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.ProjectDictionaryId == item.Status);
            CmbTakenType.SelectedItem = _takenTypes.FirstOrDefault(d => d.ProjectDictionaryId == item.TakenType);
        }
    }

    private void LoadComboBoxData()
    {
        _services = _db.SysFileDictionaries.Where(d => d.FileType == "ServiceSystem" && d.Level == 2).OrderBy(d => d.Sort).ToList();
        _reportTypes = _db.SysProjectDictionaries.Where(d => d.ProjectDictionary == "ReportType").OrderBy(d => d.Sort).ToList();
        _statuses = _db.SysProjectDictionaries.Where(d => d.ProjectDictionary == "Status").OrderBy(d => d.Sort).ToList();
        _takenTypes = _db.SysProjectDictionaries.Where(d => d.ProjectDictionary == "TakenType").OrderBy(d => d.Sort).ToList();

        CmbService.ItemsSource = _services;
        CmbService.DisplayMember = "Name";
        CmbReportType.ItemsSource = _reportTypes;
        CmbReportType.DisplayMember = "Name";
        CmbStatus.ItemsSource = _statuses;
        CmbStatus.DisplayMember = "Name";
        CmbTakenType.ItemsSource = _takenTypes;
        CmbTakenType.DisplayMember = "Name";
    }

    private void BtnSave_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtSunNumber.Text))
        {
            MessageBox.Show("报告编号不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var r = _db.ProjReportInfos.Find(_editItem.ReportId);
            if (r != null)
            {
                r.SunReportNumber = TxtSunNumber.Text;
                r.ServiceCampanyId = int.TryParse(TxtServiceCompany.Text, out var sc) ? sc : null;
                r.SunServiceTypeId = int.TryParse(TxtSunServiceType.Text, out var sst) ? sst : null;
                r.Opinion = TxtOpinion.Text;
                r.ServiceContent = TxtServiceContent.Text;
                r.ReportNum = int.TryParse(TxtReportNum.Text, out var rn) ? rn : null;
                r.BeginTime = DatBegin.DateTime;
                r.EndTime = DatEnd.DateTime;
                r.ReportTime = DatReportTime.DateTime;
                r.Service = (short?)(CmbService.SelectedItem as SysFileDictionary)?.FileDictionaryId;
                r.ReportType = (short?)(CmbReportType.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId;
                r.Status = (short?)(CmbStatus.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId;
                r.TakenType = (short?)(CmbTakenType.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.ProjReportInfos.Add(new ProjReportInfo
            {
                ProjectId = _projectId,
                SunReportNumber = TxtSunNumber.Text,
                ServiceCampanyId = int.TryParse(TxtServiceCompany.Text, out var sc) ? sc : null,
                SunServiceTypeId = int.TryParse(TxtSunServiceType.Text, out var sst) ? sst : null,
                Opinion = TxtOpinion.Text,
                ServiceContent = TxtServiceContent.Text,
                ReportNum = int.TryParse(TxtReportNum.Text, out var rn) ? rn : null,
                BeginTime = DatBegin.DateTime,
                EndTime = DatEnd.DateTime,
                ReportTime = DatReportTime.DateTime,
                Service = (short?)(CmbService.SelectedItem as SysFileDictionary)?.FileDictionaryId,
                ReportType = (short?)(CmbReportType.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId,
                Status = (short?)(CmbStatus.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId,
                TakenType = (short?)(CmbTakenType.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object s, RoutedEventArgs e) => Close();
}
