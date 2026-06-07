using DevExpress.Xpf.Bars;
using QQCPA.Data;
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
        // Data is loaded in constructor to match project convention.
        // Page_Loaded kept as hook for any future visual-tree-dependent init.
    }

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

            var displayList = projects.Select(p => new ProjectListRow
            {
                ProjectId = p.ProjectId,
                ProjectNumber = p.ProjectNumber ?? "",
                Name = p.Name ?? "",
                Status = p.Status,
                StatusText = GetStatusText(p.Status),
                ServiceTargetText = ResolveNames(p.ServiceTargetIds),
                SalesUserName = ResolveUserName(p.SalesUserId),
                ServiceTypeName = ResolveServiceType(p.ServiceTypeId),
                BeginTime = p.BeginTime,
                PmUserName = ResolveUserName(p.PmuserId),
                AssistantUserName = p.AssistantUserName ?? ResolveNames(p.AssistantUserIds),
                ServiceTargetIds = p.ServiceTargetIds,
                CustomerIds = p.CustomerIds,
                ContractId = p.ContractId,
                ServiceTypeId = p.ServiceTypeId,
                PmuserId = p.PmuserId,
                AssistantUserIds = p.AssistantUserIds,
                SalesUserId = p.SalesUserId,
                Model = p
            }).ToList();

            ProjectGrid.ItemsSource = displayList;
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

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        SearchTextBox.EditValue = null;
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

    private void CreateButton_Click(object sender, ItemClickEventArgs e)
    {
        var window = new ProjectWindow();
        window.Owner = Window.GetWindow(this);
        if (window.ShowDialog() == true)
            LoadData();
    }

    private void ModifyButton_Click(object sender, ItemClickEventArgs e)
    {
        OpenEditWindow();
    }

    private void DeleteButton_Click(object sender, ItemClickEventArgs e)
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

    private void ExportButton_Click(object sender, ItemClickEventArgs e)
    {
        // TODO: 导出功能待实现
        MessageBox.Show("导出功能开发中。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RefreshButton_Click(object sender, ItemClickEventArgs e) => LoadData();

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
    
    private void SearchToggleBtn_Click(object sender, ItemClickEventArgs e)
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
/// 项目列表显示行模型
/// </summary>
public class ProjectListRow
{
    public int ProjectId { get; set; }
    public string ProjectNumber { get; set; } = "";
    public string Name { get; set; } = "";
    public short Status { get; set; }
    public string StatusText { get; set; } = "";
    public string ServiceTargetText { get; set; } = "";
    public string SalesUserName { get; set; } = "";
    public string ServiceTypeName { get; set; } = "";
    public DateTime? BeginTime { get; set; }
    public string PmUserName { get; set; } = "";
    public string AssistantUserName { get; set; } = "";

    public string? ServiceTargetIds { get; set; }
    public string? CustomerIds { get; set; }
    public int ContractId { get; set; }
    public int ServiceTypeId { get; set; }
    public int? PmuserId { get; set; }
    public string? AssistantUserIds { get; set; }
    public int? SalesUserId { get; set; }
    public ProjBaseInfo Model { get; set; } = null!;
}









