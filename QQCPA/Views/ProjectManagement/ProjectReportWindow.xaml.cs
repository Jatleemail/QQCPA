using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.CustomerManagement;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class ProjectReportWindow : DXWindow
{
    public const string ReportModuleCode = "003002002";

    private readonly SageLightDbContext _db = new();
    private int _reportId;
    private bool _isNew;
    private ProjReportInfo _report = null!;
    private ProjBaseInfo _project = null!;
    private List<SysFileDictionary> _subServiceTypes = new();
    private List<SysProjectDictionary> _reportTypes = new();
    private List<SysProjectDictionary> _pickupTypes = new();
    private List<SysUser> _users = new();
    private Dictionary<int, string> _customerNames = new();

    public bool HasSavedChanges { get; private set; }

    /// <summary>编辑已有报告。</summary>
    public ProjectReportWindow(int reportId)
    {
        InitializeComponent();
        _isNew = false;
        _reportId = reportId;
        Loaded += (s, e) => ReloadAll();
    }

    /// <summary>新增报告：必须先选项目（客户、项目编号、服务子类都随项目走），
    /// 保存时创建 Proj_ReportInfo 再写表单字段。</summary>
    public ProjectReportWindow()
    {
        InitializeComponent();
        _isNew = true;
        _reportId = 0;
        Loaded += (s, e) => LoadCreateMode();
    }

    private bool IsSuperUser => ProjectFilePermission.IsSuperUser(_db);
    private bool IsProjectChangeUser => ProjectFilePermission.IsProjectChangeUser(_db);

    /// <summary>报告文件管理沿用项目文件管理权限：ProjectInfoPage 的 001 子模块。
    /// 从报告列表页进来时 Session.CurrentModuleId 可能是 003002002，直接拼 "001" 会错。</summary>
    private static string FileModuleCode =>
        DataConfigModel.Instance.ModuleIDByPage.TryGetValue("ProjectInfoPage", out var moduleId)
        && !string.IsNullOrWhiteSpace(moduleId)
            ? moduleId + "001"
            : "003002001";

    private bool CanManageReportFiles =>
        ProjectFilePermission.CanManage(_db, _project?.Status, FileModuleCode);

    /// <summary>报告页角色权限位（超管/离线放行）。</summary>
    private bool CanModifyRole =>
        !Session.IsLoggedIn || IsSuperUser || Session.CanModify(ReportModuleCode);

    /// <summary>新增报告的角色权限位。</summary>
    private bool CanCreateRole =>
        !Session.IsLoggedIn || IsSuperUser || Session.CanCreate(ReportModuleCode);

    /// <summary>报告字段/流程启动的综合判定：角色权限位 + 项目状态/处理人门禁。
    /// 新建窗口用 CanCreate 位；编辑窗口用 CanModify 位（与 ProjectWindow 报告 Tab 一致）。
    /// 完成态可进入编辑但受字段级锁定；Process/Verify 要求当前处理人或项目修改角色；
    /// Finish/Abort 一律只读。新建时尚未选项目 → false（保存按钮灰显）。</summary>
    private bool CanModify =>
        (_isNew ? CanCreateRole : CanModifyRole) && _project != null
        && ReportPermission.CanCrud(_project.Status, IsProjectChangeUser,
            IsCurrentProjectHandler(), true);

    /// <summary>当前用户是否是项目流程当前节点的待处理人（与 ProjectWindow 报告 Tab 同规则）。</summary>
    private bool IsCurrentProjectHandler()
    {
        if (_project == null || string.IsNullOrEmpty(_project.TransationGuid)) return false;
        var user = Session.CurrentUser;
        if (user == null) return false;

        var todo = _db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == _project.TransationGuid && t.IsCurrentDeal)
            .Select(t => t.ToDoUser)
            .FirstOrDefault();
        if (string.IsNullOrWhiteSpace(todo)) return false;

        return todo.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Any(x => int.TryParse(x.Trim(), out var id) && id == user.UserId);
    }

    private void ReloadAll()
    {
        _report = _db.ProjReportInfos.AsNoTracking().FirstOrDefault(r => r.ReportId == _reportId)!;
        if (_report == null)
        {
            MessageBox.Show("报告已不存在，请刷新列表。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Close();
            return;
        }
        _project = _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefault(p => p.ProjectId == _report.ProjectId);
        if (_project == null)
        {
            MessageBox.Show("项目已不存在，无法打开报告。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            Close();
            return;
        }

        LoadLookups();

        Title = $"项目报告 - {_report.ReportName}";
        BindForm();
        ApplyPermissions();
        LoadFlow();
        MountReportFilePanel();
    }

    /// <summary>字典/用户/客户名缓存：编辑与新建两条路径共用。</summary>
    private void LoadLookups()
    {
        var level2Ids = _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
            .Select(d => d.FileDictionaryId)
            .ToList();
        _subServiceTypes = _db.SysFileDictionaries.AsNoTracking()
            .Where(d => d.FileType == "ServiceSystem"
                        && d.ParentId != null && level2Ids.Contains(d.ParentId.Value))
            .OrderBy(d => d.Sort)
            .ToList();
        _reportTypes = _db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "ReportType").OrderBy(d => d.Sort).ToList();
        _pickupTypes = _db.SysProjectDictionaries.AsNoTracking()
            .Where(d => d.ProjectDictionary == "TakenType").OrderBy(d => d.Sort).ToList();
        _users = _db.SysUsers.AsNoTracking().OrderBy(u => u.Name).ToList();
        _customerNames = _db.CustOrganizations.AsNoTracking()
            .ToDictionary(c => c.CustId, c => c.Name);
    }

    /// <summary>新建报告：还没有 Proj_ReportInfo，先让用户选项目。</summary>
    private void LoadCreateMode()
    {
        LoadLookups();

        Title = "新增项目报告";
        ClearCreateForm();
        ApplyPermissions();
        LoadEmptyFlow();

        // 未保存的报告没有文件夹，也不该有报告文件面板；右侧整列收起，表单占满宽度。
        ReportFileHost.Visibility = Visibility.Collapsed;
        ReportFileColumn.Width = new GridLength(0);
    }

    private void ClearCreateForm()
    {
        ReportNameTextBox.Text = "";
        ProjectNameTextBox.Text = "";
        ProjectNameTextBox.Tag = null;
        ReportProjectNumberTextBox.Text = "";
        ProjectCustomerTextBox.Text = "";
        ReportNumberTextBox.Text = "";
        ReportServiceCompanyTextBox.Text = "";
        ReportServiceCompanyTextBox.Tag = null;
        ReportSubServiceComboBox.ItemsSource = _subServiceTypes;
        ReportSubServiceComboBox.EditValue = null;
        ReportNumTextBox.Text = "";
        ReportTypeComboBox.ItemsSource = _reportTypes;
        ReportTypeComboBox.EditValue = null;
        ReportSignTextBox.Text = "";
        ReportSignTextBox.Tag = null;
        ReportPreventMarkTextBox.Text = "";
        ReportTakenPersonTextBox.Text = "";
        ReportPickupTypeComboBox.ItemsSource = _pickupTypes;
        ReportPickupTypeComboBox.EditValue = null;
        ReportTimePicker.EditValue = null;
        ReportBeginTimePicker.EditValue = null;
        ReportEndTimePicker.EditValue = null;
    }

    /// <summary>新建态没有流程实例：进度/历史清空，启动/流转按钮藏起来。</summary>
    private void LoadEmptyFlow()
    {
        FlowProgressItems.ItemsSource = null;
        FlowHistoryGrid.ItemsSource = null;
        FlowStateText.Text = "保存报告后可启动流程";
        StartFlowButton.Visibility = Visibility.Collapsed;
        GotoFlowButton.Visibility = Visibility.Collapsed;
    }

    private void SelectProjectButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_isNew || !CanCreateRole) return;

        var win = new SelectionWindow("选择项目", LoadProjectSelectionItems(),
            _project?.ProjectId.ToString())
        {
            Owner = this
        };
        if (win.ShowDialog() == true && win.SelectedItem != null
            && int.TryParse(win.SelectedItem.Id, out var projectId))
        {
            SelectProject(projectId);
        }
    }

    private static List<SelectionItem> LoadProjectSelectionItems()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos.AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new { p.ProjectId, p.Name, p.ProjectNumber })
            .ToList()
            .Select(p => new SelectionItem(
                p.ProjectId.ToString(),
                string.IsNullOrWhiteSpace(p.ProjectNumber)
                    ? p.Name ?? ""
                    : $"{p.ProjectNumber} {p.Name}".Trim()))
            .ToList();
    }

    /// <summary>回填所选项目：客户 / 项目编号 / 服务子类过滤，并重算字段可用性。</summary>
    private void SelectProject(int projectId)
    {
        var project = _db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefault(p => p.ProjectId == projectId);
        if (project == null) return;

        _project = project;
        ProjectNameTextBox.Text = _project.Name ?? "";
        ProjectNameTextBox.Tag = _project.ProjectId;
        ReportProjectNumberTextBox.Text = _project.ProjectNumber ?? "";
        ProjectCustomerTextBox.Text = ResolveProjectCustomerNames(_project);

        ReportSubServiceComboBox.ItemsSource = FilteredSubServices();
        ReportSubServiceComboBox.EditValue = null;

        ApplyPermissions();
    }

    /// <summary>直测缝：等价于选完项目后的回填（跳过模态选择窗口）。</summary>
    public void SelectProjectForTest(int projectId) => SelectProject(projectId);

    /// <summary>项目关联客户（CustomerIDs）显示名；没有客户时给出明确文案。</summary>
    private string ResolveProjectCustomerNames(ProjBaseInfo project)
    {
        var ids = (project.CustomerIds ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x.Trim(), out var id) ? id : (int?)null)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct();

        var names = ids
            .Where(_customerNames.ContainsKey)
            .Select(id => _customerNames[id])
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .ToList();

        return names.Count > 0 ? string.Join(", ", names) : "（无客户）";
    }

    /// <summary>右栏“报告文件管理”：与 ProjectRightColumn 的“文件管理”共用同一服务、
    /// 同一物理目录；ScopeRoot 把它锁在本报告的文件夹内（新记录为编号名，历史为“报告信息 # ID”）。</summary>
    private void MountReportFilePanel()
    {
        ReportFilePanel.ScopeRoot = ReportFolderNaming.ReportFolder(_report);
        ReportFilePanel.CanManageResolver = () => CanManageReportFiles;
        ReportFilePanel.ProjectStatusResolver = () => _project?.Status;
        _ = LoadReportFilesAsync();
    }

    private async Task LoadReportFilesAsync()
    {
        try { await ReportFilePanel.LoadAsync(_project.ProjectId); }
        catch (Exception ex) { Debug.WriteLine($"加载报告文件失败: {ex.Message}"); }
    }

    private void BindForm()
    {
        ReportNameTextBox.Text = _report.ReportName ?? "";
        ProjectNameTextBox.Text = _project.Name ?? "";
        ProjectNameTextBox.Tag = _project.ProjectId;
        ReportProjectNumberTextBox.Text = _project.ProjectNumber ?? "";
        ProjectCustomerTextBox.Text = ResolveProjectCustomerNames(_project);
        ReportNumberTextBox.Text = _report.ReportNumber ?? "";

        ReportServiceCompanyTextBox.Text = _report.ServiceCampanyId is int cid
            && _customerNames.TryGetValue(cid, out var company) ? company : "";
        ReportServiceCompanyTextBox.Tag = _report.ServiceCampanyId;

        ReportSubNumberTextBox.Text = _report.SunReportNumber ?? "";
        ReportSubServiceComboBox.ItemsSource = FilteredSubServices();
        ReportSubServiceComboBox.EditValue = _report.SunServiceTypeId;
        ReportNumTextBox.Text = (_report.ReportNum ?? 0).ToString();
        ReportTypeComboBox.ItemsSource = _reportTypes;
        ReportTypeComboBox.EditValue = _report.ReportType;
        ReportPreventMarkTextBox.Text = _report.PreventMark ?? "";

        var leaderIds = (_report.AccountantLeader ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        var userMap = _users.ToDictionary(u => u.UserId, u => u.Name);
        ReportSignTextBox.Tag = _report.AccountantLeader;
        ReportSignTextBox.Text = string.Join(", ",
            leaderIds.Select(x => int.TryParse(x, out var id) && userMap.TryGetValue(id, out var n)
                ? n : x));

        ReportTakenPersonTextBox.Text = _report.TakenPerson ?? "";
        ReportPickupTypeComboBox.ItemsSource = _pickupTypes;
        ReportPickupTypeComboBox.EditValue = _report.TakenType;
        ReportEndTimePicker.EditValue = _report.EndTime;
        ReportTimePicker.EditValue = _report.ReportTime;
        ReportBeginTimePicker.EditValue = _report.BeginTime;
    }

    private List<SysFileDictionary> FilteredSubServices()
    {
        var children = _subServiceTypes.Where(d => d.ParentId == _project.ServiceTypeId).ToList();
        return children.Count > 0 ? children : _subServiceTypes;
    }

    private void ApplyPermissions()
    {
        var editable = CanModify;

        // 项目选择只在新建态可用；编辑态项目由报告锁定，不允许改挂。
        SelectProjectButton.Visibility = _isNew ? Visibility.Visible : Visibility.Collapsed;
        SelectProjectButton.IsEnabled = _isNew && CanCreateRole;

        ReportSubNumberTextBox.IsReadOnly = !editable;
        ReportSubServiceComboBox.IsEnabled = editable;
        ReportNumTextBox.IsReadOnly = !editable;
        ReportTypeComboBox.IsEnabled = editable;
        ReportPreventMarkTextBox.IsReadOnly = !editable;
        ReportTakenPersonTextBox.IsReadOnly = !editable;
        ReportPickupTypeComboBox.IsEnabled = editable;
        ReportEndTimePicker.IsReadOnly = !editable;
        ReportTimePicker.IsReadOnly = !editable;
        ReportBeginTimePicker.IsReadOnly = !editable;
        SelectReportServiceBtn.IsEnabled = editable;
        SelectReportSignBtn.IsEnabled = editable;
        SaveButton.IsEnabled = editable;

        if (editable)
        {
            bool Locked(string field) =>
                ReportPermission.IsFieldLockedAtComplete(_project.Status, IsProjectChangeUser, field);
            ReportSubNumberTextBox.IsReadOnly = Locked("SunReportNumber");
            ReportSubServiceComboBox.IsEnabled = !Locked("SunServiceTypeId");
            ReportNumTextBox.IsReadOnly = Locked("ReportNum");
            ReportTypeComboBox.IsEnabled = !Locked("ReportType");
            SelectReportSignBtn.IsEnabled = !Locked("AccountantLeader");
            SelectReportServiceBtn.IsEnabled = !Locked("ServiceCampanyId");
            ReportTimePicker.IsReadOnly = Locked("ReportTime");
            ReportBeginTimePicker.IsReadOnly = Locked("BeginTime");
            ReportEndTimePicker.IsReadOnly = Locked("EndTime");
            ReportTakenPersonTextBox.IsReadOnly = Locked("TakenPerson");
            ReportPickupTypeComboBox.IsEnabled = !Locked("TakenType");
            ReportPreventMarkTextBox.IsReadOnly = Locked("PreventMark");
        }
    }

    private void SelectReportServiceBtn_Click(object sender, RoutedEventArgs e)
    {
        var items = _customerNames.Select(kv => new SelectionItem(kv.Key.ToString(), kv.Value)).ToList();
        var preId = ReportServiceCompanyTextBox.Tag?.ToString();
        var win = new SelectionWindow("选择服务单位", items, preId) { Owner = this };
        if (win.ShowDialog() == true && win.SelectedItem != null
            && int.TryParse(win.SelectedItem.Id, out var custId))
        {
            ReportServiceCompanyTextBox.Text = win.SelectedItem.Name;
            ReportServiceCompanyTextBox.Tag = custId;
        }
    }

    private void SelectReportSignBtn_Click(object sender, RoutedEventArgs e)
    {
        var items = _users.Select(u => new SelectionItem(u.UserId.ToString(), u.Name)).ToList();
        var pre = (ReportSignTextBox.Tag as string ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries);
        var win = new SelectionWindow("选择签字人", items, multiSelect: true, pre) { Owner = this };
        if (win.ShowDialog() == true)
        {
            ReportSignTextBox.Tag = string.Join(",", win.SelectedItems.Select(i => i.Id));
            ReportSignTextBox.Text = string.Join(", ", win.SelectedItems.Select(i => i.Name));
        }
    }

    private async void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isNew)
        {
            await SaveNewReportAsync();
            return;
        }

        if (!CanModify) return;
        if (!TrySaveReport()) return;
        LoadFlow();
        MessageBox.Show("保存成功。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>新建保存：创建报告行 → 写表单字段 → 主报告建目录/群聊通知 → 关窗回列表。</summary>
    private async Task SaveNewReportAsync()
    {
        if (!CanModify)
        {
            MessageBox.Show(_project == null
                    ? "请先选择项目。"
                    : "当前用户或项目状态不允许新增报告。",
                "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var createdId = 0;
        var savedOk = false;
        try
        {
            var created = ReportInfoService.Create(_db, _project.ProjectId, Session.CurrentUser?.UserId);
            createdId = created.ReportId;
            _reportId = createdId;
            _report = created;
            _isNew = false;

            if (!TrySaveReport())
            {
                // 表单校验失败：回滚刚建的空报告，窗口留在新建态继续填。
                RollbackCreatedReport(createdId);
                return;
            }

            savedOk = true;
            HasSavedChanges = true;
            var saved = _db.ProjReportInfos.AsNoTracking().First(r => r.ReportId == _reportId);
            if (ReportRules.IsMainReport(saved.SunReportNumber))
            {
                try
                {
                    await new ReportFolderService().EnsureReportFolderAsync(saved, notifyIfMain: true);
                }
                catch (Exception folderEx)
                {
                    // 业务保存已成功；文件夹/通知是附属动作，失败不回滚。
                    MessageBox.Show(
                        $"报告已保存，但主报告文件夹/群聊通知创建失败：{folderEx.Message}\n\n可在文件管理中手动打开或稍后重试。",
                        "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            MessageBox.Show("保存成功。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);

            // 由列表页 ShowDialog 调用；直测里未以对话框显示时直接关窗。
            try { DialogResult = true; }
            catch (InvalidOperationException) { Close(); }
        }
        catch (Exception ex)
        {
            // 保存过程中抛异常：刚建的空报告不能留在库里（与 ProjectWindow 新增报告同规则）。
            if (createdId > 0 && !savedOk) RollbackCreatedReport(createdId);
            MessageBox.Show($"保存报告失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>回滚本次新建但未保存成功的报告行，窗口退回新建态。</summary>
    private void RollbackCreatedReport(int reportId)
    {
        try { ReportInfoService.Delete(_db, reportId); }
        catch (Exception ex) { Debug.WriteLine($"回滚新报告失败: {ex.Message}"); }

        _reportId = 0;
        _report = null!;
        _isNew = true;
    }

    private bool TrySaveReport()
    {
        var text = ReportNumTextBox.Text?.Trim() ?? "";
        int? reportNum = null;
        if (text.Length > 0)
        {
            if (!int.TryParse(text, out var parsed) || parsed < 0)
            {
                MessageBox.Show("报告份数必须是非负整数。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            reportNum = parsed;
        }

        var tracked = _db.ProjReportInfos.Find(_reportId);
        if (tracked == null) return false;
        ReportInfoService.Save(_db, tracked, new ReportInfoInput
        {
            ServiceCompanyId = ReportServiceCompanyTextBox.Tag as int?,
            SunReportNumber = ReportSubNumberTextBox.Text,
            SunServiceTypeId = ReportSubServiceComboBox.EditValue as int?,
            ReportNum = reportNum,
            ReportType = ReportTypeComboBox.EditValue as short?,
            AccountantLeader = ReportSignTextBox.Tag as string,
            PreventMark = ReportPreventMarkTextBox.Text,
            TakenPerson = ReportTakenPersonTextBox.Text,
            TakenType = ReportPickupTypeComboBox.EditValue as short?,
            ReportTime = ReportTimePicker.EditValue as DateTime?,
            BeginTime = ReportBeginTimePicker.EditValue as DateTime?,
            EndTime = ReportEndTimePicker.EditValue as DateTime?
        });

        HasSavedChanges = true;
        _report = _db.ProjReportInfos.AsNoTracking().First(r => r.ReportId == _reportId);
        Title = $"项目报告 - {_report.ReportName}";
        ReportNameTextBox.Text = _report.ReportName ?? "";
        return true;
    }

    private void LoadFlow()
    {
        var state = ReportFlowService.Load(_db, _report);
        FlowProgressItems.ItemsSource = state.Progress;
        FlowHistoryGrid.ItemsSource = state.HistoryItems;

        if (!state.HasRecords)
        {
            // 无 GUID = 老系统遗留、从未分配流程实例；有 GUID 无记录 = 已建流程实例但未启动。
            FlowStateText.Text = state.HasGuid ? "流程未启动" : "历史数据，无流程信息";
            StartFlowButton.Visibility = CanModify ? Visibility.Visible : Visibility.Collapsed;
            StartFlowButton.IsEnabled = CanModify;
            GotoFlowButton.Visibility = Visibility.Collapsed;
            return;
        }

        FlowStateText.Text = state.HasCurrent
            ? $"当前节点：{state.CurrentNodeName}    待处理人：{ResolveTodoNames(state.CurrentToDoUser)}"
            : "流程已结束";
        StartFlowButton.Visibility = Visibility.Collapsed;
        GotoFlowButton.Visibility =
            state.HasCurrent && ReportFlowService.IsCurrentHandler(state, Session.CurrentUser?.UserId)
                ? Visibility.Visible : Visibility.Collapsed;
        GotoFlowButton.IsEnabled = GotoFlowButton.Visibility == Visibility.Visible;
    }

    private string ResolveTodoNames(string csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return "";
        var users = _users.ToDictionary(u => u.UserId, u => u.Name);
        return string.Join(",", csv.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => int.TryParse(x.Trim(), out var id) && users.TryGetValue(id, out var n)
                ? n : x.Trim()));
    }

    private void StartFlowButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanModify) return;

        // 先确认再落库：答「否」时不能留下已保存的字段或新写入的 GUID。
        if (_report.Status != null && _report.Status != ReportInfoService.NotStartStatus)
        {
            var result = MessageBox.Show(
                "该报告已有状态但无流程记录，启动流程会把状态重置为“进行”。是否继续？",
                "确认启动", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;
        }

        if (!TrySaveReport()) return;
        var guid = ReportFlowService.EnsureGuid(_db, _report);

        var win = new FlowWindow(ReportFlowService.ModuleId, isStart: true, guid,
            _project.ServiceTypeId)
        {
            Owner = this
        };
        win.ShowDialog();
        if (win.IsSuccessStart)
        {
            HasSavedChanges = true;
            ReloadAll();
        }
    }

    private void GotoFlowButton_Click(object sender, RoutedEventArgs e)
    {
        // 流转权限由节点的 ToDoUser（角色授权）决定；报告字段能否保存另由 CanModify 决定。
        if (CanModify && !TrySaveReport()) return;
        var state = ReportFlowService.Load(_db, _report);
        if (!ReportFlowService.IsCurrentHandler(state, Session.CurrentUser?.UserId))
        {
            MessageBox.Show("当前用户不是该流程的待处理人。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var win = new FlowWindow(ReportFlowService.ModuleId, isStart: false,
            _report.TransationGuid, _project.ServiceTypeId)
        {
            Owner = this
        };
        win.ShowDialog();
        if (win.IsSuccessGoto || win.IsSuccessBack)
        {
            HasSavedChanges = true;
            ReloadAll();
        }
    }
}
