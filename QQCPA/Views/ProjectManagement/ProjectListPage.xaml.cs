using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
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

    private List<SysInstitution> _institutions = new();
    private List<SysFileDictionary> _serviceTypes = new();
    private List<SysFileDictionary> _subServiceTypes = new();
    private List<SysUser> _users = new();
    private List<CustOrganization> _customers = new();
    private List<SysProjectDictionary> _workMethods = new();
    private List<SysOrganization> _organizations = new();
    private List<SysProjectDictionary> _projectDicts = new();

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
        DataCountText.Text = $"共 {count} 条记录";
    }

    #endregion

    #region 初始化搜索控件
    private void InitializeSearchControls()
    {
        try
        {
            _institutions = _db.SysInstitutions.OrderBy(i => i.Sort).ToList();
            InstitutionComboBox.ItemsSource = _institutions;

            _serviceTypes = _db.SysFileDictionaries
                .Where(d => d.FileType == "ServiceSystem")
                .OrderBy(d => d.Sort)
                .ToList();
            ServiceComboBox.ItemsSource = _serviceTypes;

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
            AssistantComboBox.ItemsSource = _users;
            SalesComboBox.ItemsSource = _users;

            _workMethods = _db.SysProjectDictionaries
                .Where(d => d.Service != null)
                .OrderBy(d => d.Sort)
                .ToList();
            WorkMethodComboBox.ItemsSource = _workMethods;
            WorkMethodComboBox.DisplayMember = "Name";
            WorkMethodComboBox.ValueMember = "ProjectDictionaryId";

            _organizations = _db.SysOrganizations.OrderBy(o => o.Name).ToList();
            _customers = _db.CustOrganizations.OrderBy(c => c.Name).ToList();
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
    private void LoadData()
    {
        try
        {
            var query = _db.ProjBaseInfos.AsQueryable();

            var searchText = SearchTextBox.Text?.Trim();
            if (!string.IsNullOrEmpty(searchText))
            {
                query = query.Where(p =>
                    (p.ProjectNumber != null && p.ProjectNumber.Contains(searchText)) ||
                    (p.Name != null && p.Name.Contains(searchText)));
            }

            var institutionId = InstitutionComboBox.EditValue;
            if (institutionId != null && institutionId is byte instId)
            {
                query = query.Where(p => p.InstitutionId == instId);
            }

            var serviceTypeId = ServiceComboBox.EditValue as int?;
            if (serviceTypeId.HasValue)
            {
                query = query.Where(p => p.ServiceTypeId == serviceTypeId.Value);
            }

            var annual = YearComboBox.EditValue as string;
            if (!string.IsNullOrEmpty(annual))
            {
                query = query.Where(p => p.Annual == annual);
            }

            var statusVal = StatusComboBox.EditValue as short?;
            if (statusVal.HasValue)
            {
                query = query.Where(p => p.Status == statusVal.Value);
            }

            var projNum = ProjectNumberTextBox.Text?.Trim();
            if (!string.IsNullOrEmpty(projNum))
            {
                query = query.Where(p => p.ProjectNumber != null && p.ProjectNumber.Contains(projNum));
            }

            var projName = ProjectNameTextBox.Text?.Trim();
            if (!string.IsNullOrEmpty(projName))
            {
                query = query.Where(p => p.Name != null && p.Name.Contains(projName));
            }

            var beginDate = BeginDatePicker.EditValue as DateTime?;
            if (beginDate.HasValue)
            {
                query = query.Where(p => p.BeginTime >= beginDate.Value);
            }

            var endDate = EndDatePicker.EditValue as DateTime?;
            if (endDate.HasValue)
            {
                query = query.Where(p => p.BeginTime <= endDate.Value);
            }

            var pmUserId = PMComboBox.EditValue as int?;
            if (pmUserId.HasValue)
            {
                query = query.Where(p => p.PmuserId == pmUserId.Value);
            }

            var salesUserId = SalesComboBox.EditValue as int?;
            if (salesUserId.HasValue)
            {
                query = query.Where(p => p.SalesUserId == salesUserId.Value);
            }

            var workMethod = WorkMethodComboBox.EditValue as short?;
            if (workMethod.HasValue)
            {
                query = query.Where(p => p.WorkMethod == workMethod.Value);
            }

            var projects = query.OrderByDescending(p => p.CreateTime).ToList();

            // 批量获取当前流程节点名称（匹配老系统 spGetProjectListByCondition 返回的 NodeName）
            var projectGuids = projects
                .Where(p => !string.IsNullOrEmpty(p.TransationGuid))
                .Select(p => p.TransationGuid)
                .ToList();
            var currentNodeNames = new Dictionary<string, string>();
            if (projectGuids.Count > 0)
            {
                var currentNodes = _db.FlowDealTransations
                    .Where(t => projectGuids.Contains(t.TransationGuid) && t.IsCurrentDeal == true)
                    .ToList();
                foreach (var node in currentNodes)
                {
                    if (!string.IsNullOrEmpty(node.TransationGuid))
                    {
                        var name = node.Node?.NodeName
                            ?? _db.FlowNodes.Where(n => n.NodeId == node.NodeId)
                                .Select(n => n.NodeName).FirstOrDefault()
                            ?? "";
                        currentNodeNames[node.TransationGuid] = name;
                    }
                }
            }

            // 批量获取是否有未完成的报告修改（匹配老系统 ReportChange）
            var projectIds = projects.Select(p => p.ProjectId).ToList();
            var pendingReportProjectIds = new HashSet<int>();
            if (projectIds.Count > 0)
            {
                // 查询状态不是"完成"的ProjSignReport关联的项目
                pendingReportProjectIds = _db.ProjSignReports
                    .Where(s => s.Status != 2 && s.Report != null && projectIds.Contains(s.Report.ProjectId))
                    .Select(s => s.Report.ProjectId)
                    .Distinct()
                    .ToHashSet();
            }

            var displayList = projects.Select(p => new ProjectListRow
            {
                ProjectId = p.ProjectId,
                ProjectNumber = p.ProjectNumber ?? "",
                Name = p.Name ?? "",
                Status = p.Status,
                StatusText = GetStatusText(p.Status),
                NodeName = p.TransationGuid != null && currentNodeNames.TryGetValue(p.TransationGuid, out var nodeName)
                    ? nodeName : "",
                ServiceTargetText = ResolveNames(p.ServiceTargetIds),
                SalesUserName = ResolveUserName(p.SalesUserId),
                ServiceTypeName = ResolveServiceType(p.ServiceTypeId),
                BeginTime = p.BeginTime,
                PmUserName = ResolveUserName(p.PmuserId),
                AssistantUserName = p.AssistantUserName ?? ResolveNames(p.AssistantUserIds),
                ReportChangeText = pendingReportProjectIds.Contains(p.ProjectId) ? "有修改" : "",
                ServiceTargetIds = p.ServiceTargetIds,
                CustomerIds = p.CustomerIds,
                ContractId = p.ContractId,
                ServiceTypeId = p.ServiceTypeId,
                PmuserId = p.PmuserId,
                AssistantUserIds = p.AssistantUserIds,
                SalesUserId = p.SalesUserId,
                TransationGuid = p.TransationGuid,
                BbsFormId = null,
                Model = p
            }).ToList();

            ProjectGrid.ItemsSource = displayList;
            UpdateDataCountText();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"加载项目列表失败: {ex.Message}`n`n{ex.InnerException?.Message}",
                "数据加载错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private string GetStatusText(short status)
    {
        try
        {
            var dict = _projectDicts.FirstOrDefault(d => d.ProjectDictionaryId == status);
            if (dict != null) return dict.Name;
            dict = _db.SysProjectDictionaries.FirstOrDefault(d => d.ProjectDictionaryId == status);
            if (dict != null) return dict.Name;
        }
        catch { }
        return status.ToString();
    }

    private string ResolveUserName(int? userId)
    {
        if (!userId.HasValue) return "";
        var user = _users.FirstOrDefault(u => u.UserId == userId.Value);
        return user?.Name ?? "";
    }

    private string ResolveNames(string? ids)
    {
        if (string.IsNullOrEmpty(ids)) return "";
        var parts = ids.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
        var names = new List<string>();
        foreach (var part in parts)
        {
            if (int.TryParse(part.Trim(), out var id))
            {
                var user = _users.FirstOrDefault(u => u.UserId == id);
                if (user != null) names.Add(user.Name);
            }
        }
        return string.Join(", ", names);
    }

    private string ResolveServiceType(int serviceTypeId)
    {
        var svc = _serviceTypes.FirstOrDefault(s => s.FileDictionaryId == serviceTypeId);
        return svc?.Name ?? "";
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
        // 启动项目流程（匹配老系统 StartButton_Click）
        var row = ProjectGrid.GetFocusedRow() as ProjectListRow;
        if (row == null)
        {
            MessageBox.Show("请选择要启动的项目。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        // 打开项目窗口进行流程启动操作
        var window = new ProjectWindow(row.Model);
        window.Owner = Window.GetWindow(this);
        window.ShowDialog();
        LoadData();
    }

    private void GotoButton_Click(object sender, RoutedEventArgs e)
    {
        // 流转项目（匹配老系统 GotoButton_Click）
        var row = ProjectGrid.GetFocusedRow() as ProjectListRow;
        if (row == null)
        {
            MessageBox.Show("请选择要流转的项目。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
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

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        // TODO: 导出功能待从老系统移植
        MessageBox.Show("导出功能开发中。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void PrintButton_Click(object sender, RoutedEventArgs e)
    {
        // 打印功能（匹配老系统 PrintButton_Click）
        MessageBox.Show("打印功能开发中。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        // 返回上一页（匹配老系统 BackButton_Click）
        var parentWindow = Window.GetWindow(this);
        parentWindow?.Close();
    }

    private void BBSButton_Click(object sender, RoutedEventArgs e)
    {
        // 打开项目论坛（匹配老系统 BBSButton_Click）
        var row = ProjectGrid.GetFocusedRow() as ProjectListRow;
        if (row == null)
        {
            MessageBox.Show("请先选择一个项目。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        // TODO: 打开论坛窗口
        MessageBox.Show("论坛功能开发中。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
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

        var window = new ProjectWindow(row.Model);
        window.Owner = Window.GetWindow(this);
        if (window.ShowDialog() == true)
            LoadData();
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









