using DevExpress.Xpf.Grid.Printing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using OfficeOpenXml;
using QQCPA.Models;
using QQCPA.Views.KnowledgeManagement;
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

    // 预计算查找字典（用于服务对象/客户ID→名称解析）
    private List<SysInstitution> _institutions = new();
    private List<SysFileDictionary> _serviceTypes = new();
    private List<SysFileDictionary> _subServiceTypes = new();
    private List<SysUser> _users = new();
    private List<CustOrganization> _customers = new();
    private List<SysProjectDictionary> _workMethods = new();
    private List<SysOrganization> _organizations = new();
    private List<SysProjectDictionary> _projectDicts = new();
    private List<string> _yearOptions = new();   // 年度多选下拉的全部选项（全选＝不筛选）

    // O(1) 查找字典：将 ID→名称 的解析从 O(n*m) 降为 O(1)
    private Dictionary<int, string> _userNameLookup = new();          // UserId → Name
    private Dictionary<int, string> _serviceTypeLookup = new();       // FileDictionaryId → Name
    private Dictionary<int, string> _subServiceTypeLookup = new();    // 子服务类型 FileDictionaryId → Name
    private Dictionary<int, string> _customerLookup = new();          // CustId → Name
    private Dictionary<short, string> _statusLookup = new();          // ProjectDictionaryId → Name

    private ProjectContextSwitcher? _switcher;
    private int _selectedProjectId;   // 右列当前显示的项目（0 = 无）
    private int _suppressFocusEvents;  // >0：忽略焦点事件（LoadData 赋值 ItemsSource 期间 DXGrid 的隐式聚焦首行）

    /// <summary>直测用只读视图（必须是 public：本仓没有 InternalsVisibleTo）。</summary>
    public ProjectRightColumn RightColumnForTest => RightColumn;

    /// <summary>直测用只读视图（同上）：直测要能设置焦点行，从而驱动 FocusedRowChanged 这条真实路径。</summary>
    public DevExpress.Xpf.Grid.GridControl ProjectGridForTest => ProjectGrid;

    /// <summary>搜索面板展开宽度：没拖过 Splitter 时用这个（老系统查询面板的量级）。</summary>
    private const double SearchPanelDefaultWidth = 300;

    /// <summary>表头全选框的三态显示（false=空 / true=全勾 / null=部分勾）。
    /// 表头 CheckBox 在 HeaderTemplate 里，拿不到控件字段，三态经此 DP 单向推送（设计 2026-09-24）。</summary>
    public static readonly DependencyProperty SelectAllStateProperty = DependencyProperty.Register(
        "SelectAllState", typeof(bool?), typeof(ProjectListPage),
        new PropertyMetadata(false));

    public bool? SelectAllState
    {
        get => (bool?)GetValue(SelectAllStateProperty);
        private set => SetValue(SelectAllStateProperty, value);
    }

    /// <summary>直测用只读视图（必须是 public：本仓没有 InternalsVisibleTo）。</summary>
    public System.Windows.Controls.ScrollViewer SearchPanelForTest => SearchPanel;

    /// <summary>直测用只读视图（同上）：钉搜索面板列的宽度随显隐切换。</summary>
    public System.Windows.Controls.ColumnDefinition SearchColumnForTest => SearchColumn;

    public ProjectListPage()
    {
        InitializeComponent();
        InitializeSearchControls();
        // 先接好右列再接数据。顺序理由（spec §6）：LoadData 回填 ItemsSource 会引发焦点事件，
        // 其 handler 直接解引用切换器。**实测这个顺序不是可观测的失败点**：LoadData 在赋值
        // ItemsSource 之前就 await，续体总在构造器返回之后才跑，故两种顺序都绿——保留它是因为
        // 语义上「右列先就绪」才对，而不是因为有一个现在能红的测试。
        InitRightColumn();
        LoadData();
    }

    /// <summary>右列接线（spec 2026-09-19B §6）。切换到某项目由宿主注入：
    /// activate 走共用控件，deactivate 释放当前项目。两者都在 UI 线程上被调用
    /// （FocusedRowChanged / Page_Loaded 本就在 UI 线程），切换器因此把整条链留在 UI 上下文（§4.5）。</summary>
    private void InitRightColumn()
    {
        RightColumn.SetChatAvailable(true, "");
        RightColumn.SelectChatTab();                             // 需求：点一行项目默认打开「群聊」
        RightColumn.ChatLoadMode = ChatLoadMode.EagerOnSelect;   // 决策 D1：选中即加载
        RightColumn.CanManageResolver = () => CanManageProjectFiles;
        // 报告/修改文件夹的群成员上传权限：项目状态取当前选中行
        RightColumn.FilePanel.ProjectStatusResolver =
            () => (ProjectGrid.GetFocusedRow() as ProjectListRow)?.Status;
        _switcher = new ProjectContextSwitcher(
            activate: ActivateProjectAsync,
            deactivate: _ => RightColumn.CloseAsync());
    }

    /// <summary>文件面板写权限：用行上已有的 Status（无需为右列触发 Model 懒加载，spec §6.5）。</summary>
    private bool CanManageProjectFiles =>
        ProjectGrid.GetFocusedRow() is ProjectListRow row
        && ProjectFilePermission.CanManage(_db, row.Status, Session.CurrentModuleId + "001");

    private Task ActivateProjectAsync(int projectId)
    {
        var name = (ProjectGrid.ItemsSource as IEnumerable<ProjectListRow>)
            ?.FirstOrDefault(r => r.ProjectId == projectId)?.Name ?? "";
        return RightColumn.SelectProjectAsync(projectId, name);
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        SetToolbar();
        // spec 2026-09-19B §6.6：页面被卸载又重新可见时保持一致。
        // 刻意不挂 Unloaded 退群：DXTabControl 切页签会卸载内容，挂上去会反复入退群。
        if (_selectedProjectId > 0)
            _ = _switcher!.SelectAsync(_selectedProjectId);   // 同项目被去重吸收，不重载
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
            InstitutionComboBox.DisplayMember = "Name";
            InstitutionComboBox.ValueMember = "InstitutionId";
            InstitutionComboBox.ItemsSource = _institutions;

            // 服务体系字典按层级取，与 ProjectWindow 及老系统 ProjectListPage 一致
            // （老系统 ServiceComboBox 绑 ServiceSystemLevel2）。此前取全量后按 Sort 排序，
            // 把一级分类（鉴证业务）、三级、四级节点和服务类型混在同一个下拉里。
            _serviceTypes = _db.SysFileDictionaries
                .Where(d => d.FileType == "ServiceSystem" && d.Level == 2)
                .OrderBy(d => d.Sort)
                .ToList();
            ServiceComboBox.ItemsSource = _serviceTypes;
            ServiceComboBox.DisplayMember = "Name";
            ServiceComboBox.ValueMember = "FileDictionaryId";

            // 年度下拉展示数据中实际出现的所有年度（此前写死「今年-5 到 +9」，
            // 更早的项目无法筛选）。倒序，最新年度在前。
            _yearOptions = _db.ProjBaseInfos
                .Where(p => p.Annual != null && p.Annual != "")
                .Select(p => p.Annual)
                .Distinct()
                .OrderByDescending(y => y)
                .ToList();
            YearComboBox.ItemsSource = _yearOptions;
            YearComboBox.UnselectAllItems();
            // 年度多选：未勾选任何年份＝不筛选，显示全部项目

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
            // 子服务类型名称：Level 2 的直接子节点（按 ParentID 取，21 行 Level 为空的历史数据才算得进来）
            var level2Ids = _serviceTypes.Select(s => s.FileDictionaryId).ToList();
            _subServiceTypeLookup = _db.SysFileDictionaries.AsNoTracking()
                .Where(d => d.FileType == "ServiceSystem"
                            && d.ParentId != null && level2Ids.Contains(d.ParentId.Value)
                            && !string.IsNullOrEmpty(d.Name))
                .GroupBy(d => d.FileDictionaryId).Select(g => g.First())
                .ToDictionary(d => d.FileDictionaryId, d => d.Name!);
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
    /// 异步加载项目列表数据（全量加载 + 虚拟化版）：
    /// - 单次全量投影查询（无 Take），一次加载全部数据，显示由 GridControl 行虚拟化负责
    /// - 辅助查询并行：流程状态元数据（按列表 GUID 过滤）+ 报告修改次数（独立 DbContext 安全并行）
    /// - ID→名称解析：预计算字典 O(1) 查找，替代逐行 O(n) 线性搜索
    /// - UI 线程不阻塞，加载期间界面保持响应
    /// </summary>
    private async void LoadData()
    {
        try
        {
            // 加载期间屏蔽焦点事件：赋值 ItemsSource 会让 DXGrid **隐式聚焦首行**（实测），
            // 若不屏蔽，首行的焦点事件会把右列直接打开并（EagerOnSelect 下）替首行项目入群——
            // 与 spec §6.1「初始不自动选中任何行 → 右列折叠，不依赖 DXGrid 是否隐式聚焦首行」相反，
            // 也让 §6.4 的 `FocusedRowHandle = -1` 复位永远轮不到（_selectedProjectId 已被写成首行）。
            // 用计数而非 bool：LoadData 可重入（连点两次「刷新」），第二次的赋值不能被第一次的恢复放开屏蔽。
            _suppressFocusEvents++;
            BusyIndicator.Visibility = Visibility.Visible;

            // 报告修改次数与主查询并行（独立 DbContext 安全并行）。
            // 节点名称必须按本列表出现的 GUID 过滤，故等投影拿完后再启动（见下）。
            var reportChangeCountsTask = Task.Run(() => LoadReportChangeCounts());

            // 主查询：一次全量投影（无 Take，显示全部数据）
            var filtered = BuildFilterQuery(_db.ProjBaseInfos.AsNoTracking());
            var projections = await filtered
                .OrderByDescending(p => p.CreateTime)
                .Select(p => new
                {
                    p.ProjectId,
                    p.ProjectNumber,
                    p.Name,
                    p.Status,
                    p.TransationGuid,
                    p.ServiceTypeId,
                    p.SubServiceTypeId,
                    p.SalesUserId,
                    p.PmuserId,
                    p.AssistantUserIds,
                    p.ServiceTargetIds,
                    p.CustomerIds,
                    p.ContractId,
                    p.BeginTime
                })
                .ToListAsync();

            // 流程状态：只查本列表出现的 GUID（open 当前行 + 是否曾有任何流转行）
            var nodeNamesTask = Task.Run(() => LoadNodeNames(
                projections.Select(p => p.TransationGuid)));

            await Task.WhenAll(nodeNamesTask, reportChangeCountsTask);

            if (projections.Count == 0)
            {
                ProjectGrid.ItemsSource = null;
                DataCountText.Text = "共 0 条记录";
                BusyIndicator.Visibility = Visibility.Collapsed;
                UpdateSelectAllState();
                return;
            }

            var nodeNames = nodeNamesTask.Result;
            var reportChangeCounts = reportChangeCountsTask.Result;

            // 勾选门禁（老系统 StatusIsEnable 转换器）：仅「未开始」状态可勾
            var notStartValue = DataConfigModel.Instance.ProjectStatus
                .GetValueOrDefault("NotStart")?.DatabaseValue;

            // 内存中映射为显示行（ID→名称解析通过 O(1) 字典完成）
            var displayList = projections.Select(p => new ProjectListRow
            {
                ProjectId = p.ProjectId,
                ProjectNumber = p.ProjectNumber ?? "",
                Name = p.Name ?? "",
                Status = p.Status,
                // 状态列：流程优先、状态兜底（设计 2026-11-16 §1）。
                // Status 原值仍原样保留在行上：勾选门禁/删除管控不反解显示文本。
                StatusText = ResolveStatusText(p.Status, p.TransationGuid, nodeNames),
                CanSelect = notStartValue != null && p.Status == notStartValue.Value,
                NodeName = ResolveOpenNodeName(p.TransationGuid, nodeNames),
                ServiceTargetText = LookupNames(p.ServiceTargetIds),
                SalesUserName = LookupUser(p.SalesUserId),
                ServiceTypeName = LookupServiceType(p.ServiceTypeId),
                SubServiceTypeName = LookupSubServiceType(p.SubServiceTypeId),
                BeginTime = p.BeginTime,
                PmUserName = LookupUser(p.PmuserId),
                AssistantUserName = LookupNames(p.AssistantUserIds),
                ReportChangeText = ReportRules.FormatReportChange(
                    reportChangeCounts.GetValueOrDefault(p.ProjectId)),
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

            ProjectGrid.ItemsSource = displayList;
            UpdateDataCountText();
            UpdateSelectAllState();
            BusyIndicator.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            BusyIndicator.Visibility = Visibility.Collapsed;
            MessageBox.Show($"加载项目列表失败: {ex.Message}\n{ex.InnerException?.Message}",
                "数据加载错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            // 先解开屏蔽、再恢复（顺序要紧）：恢复路径**自己**要按记住的项目聚焦，
            // 那次显式聚焦必须照常驱动右列，故屏蔽不能带进 RestoreRightColumnAfterReload。
            // 与 try 开头的 `_suppressFocusEvents++` 严格配对（RestoreRightColumnAfterReload 仅此一个调用点）。
            // 严格地说，「恢复路径不被抑制」只对**最后完成的那一次**调用成立：`LoadData` 可重入
            //（连点两次「刷新」），被取代的那次会在计数仍 ≥ 1 时跑到这里 —— 它的显式聚焦会被屏蔽。
            // 最终状态仍总是由那次未被抑制的恢复确立，故结论不变；这里只是把话说准。
            _suppressFocusEvents = Math.Max(0, _suppressFocusEvents - 1);
            RestoreRightColumnAfterReload();
        }
    }

    /// <summary>重载后恢复右列（spec 2026-09-19B §6.4）：行仍在则重新聚焦
    /// （同项目被切换器去重 → 零重载、不闪，§6.3），行已消失则关闭右列。
    /// 额外重拉一次文件清单：页面级「刷新」/搜索/从编辑窗返回都走这里，
    /// 否则用户按下「刷新」而右列纹丝不动，是明显的期望落差。</summary>
    private void RestoreRightColumnAfterReload()
    {
        var rows = (ProjectGrid.ItemsSource as IEnumerable<ProjectListRow>)?.ToList();
        var index = _selectedProjectId > 0 && rows != null
            ? rows.FindIndex(r => r.ProjectId == _selectedProjectId)
            : -1;

        if (index >= 0)
        {
            // 「列表索引 → 行句柄」后聚焦。**本仓此前没有任何按行聚焦的先例**，故此处只能靠编译期确认：
            // DevExpress 26.1 上 ProjectGridView（TableView）与 ProjectGridView.DataControl
            // （DataControlBase）都**没有** GetRowHandleByListIndex（两者均实测 CS1061），
            // 可用的只有 GridControl 上的同名方法。
            // 注意不能用「行句柄 == 列表索引」代替：用户对列排序后二者不再相同。
            ProjectGridView.FocusedRowHandle = ProjectGrid.GetRowHandleByListIndex(index);
            _ = RightColumn.FilePanel.RefreshAsync();
        }
        else
        {
            // 首次加载走的就是这一支：加载期的隐式聚焦被 _suppressFocusEvents 屏蔽，故
            // `_selectedProjectId` 此刻仍是 0 → 这行复位**真的会执行**，把「谁都没选」变成确定状态
            // （spec §6.1 的原意：不依赖 DXGrid 是否隐式聚焦首行）。
            // 行已消失（被删除/被搜索滤掉）时同样走这里 → 关闭右列（spec §6.4 第 3 条）。
            ProjectGridView.FocusedRowHandle = -1;
            _selectedProjectId = 0;
            SetRightColumnVisible(false);
            _ = _switcher!.CloseAsync();
        }
    }

    /// <summary>右列的显示/隐藏（spec §6.1）。列宽与可见性**一起**切：
    /// 列宽归宿主（§4.1），而固定列不会因为子元素 Collapsed 而消失——不一起归零的话，
    /// 未选中行时表格仍被挖走 300px（实测：列宽 1600→1300）。
    /// 只在**状态真的变化**时写列宽：换行时可见性会被重复设成 Visible，若无条件写回 300，
    /// 用户拖出来的宽度每换一行就被打回原形。</summary>
    private void SetRightColumnVisible(bool visible)
    {
        var changed = (RightColumn.Visibility == Visibility.Visible) != visible;
        RightSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        RightColumn.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!changed) return;
        RightColumnDefinition.Width = visible ? new GridLength(300) : new GridLength(0);
        RightColumnDefinition.MinWidth = visible ? 220 : 0;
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

        // 子服务类型此前只填下拉、不进查询（死控件）；按项目级 Proj_BaseInfo.SubServiceTypeID 接通
        var subServiceTypeId = SubServiceComboBox.EditValue as int?;
        if (subServiceTypeId.HasValue)
            query = query.Where(p => p.SubServiceTypeId == subServiceTypeId.Value);

        // 年度多选：勾选若干年份时走 IN；未勾选或勾选全部等价于不筛选
        var annuals = YearComboBox.SelectedItems?.OfType<string>().ToList() ?? new List<string>();
        if (annuals.Count > 0 && annuals.Count < _yearOptions.Count)
            query = query.Where(p => p.Annual != null && annuals.Contains(p.Annual));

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
    /// 同步加载流程状态元数据（独立 DbContext，可安全并行）。只查本列表出现的 GUID：
    /// 避免把全表流转记录拉进内存（EF Core 9 对 Contains 走 OPENJSON，不受 2100 参数限制）。
    ///
    /// 每个 GUID 返回：
    /// - OpenNodeName = open 当前行（<c>IsCurrentDeal &amp;&amp; CompleteTime == null</c>）的节点名；
    ///   无 open 行为 null。多个 open 行取最新 CreateTime、再按 TransationID，消除旧字典的随机覆盖。
    /// - IsTerminal = open 行的 Node.NextNode 为空或仅含 0（终端节点）
    /// - HasHistory = 该 GUID 存在任何流转行（含已办结历史）
    /// </summary>
    private Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)> LoadNodeNames(
        IEnumerable<string?> transationGuids)
    {
        var result = new Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)>();

        var guids = transationGuids
            .Where(g => !string.IsNullOrEmpty(g))
            .Select(g => g!)
            .Distinct()
            .ToList();
        if (guids.Count == 0) return result;

        using var db = new SageLightDbContext();

        var openRows = db.FlowDealTransations
            .AsNoTracking()
            .Where(t => t.TransationGuid != null && guids.Contains(t.TransationGuid)
                        && t.IsCurrentDeal && t.CompleteTime == null)
            .Select(t => new
            {
                t.TransationGuid,
                t.NodeId,
                t.CreateTime,
                t.TransationId,
                NodeName = t.Node != null ? t.Node.NodeName : null,
                NextNode = t.Node != null ? t.Node.NextNode : null
            })
            .ToList();

        // Node 导航缺失（NodeID 为空/孤儿）时回退查节点名与 NextNode（与旧实现同款兜底）
        var missingNodeIds = openRows
            .Where(r => string.IsNullOrEmpty(r.NodeName) && r.NodeId.HasValue)
            .Select(r => r.NodeId!.Value)
            .Distinct()
            .ToList();
        var nodeFallback = new Dictionary<int, (string? NodeName, string? NextNode)>();
        if (missingNodeIds.Count > 0)
        {
            var nodes = db.FlowNodes
                .AsNoTracking()
                .Where(n => missingNodeIds.Contains(n.NodeId))
                .Select(n => new { n.NodeId, n.NodeName, n.NextNode })
                .ToList();
            foreach (var n in nodes)
                nodeFallback[n.NodeId] = (n.NodeName, n.NextNode);
        }

        // 有任意流转行（含已办结）的 GUID
        var hasHistory = db.FlowDealTransations
            .AsNoTracking()
            .Where(t => t.TransationGuid != null && guids.Contains(t.TransationGuid))
            .Select(t => t.TransationGuid!)
            .Distinct()
            .ToList();

        var latestOpen = openRows
            .GroupBy(r => r.TransationGuid!)
            .Select(g => g
                .OrderByDescending(r => r.CreateTime)
                .ThenByDescending(r => r.TransationId)
                .First());

        foreach (var row in latestOpen)
        {
            var nodeName = row.NodeName;
            string? nextNode = row.NextNode;
            if (string.IsNullOrEmpty(nodeName) && row.NodeId.HasValue
                && nodeFallback.TryGetValue(row.NodeId.Value, out var fb))
            {
                nodeName = fb.NodeName;
                nextNode = fb.NextNode;
            }
            // openNodeName 非 null 表示「有 open 当前行」；节点名缺失给空串，不伪装成无 open
            result[row.TransationGuid!] = (nodeName ?? "", IsTerminalNode(nextNode), true);
        }

        // 只有历史、无 open 当前行：HasHistory=true（分类器据此判「已结束」）
        foreach (var guid in hasHistory)
        {
            if (!result.ContainsKey(guid))
                result[guid] = (null, false, true);
        }

        return result;
    }

    /// <summary>终端节点判定：NextNode 为空或仅含 0（多个编号用逗号分隔）。</summary>
    private static bool IsTerminalNode(string? nextNode)
    {
        if (string.IsNullOrWhiteSpace(nextNode)) return true;
        return nextNode
            .Split(',')
            .Select(part => part.Trim())
            .Where(part => part.Length > 0)
            .All(part => part == "0");
    }

    /// <summary>「状态」列显示文本：流程优先、状态兜底（设计 2026-11-16 §1）。
    /// 注意删除管控与勾选门禁仍使用行上的真实 Status，不得反解本方法的显示文本。</summary>
    private string ResolveStatusText(
        short status,
        string? transationGuid,
        Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)> nodeNames)
    {
        var flow = transationGuid != null && nodeNames.TryGetValue(transationGuid, out var info)
            ? info
            : (OpenNodeName: (string?)null, IsTerminal: false, HasHistory: false);
        return FlowStatusResolver.Resolve(
            status, flow.OpenNodeName, flow.IsTerminal, flow.HasHistory, LookupStatus);
    }

    /// <summary>open 当前行的节点名（列表「节点」列已删，值仍保留供导出等使用）；无 open 行为空串。</summary>
    private static string ResolveOpenNodeName(
        string? transationGuid,
        Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)> nodeNames)
        => transationGuid != null && nodeNames.TryGetValue(transationGuid, out var info)
            ? info.OpenNodeName ?? ""
            : "";

    /// <summary>
    /// 同步加载每个项目的报告修改次数（独立 DbContext，可安全并行）。
    /// 匹配老系统 GetReportChangeCount：统计全部 Proj_SignReport，
    /// 不再用 Status != 2 猜“待处理”（真实状态值是 90/92/93/94/95/96）。
    /// </summary>
    private Dictionary<int, int> LoadReportChangeCounts()
    {
        using var db = new SageLightDbContext();
        return ReportModificationService.CountByProject(db);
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
    /// 子服务类型 → 名称（O(1) 查找）。可空：老项目该列一律为 NULL（本列 2026-09-28 才加），
    /// 此时返回空串，行上不显示。
    /// </summary>
    private string LookupSubServiceType(int? subServiceTypeId)
    {
        return subServiceTypeId.HasValue
            && _subServiceTypeLookup.TryGetValue(subServiceTypeId.Value, out var name)
                ? name : "";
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
        YearComboBox.UnselectAllItems();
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
        if (ProjectWindowLauncher.Open(Window.GetWindow(this), null) == true)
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
        ProjectWindowLauncher.Open(Window.GetWindow(this), row.Model);
        LoadData();
    }

    private void GotoButton_Click(object sender, RoutedEventArgs e)
    {
        var row = GetSelectedRow();
        if (row == null) return;
        ProjectWindowLauncher.Open(Window.GetWindow(this), row.Model);
        LoadData();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        // 取消按钮在列表页默认禁用，在ProjectWindow中使用
        // 匹配老系统逻辑
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e) => DeleteSelectedOrFocused();

    #region 第一列勾选框（批量删除）

    /// <summary>删除确认缝：生产 = Yes/No 消息框；直测注入桩（同 ProjectWindowLauncher 缝的模式）。
    /// 参数 = 确认消息，返回 = 是否继续删除。</summary>
    public static Func<string, bool> ConfirmDelete { get; set; } = msg =>
        MessageBox.Show(msg, "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question)
            == MessageBoxResult.Yes;

    /// <summary>提示框缝（删除被拒 / 删除失败等非确认提示）：直测注入桩。</summary>
    public static Action<string> ShowDeleteNotice { get; set; } = msg =>
        MessageBox.Show(msg, "提示", MessageBoxButton.OK, MessageBoxImage.Information);

    /// <summary>删除入口（DeleteButton_Click 与直测同路，设计 2026-09-24）：
    /// 有勾选行 → 批量删勾选行，确认框明确列出全部将删项目（修正老系统「确认框只报焦点行、
    /// 勾选行被静默连带删」的误删隐患）；无勾选 → 回退焦点行，沿用老系统工具栏门禁
    /// （SageLight ProjectToolbar_ToolbarAction：未开始/进行中可删，其余拒绝）。</summary>
    public void DeleteSelectedOrFocused()
    {
        var selected = GridRowsSnapshot().Where(r => r.IsSelected).ToList();
        if (selected.Count > 0)
        {
            DeleteProjects(selected);
            return;
        }

        if (ProjectGrid.GetFocusedRow() is not ProjectListRow row)
        {
            ShowDeleteNotice("请选择要删除的项目。");
            return;
        }
        var ps = DataConfigModel.Instance.ProjectStatus;
        var notStart = ps.GetValueOrDefault("NotStart")?.DatabaseValue;
        var process = ps.GetValueOrDefault("Process")?.DatabaseValue;
        var allowed = (notStart != null && row.Status == notStart.Value)
                   || (process != null && row.Status == process.Value);
        if (!allowed)
        {
            ShowDeleteNotice($"项目 \"{row.Name}\" 当前状态为「{row.StatusText}」，不允许删除。");
            return;
        }
        DeleteProjects(new List<ProjectListRow> { row });
    }

    /// <summary>批量删除（走老系统同款存储过程）：spDeleteProjectByProjectID 在事务内删
    /// Proj_ReportInfo + Proj_BaseInfo，外键冲突回滚返回 0（不抛异常，比裸 EF 硬删对子表引用友好）。
    /// 老系统工具栏路径即传 @ProjectID=0 + CSV 列表（ProjectDomainService.DeleteProjectByID:125）。</summary>
    private void DeleteProjects(List<ProjectListRow> targets)
    {
        var names = string.Join("、", targets.Select(t => t.Name));
        if (!ConfirmDelete($"确认删除 {targets.Count} 个项目：{names}？")) return;
        try
        {
            // SP 删除后项目行已不在库里，之后无法再查 ContractId，先快照。
            var deleted = targets
                .Select(t => new { t.ProjectId, t.ContractId })
                .ToList();

            var csv = string.Join(",", targets.Select(t => t.ProjectId));
            var ret = new SqlParameter("@Return", System.Data.SqlDbType.Bit)
                { Direction = System.Data.ParameterDirection.Output };
            _db.Database.ExecuteSqlRaw(
                "EXEC spDeleteProjectByProjectID @ProjectID = 0, @ProjectIDStr = @ProjectIDStr, @Return = @Return OUTPUT",
                new SqlParameter("@ProjectIDStr", csv), ret);
            if (ret.Value is not true)
            {
                ShowDeleteNotice("删除失败：项目存在关联数据（合同/流程等），无法删除。");
                return;
            }

            // 与 ProjectWindow 删除同规则：清理不再被任何项目引用、且无财务数据的自动合同。
            using (var tx = _db.Database.BeginTransaction())
            {
                foreach (var t in deleted)
                {
                    if (t.ContractId <= 0) continue;
                    ProjectContractService.TryDeleteOrphanAutoContract(
                        t.ContractId, t.ProjectId, _db);
                }
                tx.Commit();
            }

            UserAuditLogService.WriteExplicit("项目信息", "删除", "项目",
                $"{names}（{targets.Count} 个）");

            LoadData();
        }
        catch (Exception ex)
        {
            ShowDeleteNotice($"删除失败: {ex.Message}");
        }
    }

    /// <summary>表头全选点击：有未勾的可勾行 → 全勾；否则全清。只动 CanSelect 行（不可勾行保持不动）。
    /// 状态驱动而非差量驱动——真实点击（IsChecked 已翻转）与直测 RaiseEvent（未翻转）都成立。</summary>
    private void SelectAllCheckBox_Click(object sender, RoutedEventArgs e)
    {
        var selectable = GridRowsSnapshot().Where(r => r.CanSelect).ToList();
        var target = selectable.Any(r => !r.IsSelected);
        foreach (var row in selectable)
            row.IsSelected = target;
        UpdateSelectAllState();
    }

    /// <summary>行勾选状态变化（用户点击或绑定回推）→ 刷新表头三态。</summary>
    private void RowCheckBox_StateChanged(object sender, RoutedEventArgs e) => UpdateSelectAllState();

    /// <summary>表头全选框三态刷新：无可勾行=空；部分勾=不定(null)；全勾=勾。
    /// 点击无候选行时是安全空操作（target=false → 无行可改 → 状态复位 false），故无需禁用表头。</summary>
    private void UpdateSelectAllState()
    {
        var selectable = GridRowsSnapshot().Where(r => r.CanSelect).ToList();
        var checkedCount = selectable.Count(r => r.IsSelected);
        SelectAllState = selectable.Count == 0 || checkedCount == 0
            ? false
            : checkedCount == selectable.Count ? true : null;
    }

    /// <summary>当前行快照（ItemsSource 为 null 时给空表，表头三态刷新不炸）。</summary>
    private List<ProjectListRow> GridRowsSnapshot() =>
        (ProjectGrid.ItemsSource as IEnumerable<ProjectListRow>)?.ToList() ?? new List<ProjectListRow>();

    #endregion

    #region 项目列表导出字段元数据

    /// <summary>导出单列定义：Key 为稳定字段标识（勾选对话框/测试按它映射），
    /// Header 为 xlsx 表头文本，ValueSelector 从 <see cref="ProjectExportRow"/> 取单元格值。</summary>
    private sealed class ProjectExportColumn
    {
        public ProjectExportColumn(
            string key, string header, Func<ProjectExportRow, object> valueSelector)
        {
            Key = key ?? throw new ArgumentNullException(nameof(key));
            Header = header ?? string.Empty;
            ValueSelector = valueSelector ?? throw new ArgumentNullException(nameof(valueSelector));
        }

        public string Key { get; }

        public string Header { get; }

        public Func<ProjectExportRow, object> ValueSelector { get; }
    }

    /// <summary>导出用行模型：把查询投影与依赖上下文字典/流程事实的名称与状态文本预先算好，
    /// 让静态列元数据只做纯取值。</summary>
    private sealed class ProjectExportRow
    {
        /// <summary>「状态」列文本：与列表界面同一路径（ResolveStatusText → FlowStatusResolver）。</summary>
        public string StatusText { get; init; } = "";
        public string ProjectNumber { get; init; } = "";
        public string Name { get; init; } = "";
        public string SalesUserName { get; init; } = "";
        public string ServiceTypeName { get; init; } = "";
        public string SubServiceTypeName { get; init; } = "";
        public DateTime? BeginTime { get; init; }
        public string PmUserName { get; init; } = "";
        public string AssistantUserName { get; init; } = "";
        public decimal Receiveable { get; init; }
        public decimal HasReceived { get; init; }
    }

    /// <summary>
    /// 项目列表导出列元数据，顺序 = 原硬编码 11 列顺序：
    /// 状态/项目编号/项目名称/业务人员/服务类型/子服务类型/开始时间/项目经理/项目助理/应收/已收。
    /// 勾选对话框、导出标题/数据行与测试都复用这份定义。
    /// </summary>
    private static readonly IReadOnlyList<ProjectExportColumn> ExportColumns = new[]
    {
        new ProjectExportColumn("FlowStatus", "状态", r => r.StatusText),
        new ProjectExportColumn("ProjectNumber", "项目编号", r => r.ProjectNumber),
        new ProjectExportColumn("Name", "项目名称", r => r.Name),
        new ProjectExportColumn("Sales", "业务人员", r => r.SalesUserName),
        new ProjectExportColumn("ServiceType", "服务类型", r => r.ServiceTypeName),
        new ProjectExportColumn("SubServiceType", "子服务类型", r => r.SubServiceTypeName),
        new ProjectExportColumn("BeginTime", "开始时间", r => r.BeginTime?.ToString("yyyy-MM-dd")),
        new ProjectExportColumn("ProjectManager", "项目经理", r => r.PmUserName),
        new ProjectExportColumn("Assistant", "项目助理", r => r.AssistantUserName),
        new ProjectExportColumn("Receiveable", "应收（元）", r => r.Receiveable),
        new ProjectExportColumn("HasReceived", "已收（元）", r => r.HasReceived)
    };

    /// <summary>按勾选字段过滤列（输出顺序以元数据为准，与 selectedKeys 传入顺序无关）。</summary>
    private static IReadOnlyList<ProjectExportColumn> FilterExportColumns(
        IReadOnlyList<string> selectedKeys)
    {
        ArgumentNullException.ThrowIfNull(selectedKeys);
        var selected = new HashSet<string>(selectedKeys, StringComparer.Ordinal);
        return ExportColumns.Where(c => selected.Contains(c.Key)).ToList();
    }

    /// <summary>按勾选字段构造表头。未知/重复键被忽略；全为未知键时返回空数组
    /// （调用方按 M2 语义提示「至少选择一个字段」并中止）。</summary>
    private static string[] BuildExportHeaders(IReadOnlyList<string> selectedKeys)
        => FilterExportColumns(selectedKeys).Select(c => c.Header).ToArray();

    /// <summary>构造字段勾选对话框选项（11 项默认全选，无锁定必选列）。</summary>
    private static IReadOnlyList<ExportFieldOption> BuildExportFieldOptions()
        => ExportColumns.Select(c => new ExportFieldOption(c.Key, c.Header)).ToList();

    /// <summary>弹通用字段勾选对话框，返回勾选 keys；取消返回 null。
    /// Owner 不能用 Application.MainWindow（可能是已关闭的登录窗），沿用 PickOwnerWindow 惯例。</summary>
    private static IReadOnlyList<string>? ShowExportFieldSelectionDialog()
    {
        var window = new ExportFieldSelectionWindow(BuildExportFieldOptions(), "选择导出字段");
        window.Owner = ProgressDialog.PickOwnerWindow(
            Application.Current?.Windows?.OfType<Window>() ?? Enumerable.Empty<Window>());

        return window.ShowDialog() == true ? window.GetSelectedKeys() : null;
    }

    #endregion

    /// <summary>
    /// 导出项目列表（复刻老系统 ProjectDomainService.ExportProjectExcelFile + spGetProjectListByConditionExportFile）：
    /// 列 = 状态/项目编号/项目名称/业务人员/服务类型/子服务类型/开始时间/项目经理/项目助理/应收（元）/已收（元）。
    /// 导出前弹字段勾选（11 项默认全选）；「状态」列取值与界面一致（流程优先、状态兜底）。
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
                    // 流程状态列需要与列表界面同一数据源（设计 2026-11-16 §1）
                    p.TransationGuid,
                    p.ServiceTypeId,
                    p.SubServiceTypeId,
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

            // 导出前字段勾选：取消 → 中止；全不选按取消处理（与 GridExportHelper 的 M2 语义一致）
            var selectedKeys = ShowExportFieldSelectionDialog();
            if (selectedKeys == null)
                return;
            var columns = FilterExportColumns(selectedKeys);
            if (columns.Count == 0)
            {
                // 全不选按取消处理（与 GridExportHelper 的 M2 语义一致）；防御未知键同样不产出空表。
                MessageBox.Show("至少选择一个字段", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // 流程事实：与列表 LoadData 共用 LoadNodeNames（open 当前行节点名/终端/HasHistory）。
            // 仅勾选「状态」列时才需要；未勾选时跳过两笔流程查询，状态文本也不会被取值。
            var needStatus = columns.Any(c => c.Key == "FlowStatus");
            var nodeNames = needStatus
                ? LoadNodeNames(projections.Select(p => p.TransationGuid))
                : new Dictionary<string, (string? OpenNodeName, bool IsTerminal, bool HasHistory)>();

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

            // 名称/状态文本在写单元格前一次性解析（静态列元数据只做取值）
            var exportRows = projections.Select(p => new ProjectExportRow
            {
                StatusText = needStatus
                    ? ResolveStatusText(p.Status, p.TransationGuid, nodeNames)
                    : "",
                ProjectNumber = p.ProjectNumber ?? "",
                Name = p.Name ?? "",
                SalesUserName = LookupUser(p.SalesUserId),
                ServiceTypeName = LookupServiceType(p.ServiceTypeId),
                SubServiceTypeName = LookupSubServiceType(p.SubServiceTypeId),
                BeginTime = p.BeginTime,
                PmUserName = LookupUser(p.PmuserId),
                AssistantUserName = LookupNames(p.AssistantUserIds),
                Receiveable = p.ContractId > 0 && receiveableMap.TryGetValue(p.ContractId, out var ra) ? ra : 0m,
                HasReceived = p.ContractId > 0 && hasReceivedMap.TryGetValue(p.ContractId, out var hr) ? hr : 0m
            }).ToList();

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            var dir = Path.Combine(Path.GetTempPath(), "QQCPA_Export");
            Directory.CreateDirectory(dir);
            var fullPath = Path.Combine(dir, $"项目列表_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");

            using var pkg = new ExcelPackage();
            var sheet = pkg.Workbook.Worksheets.Add("项目列表");

            var headers = BuildExportHeaders(selectedKeys);
            for (var col = 0; col < headers.Length; col++)
                sheet.Cells[1, col + 1].Value = headers[col];

            for (var i = 0; i < exportRows.Count; i++)
            {
                var row = i + 2;
                for (var col = 0; col < columns.Count; col++)
                    sheet.Cells[row, col + 1].Value = columns[col].ValueSelector(exportRows[i]);
            }

            pkg.SaveAs(new FileInfo(fullPath));

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = fullPath,
                UseShellExecute = true
            });
            MessageBox.Show($"已导出 {exportRows.Count} 条项目到：\n{fullPath}", "导出成功",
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

    /// <summary>需求：点「项目名称」单元格直接打开项目窗（处理函数挂在名称列模板的 TextBlock 上）。
    ///
    /// 用**焦点行**解析被点的是哪个项目，而不是从模板的 DataContext 里取行：模板的 DataContext 是
    /// DevExpress 的单元格数据对象（模板里 `{Binding Value}` 就是证据），行对象还得再从它身上取一层；
    /// 而本页其它入口（OpenEditWindow / DeleteButton / GetSelectedRow）一律用焦点行，同一条路
    /// 才不会出现第二种解析口径。NavigationStyle=Row 下鼠标按下即聚焦该行，故拾起时焦点行就是被点的那行。
    ///
    /// 与既有的「双击任意格」是叠加关系，不会开两个窗：双击名称格时第一次点击已进入模态，
    /// 模态会禁用宿主窗口，第二次点击落在被禁用的表格上不产生任何动作。</summary>
    private void ProjectName_Click(object sender, MouseButtonEventArgs e)
    {
        OpenEditWindow();
    }

    /// <summary>选中行 → 右列显示该项目的群聊与文件管理（spec 2026-09-19B §6.2）。
    /// 跟随**焦点行**，不跟 IsSelected 复选框列。IsInitialized 守卫是解析期陷阱（§4.4）。
    /// `_suppressFocusEvents` 守卫的是另一件事：加载期 DXGrid 的隐式聚焦首行不是用户行为（§6.1）。
    /// **这条守卫是「页面级窗口」**（窗口 = `LoadData` 的整段查询，见其 finally 的计数配对）：
    /// 窗口期内用户点的行不是「被忽略」，而是**随后被覆盖** —— `RestoreRightColumnAfterReload`
    /// 会按 `_selectedProjectId`（窗口期内未被这次点击改写）重新聚焦/关闭右列，把用户那一下**改回去**。
    /// 这是「用显式复位替代 DXGrid 隐式聚焦首行」这一方案的固有代价，本 spec 无条款覆盖它（§12 第 8 条）。</summary>
    private void ProjectGridView_FocusedRowChanged(object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        if (!IsInitialized) return;
        if (_suppressFocusEvents > 0) return;

        if (ProjectGrid.GetFocusedRow() is not ProjectListRow row)
        {
            _selectedProjectId = 0;
            SetRightColumnVisible(false);
            _ = _switcher!.CloseAsync();
            return;
        }

        _selectedProjectId = row.ProjectId;
        SetRightColumnVisible(true);
        _ = _switcher!.SelectAsync(row.ProjectId);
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

        if (ProjectWindowLauncher.Open(Window.GetWindow(this), row.Model) == true)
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


    /// <summary>切换搜索面板（面板 + Splitter + 列宽一起切）。列宽必须跟可见性一起切：
    /// 拖过 Splitter 后列宽已是固定值，只藏子元素会在左侧留一个空列（与右列同一坑）。
    /// 直测也走这里（理由同 RightColumnForTest）。</summary>
    public bool ToggleSearchPanel()
    {
        var visible = SearchPanelToggle.Toggle(SearchPanel, SearchSplitter, SearchColumn, SearchPanelDefaultWidth);
        SearchToggleBtn.Content = visible ? "收起面板" : "搜索面板";
        return visible;
    }

    private void SearchToggleBtn_Click(object sender, RoutedEventArgs e) => ToggleSearchPanel();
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
// INotifyPropertyChanged 走全限定：本文件顶部同时 using OfficeOpenXml 与(曾经的)
// System.ComponentModel 时，EPPlus 的 LicenseContext 与 System.ComponentModel 的同名类撞名。
public class ProjectListRow : System.ComponentModel.INotifyPropertyChanged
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
    /// <summary>子服务类型名称（Proj_BaseInfo.SubServiceTypeID 对应的字典名）。</summary>
    public string SubServiceTypeName { get; set; } = "";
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

    private bool _isSelected;

    /// <summary>行勾选框状态（第一列）。仅批量删除选行用；CanSelect=false 的行 UI 禁勾。
    /// INPC：表头全选批量翻转时，已渲染行的视觉勾选框靠通知刷新。</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this,
                new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    /// <summary>老系统 StatusIsEnable 门禁：仅「未开始」状态可勾（勾选框 IsEnabled）。
    /// LoadData 投影处赋值，之后不变，无需通知。</summary>
    public bool CanSelect { get; set; }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
}








