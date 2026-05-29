using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.ProjectManagement;

public partial class ProjectWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly ProjBaseInfo? _editItem;
    private List<ContractBaseInfo> _contracts = new();
    private List<SysDictionary> _references = new();
    private List<SysFileDictionary> _serviceTypes = new();
    private List<SysProjectDictionary> _statuses = new();
    private List<SysProjectDictionary> _workMethods = new();
    private List<CustChannel> _channels = new();
    private List<SysUser> _users = new();

    public ProjectWindow(ProjBaseInfo? item = null)
    {
        InitializeComponent();
        _editItem = item;
        LoadComboBoxData();
        if (item != null)
        {
            TxtName.Text = item.Name;
            TxtNo.Text = item.ProjectNumber;
            TxtDesc.Text = item.Description;
            TxtAnnual.Text = item.Annual;
            TxtSequence.Text = item.SequenceNumber;
            TxtInstitution.Text = item.InstitutionId.ToString();
            TxtOrganization.Text = item.OrganizationId;
            TxtCustomer.Text = item.CustomerIds;
            TxtServiceTarget.Text = item.ServiceTargetIds;
            TxtAssistant.Text = item.AssistantUserIds;
            TxtAssistName.Text = item.AssistantUserName;
            DatBegin.DateTime = item.BeginTime ?? DateTime.Now;
            DatComplete.DateTime = item.CompleteTime ?? DateTime.Now;
            DatFinish.DateTime = item.FinishTime ?? DateTime.Now;
            ChkPerformance.IsChecked = item.IsPerformance ?? false;
            CmbContract.SelectedItem = _contracts.FirstOrDefault(c => c.ContractId == item.ContractId);
            CmbReference.SelectedItem = _references.FirstOrDefault(d => d.DictionaryId == item.ReferenceId);
            CmbServiceType.SelectedItem = _serviceTypes.FirstOrDefault(d => d.FileDictionaryId == item.ServiceTypeId);
            CmbStatus.SelectedItem = _statuses.FirstOrDefault(d => d.ProjectDictionaryId == item.Status);
            CmbWorkMethod.SelectedItem = _workMethods.FirstOrDefault(d => d.ProjectDictionaryId == item.WorkMethod);
            CmbChannel.SelectedItem = _channels.FirstOrDefault(c => c.ChannelId == item.ChannelId);
            CmbSalesUser.SelectedItem = _users.FirstOrDefault(u => u.UserId == item.SalesUserId);
            CmbPmUser.SelectedItem = _users.FirstOrDefault(u => u.UserId == item.PmuserId);
        }
    }

    private void LoadComboBoxData()
    {
        _contracts = _db.ContractBaseInfos.OrderByDescending(c => c.SignDate).ToList();
        _references = _db.SysDictionaries.Where(d => d.Type == DictType.Region).OrderBy(d => d.Sort).ToList();
        _serviceTypes = _db.SysFileDictionaries.Where(d => d.FileType == "ServiceSystem").OrderBy(d => d.Sort).ToList();
        _statuses = _db.SysProjectDictionaries.Where(d => d.ProjectDictionary == "Status").OrderBy(d => d.Sort).ToList();
        _workMethods = _db.SysProjectDictionaries.Where(d => d.ProjectDictionary == "WorkingMode").OrderBy(d => d.Sort).ToList();
        _channels = _db.CustChannels.OrderBy(c => c.Name).ToList();
        _users = _db.SysUsers.OrderBy(u => u.Name).ToList();

        CmbContract.ItemsSource = _contracts;
        CmbContract.DisplayMember = "Name";
        CmbReference.ItemsSource = _references;
        CmbReference.DisplayMember = "Name";
        CmbServiceType.ItemsSource = _serviceTypes;
        CmbServiceType.DisplayMember = "Name";
        CmbStatus.ItemsSource = _statuses;
        CmbStatus.DisplayMember = "Name";
        CmbWorkMethod.ItemsSource = _workMethods;
        CmbWorkMethod.DisplayMember = "Name";
        CmbChannel.ItemsSource = _channels;
        CmbChannel.DisplayMember = "Name";
        CmbSalesUser.ItemsSource = _users;
        CmbSalesUser.DisplayMember = "Name";
        CmbPmUser.ItemsSource = _users;
        CmbPmUser.DisplayMember = "Name";
    }

    private void BtnSave_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show("项目名称不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_editItem != null)
        {
            var p = _db.ProjBaseInfos.Find(_editItem.ProjectId);
            if (p != null)
            {
                p.Name = TxtName.Text;
                p.ProjectNumber = TxtNo.Text;
                p.Description = TxtDesc.Text;
                p.Annual = TxtAnnual.Text;
                p.SequenceNumber = TxtSequence.Text;
                p.InstitutionId = byte.TryParse(TxtInstitution.Text, out var inst) ? inst : (byte)0;
                p.OrganizationId = TxtOrganization.Text;
                p.CustomerIds = TxtCustomer.Text;
                p.ServiceTargetIds = TxtServiceTarget.Text;
                p.AssistantUserIds = TxtAssistant.Text;
                p.AssistantUserName = TxtAssistName.Text;
                p.BeginTime = DatBegin.DateTime;
                p.CompleteTime = DatComplete.DateTime;
                p.FinishTime = DatFinish.DateTime;
                p.IsPerformance = ChkPerformance.IsChecked;
                p.ContractId = (CmbContract.SelectedItem as ContractBaseInfo)?.ContractId ?? 0;
                p.ReferenceId = (short)((CmbReference.SelectedItem as SysDictionary)?.DictionaryId ?? 0);
                p.ServiceTypeId = (CmbServiceType.SelectedItem as SysFileDictionary)?.FileDictionaryId ?? 0;
                p.Status = (short)((CmbStatus.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId ?? 0);
                p.WorkMethod = (short?)(CmbWorkMethod.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId;
                p.ChannelId = (CmbChannel.SelectedItem as CustChannel)?.ChannelId;
                p.SalesUserId = (CmbSalesUser.SelectedItem as SysUser)?.UserId;
                p.PmuserId = (CmbPmUser.SelectedItem as SysUser)?.UserId;
                _db.SaveChanges();
            }
        }
        else
        {
            _db.ProjBaseInfos.Add(new ProjBaseInfo
            {
                Name = TxtName.Text,
                ProjectNumber = TxtNo.Text,
                Description = TxtDesc.Text,
                Annual = TxtAnnual.Text,
                SequenceNumber = TxtSequence.Text,
                InstitutionId = byte.TryParse(TxtInstitution.Text, out var inst) ? inst : (byte)0,
                OrganizationId = TxtOrganization.Text,
                CustomerIds = TxtCustomer.Text,
                ServiceTargetIds = TxtServiceTarget.Text,
                AssistantUserIds = TxtAssistant.Text,
                AssistantUserName = TxtAssistName.Text,
                BeginTime = DatBegin.DateTime,
                CompleteTime = DatComplete.DateTime,
                FinishTime = DatFinish.DateTime,
                IsPerformance = ChkPerformance.IsChecked,
                ContractId = (CmbContract.SelectedItem as ContractBaseInfo)?.ContractId ?? 0,
                ReferenceId = (short)((CmbReference.SelectedItem as SysDictionary)?.DictionaryId ?? 0),
                ServiceTypeId = (CmbServiceType.SelectedItem as SysFileDictionary)?.FileDictionaryId ?? 0,
                Status = (short)((CmbStatus.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId ?? 0),
                WorkMethod = (short?)(CmbWorkMethod.SelectedItem as SysProjectDictionary)?.ProjectDictionaryId,
                ChannelId = (CmbChannel.SelectedItem as CustChannel)?.ChannelId,
                SalesUserId = (CmbSalesUser.SelectedItem as SysUser)?.UserId,
                PmuserId = (CmbPmUser.SelectedItem as SysUser)?.UserId,
                CreateTime = DateTime.Now,
                TransationGuid = Guid.NewGuid().ToString()
            });
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object s, RoutedEventArgs e) => Close();
}
