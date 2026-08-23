using DevExpress.Xpf.Grid.Printing;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using OfficeOpenXml;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.ProjectManagement;

/// <summary>
/// 项目信息列表页面，复刻老系统的ProjectInformationPage
/// </summary>
public partial class ProjectListPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    /// <summary>单页最大加载行数，避免大数据量时 SQL 超时</summary>
    private const int PageSize = 500;

    // 预计算查找字典（用于服务对象/客户ID→名称解析）
    private List<SysInstitution> _institutions = new();
    private List<SysFileDictionary> _serviceTypes = new();
    private List<SysFileDictionary> _subServiceTypes = new();
    private List<SysUser> _users = new();
    private List<CustOrganization> _customers = new();
    private List<SysProjectDictionary> _workMethods = new();
    private List<SysOrganization> _organizations = new();
    private List<SysProjectDictionary> _projectDicts = new();

    // O(1) 查找字典：将 ID→名称 的解析从 O(n*m) 降为 O(1)
    private Dictionary<int, string> _userNameLookup = new();          // UserId → Name
    private Dictionary<int, string> _serviceTypeLookup = new();       // FileDictionaryId → Name
    private Dictionary<int, string> _customerLookup = new();          // CustId → Name
    private Dictionary<short, string> _statusLookup = new();          // ProjectDictionaryId → Name

    public ProjectListPage()
    {
        InitializeComponent();
        InitializeSearchControls();
        LoadData();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        SetToolbar();
    }

    #region 工具栏权限控制

    /// <summary>
    /// 按模块权限控制工具栏按钮可见性（匹配老系统 ProjectInformationPage.SetToolbar）
    /// </summary>
    private void SetToolbar()
    {
        // 未登录 → 全部显示（调试/离线模式）
        if (!Session.IsLoggedIn) return;

        var moduleCode = Session.CurrentModuleId;
        if (string.IsNullOrEmpty(moduleCode)) return;

        // 列表页默认设置（匹配老系统 Toolbar.xaml 默认行为）：
        // - 保存按钮默认禁用
        // - 取消按钮默认禁用
        // - 启动按钮和流转按钮在特定条件下可见
        SaveButton.IsEnabled = false;
        CancelButton.IsEnabled = false;
        StartButton.Visibility = Visibility.Collapsed;
        GotoButton.Visibility = Visibility.Collapsed;

        // 按模块权限控制按钮（匹配老系统 _userPermissions 逻辑）
        if (Session.RolePermissions.TryGetValue(moduleCode, out var access))
        {
            // _userPermissions[1] → 新增权限
            CreateButton.IsEnabled = access.CanCreate;

            // _userPermissions[2] → 修改权限
            ModifyButton.IsEnabled = access.CanModify;

            // _userPermissions[3] → 删除权限
            DeleteButton.IsEnabled = access.CanDelete;
        }

        // 以下按钮始终可见（匹配老系统）
        // Export、Refresh、SearchToggle、Print、Back、BBS: 始终可见
    }

    /// <summary>
    /// 更新数据计数显示（匹配老系统 DataAccountText）
    /// </summary>
    private void UpdateDataCountText()
    {
        var count = ProjectGrid.VisibleRowCount;
            DataCountText.Text = $"共 {count} 条记录（显示前 {PageSize} 条，请用搜索条件缩小范围）";
    }

    #endregion

    #region 初始化搜索控件
    private void InitializeSearchControls()
    {
        try
        {
            _institutions = _db.SysInstitutions.OrderBy(i => i.Sort).ToList();
            InstitutionComboBox.DisplayMember = "Name";
            InstitutionComboBox.ValueMember = "InstitutionId";
            InstitutionComboBox.ItemsSource = _institutions;

            _serviceTypes = _db.SysFileDictionaries
                .Where(d => d.FileType == "ServiceSystem")
                .OrderBy(d => d.Sort)
                .ToList();
            ServiceComboBox.ItemsSource = _serviceTypes;
            ServiceComboBox.DisplayMember = "Name";
            ServiceComboBox.ValueMember = "FileDictionaryId";

            var years = Enumerable.Range(DateTime.Now.Year - 5, 15)
                .Select(y => y.ToString())
                .ToList();
            YearComboBox.ItemsSource = years;
            // YearComboBox has no preselected value -- shows all projects by default

            var statusList = new List<KeyValuePair<short?, string>>
            {
                new(null, "全部"),
                new(0, "未启动"),
                new(1, "进行中"),
                new(2, "已完成"),
                new(3, "已终止"),
                new(4, "已暂停")
            };
            StatusComboBox.ItemsSource = statusList;
            StatusComboBox.DisplayMember = "Value";
            StatusComboBox.ValueMember = "Key";

            _users = _db.SysUsers.OrderBy(u => u.Name).ToList();
            _projectDicts = _db.SysProjectDictionaries.ToList();
            PMComboBox.ItemsSource = _users;
            PMComboBox.DisplayMember = "Name";
            PMComboBox.ValueMember = "UserId";
            AssistantComboBox.ItemsSource = _users;
            AssistantComboBox.DisplayMember = "Name";
            AssistantComboBox.ValueMember = "UserId";
            SalesComboBox.ItemsSource = _users;
            SalesComboBox.DisplayMember = "Name";
            SalesComboBox.ValueMember = "UserId";

            _workMethods = _db.SysProjectDictionaries
                .Where(d => d.Service != null)
                .OrderBy(d => d.Sort)
                .ToList();
            WorkMethodComboBox.ItemsSource = _workMethods;
            WorkMethodComboBox.DisplayMember = "Name";
            WorkMethodComboBox.ValueMember = "ProjectDictionaryId";

            _organizations = _db.SysOrganizations.OrderBy(o => o.Name).ToList();
            _customers = _db.CustOrganizations.OrderBy(c => c.Name).ToList();

            // 预构建 O(1) 查找字典，避免逐行 O(n) 线性搜索（GroupBy 防重复键）
            _userNameLookup = _users
                .Where(u => !string.IsNullOrEmpty(u.Name))
                .GroupBy(u => u.UserId).Select(g => g.First())
                .ToDictionary(u => u.UserId, u => u.Name ?? "");
            _serviceTypeLookup = _serviceTypes
                .Where(s => !string.IsNullOrEmpty(s.Name))
                .GroupBy(s => s.FileDictionaryId).Select(g => g.First())
                .ToDictionary(s => s.FileDictionaryId, s => s.Name ?? "");
            _customerLookup = _customers
                .Where(c => !string.IsNullOrEmpty(c.Name))
                .GroupBy(c => c.CustId).Select(g => g.First())
                .ToDictionary(c => c.CustId, c => c.Name ?? "");
            _statusLookup = _projectDicts
                .Where(d => !string.IsNullOrEmpty(d.Name))
                .GroupBy(d => d.ProjectDictionaryId).Select(g => g.First())
                .ToDictionary(d => d.ProjectDictionaryId, d => d.Name ?? "");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"初始化搜索控件失败: {ex.Message}");
        }
    }
    private void ServiceComboBox_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        try
        {
            var parentId = ServiceComboBox.EditValue as int?;
            if (parentId.HasValue)
            {
                _subServiceTypes = _db.SysFileDictionaries
                    .Where(d => d.ParentId == parentId.Value)
                    .OrderBy(d => d.Sort)
                    .ToList();
            }
            else
            {
                _subServiceTypes = new List<SysFileDictionary>();
            }
            SubServiceComboBox.ItemsSource = _subServiceTypes;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载子服务类型失败: {ex.Message}");
        }
    }
    #endregion

    #region 数据加载

    /// <summary>
    /// 异步加载项目列表数据（深度优化版）：
    /// - EF Core: AsNoTracking + Select 投影（只读所需列）
    /// - 子查询并行：FlowNode名称 + ReportChange状态同时加载
    /// - ID→名称解析：预计算字典 O(1) 查找，替代逐行 O(n) 线性搜索
    /// - UI 线程不阻塞，加载期间界面保持响应
    /// </summary>
    private async void LoadData()
    {
        try
        {
            BusyIndicator.Visibility = Visibility.Visible;

            var filtered = BuildFilterQuery(_db.ProjBaseInfos.AsNoTracking());

            // Step 1: 快速获取过滤后的项目ID和GUID（轻量查询）
            var projectKeys = await filtered
                .OrderByDescending(p => p.CreateTime)
                .Take(PageSize)
                .Select(p => new { p.ProjectId, p.TransationGuid })
                .ToListAsync();

            if (projectKeys.Count == 0)
            {
                ProjectGrid.ItemsSource = null;
                DataCountText.Text = "共 0 条记录";
                BusyIndicator.Visibility = Visibility.Collapsed;
                return;
            }

            // Step 2: 并行加载 FlowNode 名称 + Report 修改状态（与主投影查询无关）
            // Step 2: 并行加载 FlowNode 名称 + Report 修改状态（独立 DbContext 安全并行）
            var projectGuids = projectKeys
                .Where(k => !string.IsNullOrEmpty(k.TransationGuid))
                .Select(k => k.TransationGuid!)
                .ToList();
            var projectIds = projectKeys.Select(k => k.ProjectId).ToList();

            var nodeNamesTask = Task.Run(() => LoadNodeNames(projectGuids));
            var reportChangesTask = Task.Run(() => LoadReportChanges(projectIds));
            await Task.WhenAll(nodeNamesTask, reportChangesTask);

            // Step 3: 加载完整投影 → 内存映射为显示行
            var displayList = await QueryProjectsAsync(filtered, nodeNamesTask.Result, reportChangesTask.Result);

            ProjectGrid.ItemsSource = displayList;
            UpdateDataCountText();
            BusyIndicator.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            BusyIndicator.Visibility = Visibility.Collapsed;
            MessageBox.Show($"加载项目列表失败: {ex.Message}\n{ex.InnerException?.Message}",
                "数据加载错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 构建带搜索条件的 IQueryable（Step 1 和 Step 3 公用，保证过滤一致性）
    /// </summary>
    private IQueryable<ProjBaseInfo> BuildFilterQuery(IQueryable<ProjBaseInfo> query)
    {
        var searchText = SearchTextBox.Text?.Trim();
        if (!string.IsNullOrEmpty(searchText))
        {
            query = query.Where(p =>
                (p.ProjectNumber != null && p.ProjectNumber.Contains(searchText)) ||
                (p.Name != null && p.Name.Contains(searchText)));
        }

        var institutionId = InstitutionComboBox.EditValue;
        if (institutionId != null && institutionId is byte instId)
            query = query.Where(p => p.InstitutionId == instId);

        var serviceTypeId = ServiceComboBox.EditValue as int?;
        if (serviceTypeId.HasValue)
            query = query.Where(p => p.ServiceTypeId == serviceTypeId.Value);

        var annual = YearComboBox.EditValue as string;
        if (!string.IsNullOrEmpty(annual))
            query = query.Where(p => p.Annual == annual);

        var statusVal = StatusComboBox.EditValue as short?;
        if (statusVal.HasValue)
            query = query.Where(p => p.Status == statusVal.Value);

        var projNum = ProjectNumberTextBox.Text?.Trim();
        if (!string.IsNullOrEmpty(projNum))
            query = query.Where(p => p.ProjectNumber != null && p.ProjectNumber.Contains(projNum));

        var projName = ProjectNameTextBox.Text?.Trim();
        if (!string.IsNullOrEmpty(projName))
            query = query.Where(p => p.Name != null && p.Name.Contains(projName));

        var beginDate = BeginDatePicker.EditValue as DateTime?;
        if (beginDate.HasValue)
            query = query.Where(p => p.BeginTime >= beginDate.Value);

        var endDate = EndDatePicker.EditValue as DateTime?;
        if (endDate.HasValue)
            query = query.Where(p => p.BeginTime <= endDate.Value);

        var pmUserId = PMComboBox.EditValue as int?;
        if (pmUserId.HasValue)
            query = query.Where(p => p.PmuserId == pmUserId.Value);

        var salesUserId = SalesComboBox.EditValue as int?;
        if (salesUserId.HasValue)
            query = query.Where(p => p.SalesUserId == salesUserId.Value);

        var workMethod = WorkMethodComboBox.EditValue as short?;
        if (workMethod.HasValue)
            query = query.Where(p => p.WorkMethod == workMethod.Value);

        return query;
    }

    /// <summary>
    /// 异步查询项目主数据（EF Core 优化：AsNoTracking + 匿名类型投影）
    /// </summary>
    private async Task<List<ProjectListRow>> QueryProjectsAsync(
        IQueryable<ProjBaseInfo> query,
        Dictionary<string, string> nodeNames,
        HashSet<int> pendingReportIds)
    {
        // 匿名类型投影 → EF Core 可靠翻译为 SQL SELECT
        var projections = await query
            .OrderByDescending(p => p.CreateTime)
                .Take(PageSize)
            .Select(p => new
            {
                p.ProjectId,
                p.ProjectNumber,
                p.Name,
                p.Status,
                p.TransationGuid,
                p.ServiceTypeId,
                p.SalesUserId,
                p.PmuserId,
                p.AssistantUserIds,
                p.ServiceTargetIds,
                p.CustomerIds,
                p.ContractId,
                p.BeginTime
            })
            .ToListAsync();

        // 内存中映射到 ProjectListRow（ID→名称解析通过 O(1) 字典完成）
        return projections.Select(p => new ProjectListRow
        {
            ProjectId = p.ProjectId,
            ProjectNumber = p.ProjectNumber ?? "",
            Name = p.Name ?? "",
            Status = p.Status,
            StatusText = LookupStatus(p.Status),
            NodeName = p.TransationGuid != null && nodeNames.TryGetValue(p.TransationGuid, out var nn) ? nn : "",
            ServiceTargetText = LookupNames(p.ServiceTargetIds),
            SalesUserName = LookupUser(p.SalesUserId),
            ServiceTypeName = LookupServiceType(p.ServiceTypeId),
            BeginTime = p.BeginTime,
            PmUserName = LookupUser(p.PmuserId),
            AssistantUserName = LookupNames(p.AssistantUserIds),
            ReportChangeText = pendingReportIds.Contains(p.ProjectId) ? "有修改" : "",
            ServiceTargetIds = p.ServiceTargetIds,
            CustomerIds = p.CustomerIds,
            ContractId = p.ContractId,
            ServiceTypeId = p.ServiceTypeId,
            PmuserId = p.PmuserId,
            AssistantUserIds = p.AssistantUserIds,
            SalesUserId = p.SalesUserId,
            TransationGuid = p.TransationGuid,
            BbsFormId = null,
            Model = null!
        }).ToList();
    }

    /// <summary>
    /// <summary>
    /// 同步加载当前流程节点名称（独立 DbContext，可安全并行）
    /// </summary>
    private Dictionary<string, string> LoadNodeNames(List<string> projectGuids)
    {
        var result = new Dictionary<string, string>();
        if (projectGuids.Count == 0) return result;

        using var db = new SageLightDbContext();
        var currentNodes = db.FlowDealTransations
            .AsNoTracking()
            .Where(t => projectGuids.Contains(t.TransationGuid) && t.IsCurrentDeal == true)
            .Select(t => new { t.TransationGuid, NodeName = t.Node != null ? t.Node.NodeName : null, t.NodeId })
            .ToList();

        var missingNodeIds = currentNodes
            .Where(n => string.IsNullOrEmpty(n.NodeName) && n.NodeId.HasValue)
            .Select(n => n.NodeId!.Value)
            .Distinct()
            .ToList();
        var nodeNameFallback = new Dictionary<int, string>();
        if (missingNodeIds.Count > 0)
        {
            var nodes = db.FlowNodes
                .AsNoTracking()
                .Where(n => missingNodeIds.Contains(n.NodeId))
                .Select(n => new { n.NodeId, n.NodeName })
                .ToList();
            foreach (var n in nodes)
                nodeNameFallback[n.NodeId] = n.NodeName ?? "";
        }

        foreach (var node in currentNodes)
        {
            if (!string.IsNullOrEmpty(node.TransationGuid))
            {
                var name = node.NodeName
                    ?? (node.NodeId.HasValue && nodeNameFallback.TryGetValue(node.NodeId.Value, out var fb) ? fb : "");
                result[node.TransationGuid] = name;
            }
        }
        return result;
    }

    /// <summary>
    /// <summary>
    /// 同步加载报告修改状态（独立 DbContext，可安全并行）
    /// </summary>
    private HashSet<int> LoadReportChanges(List<int> projectIds)
    {
        if (projectIds.Count == 0) return new HashSet<int>();

        using var db = new SageLightDbContext();
        return db.ProjSignReports
            .AsNoTracking()
            .Where(s => s.Status != 2 && s.Report != null && projectIds.Contains(s.Report.ProjectId))
            .Select(s => s.Report.ProjectId)
            .Distinct()
            .ToList()
            .ToHashSet();
    }

    /// <summary>
    /// 服务对象ID解析：逗号分隔ID → 逗号分隔名称（从预计算字典 O(1) 查找）
    /// </summary>
    private string LookupNames(string? ids)
    {
        if (string.IsNullOrEmpty(ids)) return "";
        // 服务对象可能是客户也可能是用户，先查客户字典再查用户字典
        var sb = new StringBuilder();
        foreach (var part in ids.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out var id))
            {
                if (_customerLookup.TryGetValue(id, out var name) ||
                    _userNameLookup.TryGetValue(id, out name))
                    sb.Append(name).Append(", ");
            }
        }
        if (sb.Length > 0) sb.Length -= 2;
        return sb.ToString();
    }

    /// <summary>
    /// 用户ID → 用户名（从预计算字典 O(1) 查找）
    /// </summary>
    private string LookupUser(int? userId)
    {
        if (!userId.HasValue) return "";
        return _userNameLookup.TryGetValue(userId.Value, out var name) ? name : "";
    }

    /// <summary>
    /// 服务类型ID → 服务类型名称（从预计算字典 O(1) 查找）
    /// </summary>
    private string LookupServiceType(int serviceTypeId)
    {
        return _serviceTypeLookup.TryGetValue(serviceTypeId, out var name) ? name : "";
    }

    /// <summary>
    /// 项目状态 → 状态名称（从预计算字典 O(1) 查找）
    /// </summary>
    private string LookupStatus(short status)
    {
        return _statusLookup.TryGetValue(status, out var name) ? name : status.ToString();
    }
    #endregion

    #region 工具栏按钮事件
    private void SearchButton_Click(object sender, RoutedEventArgs e) => LoadData();

    /// <summary>
    /// 搜索框回车键搜索（匹配老系统 SearchToolbar UserControl_KeyDown）
    /// </summary>
    private void SearchTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
            LoadData();
    }

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        SearchTextBox.Text = "";
        InstitutionComboBox.EditValue = null;
        ServiceComboBox.EditValue = null;
        SubServiceComboBox.EditValue = null;
        YearComboBox.EditValue = null;
        StatusComboBox.EditValue = null;
        ProjectNumberTextBox.EditValue = null;
        ProjectNameTextBox.EditValue = null;
        BeginDatePicker.EditValue = null;
        EndDatePicker.EditValue = null;
        PMComboBox.EditValue = null;
        AssistantComboBox.EditValue = null;
        SalesComboBox.EditValue = null;
        WorkMethodComboBox.EditValue = null;
        LoadData();
    }

    private void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        var window = new ProjectWindow();
        window.Owner = Window.GetWindow(this);
        if (window.ShowDialog() == true)
            LoadData();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        OpenEditWindow();
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        // 保存按钮在ProjectWindow中使用，列表页默认禁用
        // 匹配老系统逻辑：列表页的保存按钮始终禁用
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        var row = GetSelectedRow();
        if (row == null) return;
        var window = new ProjectWindow(row.Model);
        window.Owner = Window.GetWindow(this);
        window.ShowDialog();
        LoadData();
    }

    private void GotoButton_Click(object sender, RoutedEventArgs e)
    {
        var row = GetSelectedRow();
        if (row == null) return;
        var window = new ProjectWindow(row.Model);
        window.Owner = Window.GetWindow(this);
        window.ShowDialog();
        LoadData();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        // 取消按钮在列表页默认禁用，在ProjectWindow中使用
        // 匹配老系统逻辑
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var row = ProjectGrid.GetFocusedRow() as ProjectListRow;
        if (row == null)
        {
            MessageBox.Show("请选择要删除的项目。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show($"确认删除项目 \"{row.Name}\"？", "确认删除",
            MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        try
        {
            var project = _db.ProjBaseInfos.Find(row.ProjectId);
            if (project != null)
            {
                _db.ProjBaseInfos.Remove(project);
                _db.SaveChanges();
                LoadData();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"删除失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 导出项目列表（复刻老系统 ProjectDomainService.ExportProjectExcelFile + spGetProjectListByConditionExportFile）：
    /// 列 = 状态/项目编号/项目名称/业务人员/服务类型/开始时间/项目经理/项目助理/应收（元）/已收（元）
    /// </summary>
    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var filtered = BuildFilterQuery(_db.ProjBaseInfos.AsNoTracking());

            // 与老系统 @PageSize=0（不分页导出）一致：导出全部过滤结果
            var projections = filtered
                .OrderByDescending(p => p.CreateTime)
                .Select(p => new
                {
                    p.ProjectId,
                    p.ProjectNumber,
                    p.Name,
                    p.Status,
                    p.ServiceTypeId,
                    p.SalesUserId,
                    p.PmuserId,
                    p.AssistantUserIds,
                    p.ContractId,
                    p.BeginTime
                })
                .ToList();

            if (projections.Count == 0)
            {
                MessageBox.Show("没有可导出的项目数据。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // 应收 / 已收 金额（按合同汇总，等价老系统 SP 中的子查询）
            var contractIds = projections.Where(p => p.ContractId > 0).Select(p => p.ContractId).Distinct().ToList();
            var receiveableMap = contractIds.Count == 0
                ? new Dictionary<int, decimal>()
                : _db.ContractReceiveables
                    .Where(r => contractIds.Contains(r.ContractId))
                    .GroupBy(r => r.ContractId)
                    .Select(g => new { g.Key, Sum = g.Sum(r => r.Amount ?? 0) })
                    .ToDictionary(x => x.Key, x => x.Sum);
            var hasReceivedMap = contractIds.Count == 0
                ? new Dictionary<int, decimal>()
                : _db.FinaHasReceiveds
                    .Where(r => r.ContractId != null && contractIds.Contains(r.ContractId.Value))
                    .GroupBy(r => r.ContractId!.Value)
                    .Select(g => new { g.Key, Sum = g.Sum(r => r.Amount ?? 0) })
                    .ToDictionary(x => x.Key, x => x.Sum);

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            var dir = Path.Combine(Path.GetTempPath(), "QQCPA_Export");
            Directory.CreateDirectory(dir);
            var fullPath = Path.Combine(dir, $"项目列表_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");

            using var pkg = new ExcelPackage();
            var sheet = pkg.Workbook.Worksheets.Add("项目列表");

            sheet.Cells[1, 1].Value = "状态";
            sheet.Cells[1, 2].Value = "项目编号";
            sheet.Cells[1, 3].Value = "项目名称";
            sheet.Cells[1, 4].Value = "业务人员";
            sheet.Cells[1, 5].Value = "服务类型";
            sheet.Cells[1, 6].Value = "开始时间";
            sheet.Cells[1, 7].Value = "项目经理";
            sheet.Cells[1, 8].Value = "项目助理";
            sheet.Cells[1, 9].Value = "应收（元）";
            sheet.Cells[1, 10].Value = "已收（元）";

            for (var i = 0; i < projections.Count; i++)
            {
                var p = projections[i];
                var row = i + 2;
                sheet.Cells[row, 1].Value = LookupStatus(p.Status);
                sheet.Cells[row, 2].Value = p.ProjectNumber;
                sheet.Cells[row, 3].Value = p.Name;
                sheet.Cells[row, 4].Value = LookupUser(p.SalesUserId);
                sheet.Cells[row, 5].Value = LookupServiceType(p.ServiceTypeId);
                sheet.Cells[row, 6].Value = p.BeginTime?.ToString("yyyy-MM-dd");
                sheet.Cells[row, 7].Value = LookupUser(p.PmuserId);
                sheet.Cells[row, 8].Value = LookupNames(p.AssistantUserIds);
                sheet.Cells[row, 9].Value = p.ContractId > 0 && receiveableMap.TryGetValue(p.ContractId, out var ra) ? ra : 0m;
                sheet.Cells[row, 10].Value = p.ContractId > 0 && hasReceivedMap.TryGetValue(p.ContractId, out var hr) ? hr : 0m;
            }

            pkg.SaveAs(new FileInfo(fullPath));

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = fullPath,
                UseShellExecute = true
            });
            MessageBox.Show($"已导出 {projections.Count} 条项目到：\n{fullPath}", "导出成功",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 打印项目列表（DevExpress GridControl 打印预览）
    /// </summary>
    private void PrintButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (ProjectGrid.ItemsSource == null) return;
            ProjectGridView.ShowPrintPreview(Window.GetWindow(this));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"打印失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        // 返回上一页（匹配老系统 BackButton_Click）
        var parentWindow = Window.GetWindow(this);
        parentWindow?.Close();
    }

    private void BBSButton_Click(object sender, RoutedEventArgs e)
    {
        var row = GetSelectedRow();
        if (row == null) return;
        // TODO: 打开论坛窗口
        MessageBox.Show("论坛（BBS）不在本次迁移范围内，如需使用请访问原系统。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadData();

    private void ProjectGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        OpenEditWindow();
    }

    private void OpenEditWindow()
    {
        var row = ProjectGrid.GetFocusedRow() as ProjectListRow;
        if (row == null)
        {
            MessageBox.Show("请选择要编辑的项目。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        // 懒加载：Model 在首次展示时为 null（优化了列表加载），需要时再查
        row.Model ??= _db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == row.ProjectId);

        var window = new ProjectWindow(row.Model);
        window.Owner = Window.GetWindow(this);
        if (window.ShowDialog() == true)
            LoadData();
    }

    /// <summary>
    /// 懒加载选中行的完整 Model（供 Start/Goto 等操作使用）
    /// </summary>
    private ProjectListRow? GetSelectedRow()
    {
        var row = ProjectGrid.GetFocusedRow() as ProjectListRow;
        if (row == null)
        {
            MessageBox.Show("请先选择一个项目。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return null;
        }
        row.Model ??= _db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == row.ProjectId);
        return row;
    }


    private void SearchToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        if (SearchPanel.Visibility == Visibility.Visible)
        {
            SearchPanel.Visibility = Visibility.Collapsed;
            SearchSplitter.Visibility = Visibility.Collapsed;
            SearchToggleBtn.Content = "搜索面板";
        }
        else
        {
            SearchPanel.Visibility = Visibility.Visible;
            SearchSplitter.Visibility = Visibility.Visible;
            SearchToggleBtn.Content = "收起面板";
        }
    }
        private void ToggleIndicatorBtn_Click(object sender, RoutedEventArgs e)
    {
        if (IndicatorPanel.Visibility == Visibility.Visible)
        {
            IndicatorPanel.Visibility = Visibility.Collapsed;
            ToggleIndicatorBtn.Content = "加载状态 ▼";
        }
        else
        {
            IndicatorPanel.Visibility = Visibility.Visible;
            ToggleIndicatorBtn.Content = "加载状态 ▲";
        }
    }
#endregion
}

/// <summary>
/// 项目列表显示行模型（匹配老系统 spGetProjectListByCondition_Result）
/// </summary>
public class ProjectListRow
{
    public int ProjectId { get; set; }
    public string ProjectNumber { get; set; } = "";
    public string Name { get; set; } = "";
    public short Status { get; set; }
    public string StatusText { get; set; } = "";
    /// <summary>当前流程节点名称（匹配老系统 NodeName）</summary>
    public string NodeName { get; set; } = "";
    public string ServiceTargetText { get; set; } = "";
    public string SalesUserName { get; set; } = "";
    public string ServiceTypeName { get; set; } = "";
    public DateTime? BeginTime { get; set; }
    public string PmUserName { get; set; } = "";
    public string AssistantUserName { get; set; } = "";
    /// <summary>报告修改状态文本（匹配老系统 ReportChange）</summary>
    public string ReportChangeText { get; set; } = "";

    public string? ServiceTargetIds { get; set; }
    public string? CustomerIds { get; set; }
    public int ContractId { get; set; }
    public int ServiceTypeId { get; set; }
    public int? PmuserId { get; set; }
    public string? AssistantUserIds { get; set; }
    public int? SalesUserId { get; set; }
    /// <summary>流程GUID，用于加载流程进度</summary>
    public string? TransationGuid { get; set; }
    /// <summary>论坛ID（匹配老系统 BBSFormID）</summary>
    public int? BbsFormId { get; set; }
    public ProjBaseInfo Model { get; set; } = null!;
}








