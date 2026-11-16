using DevExpress.Data.Linq;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.ProjectManagement;

public partial class ProjectReportListPage : UserControl
{
    public const string ReportModuleCode = "003002002";

    public const string BaseSql = @"
SELECT
    r.ReportID AS ReportId,
    ISNULL(r.ReportName, '') AS ReportName,
    ISNULL(p.Name, '') AS ProjectName,
    ISNULL(r.SunReportNumber, '') AS SunReportNumber,
    ISNULL(sub.Name, ISNULL(psub.Name, '')) AS SunServiceTypeName,
    ISNULL(r.ReportNum, 0) AS ReportNum,
    ISNULL(rt.Name, '') AS ReportTypeName,
    ISNULL(r.PreventMark, '') AS PreventMark,
    ISNULL(signers.Names, '') AS AccountantLeaderName,
    ISNULL(tt.Name, '') AS TakenTypeName,
    ISNULL(p.ProjectNumber, '') AS ProjectNumber,
    ISNULL(cust.Names, '') AS CustomerName,
    CASE
        WHEN cur.NodeName IS NOT NULL
             AND ISNULL(LTRIM(RTRIM(REPLACE(REPLACE(cur.NextNode, '0', ''), ',', ''))), '') = ''
             AND r.Status IN (94, 95, 96)
            THEN '已结束'
        WHEN cur.NodeName IS NOT NULL THEN cur.NodeName
        WHEN r.Status IS NULL THEN '完结'
        ELSE ISNULL(st.Name, CONVERT(varchar(10), r.Status))
    END AS StatusName
FROM Proj_ReportInfo r
LEFT JOIN Proj_BaseInfo p ON p.ProjectID = r.ProjectID
LEFT JOIN Sys_ProjectDictionary st
       ON st.ProjectDictionaryID = r.Status AND st.ProjectDictionary = 'Status'
LEFT JOIN Sys_FileDictionary sub ON sub.FileDictionaryID = r.SunServiceTypeID
LEFT JOIN Sys_FileDictionary psub ON psub.FileDictionaryID = p.SubServiceTypeID
LEFT JOIN Sys_ProjectDictionary rt
       ON rt.ProjectDictionaryID = r.ReportType AND rt.ProjectDictionary = 'ReportType'
LEFT JOIN Sys_ProjectDictionary tt
       ON tt.ProjectDictionaryID = r.TakenType AND tt.ProjectDictionary = 'TakenType'
OUTER APPLY (
    -- 该报告最新签署记录（CreateTime 优先、SignReportID 兜底）。
    -- 修改流程挂在 Proj_SignReport.TransationGUID 上，不是 Proj_ReportInfo 的。
    SELECT TOP 1 s.TransationGUID AS TransationGuid
    FROM Proj_SignReport s
    WHERE s.ReportID = r.ReportID
    ORDER BY s.CreateTime DESC, s.SignReportID DESC
) latestSign
OUTER APPLY (
    -- 最新签署记录 GUID 上的 open 当前行；必须限定 FlowID=15（修改流程），
    -- 否则同一 GUID 在别的流程有 open 行时会串显外流程节点。
    -- NULL/空串 GUID 不参与匹配（老库 Flow_DealTransation 有 17 行 NULL GUID、0 行空串）
    -- 且不回退更早的签署记录。
    SELECT TOP 1 n.NodeName, n.NextNode
    FROM Flow_DealTransation t
    JOIN Flow_Node n ON n.NodeID = t.NodeID
    WHERE t.TransationGUID = latestSign.TransationGuid
      AND latestSign.TransationGuid IS NOT NULL
      AND latestSign.TransationGuid <> ''
      AND t.FlowID = 15
      AND t.IsCurrentDeal = 1
      AND t.CompleteTime IS NULL
    ORDER BY t.CreateTime DESC, t.TransationID DESC
) cur
OUTER APPLY (
    SELECT STRING_AGG(u.Name, ',') AS Names
    FROM Sys_User u
    WHERE u.UserID IN (SELECT TRY_CAST(s.value AS int)
                       FROM STRING_SPLIT(ISNULL(r.AccountantLeader, ''), ',') s)
) signers
OUTER APPLY (
    SELECT STRING_AGG(c.Name, ',') AS Names
    FROM Cust_Organization c
    WHERE c.CustID IN (SELECT TRY_CAST(s.value AS int)
                       FROM STRING_SPLIT(ISNULL(p.CustomerIDs, ''), ',') s)
) cust";

    /// <summary>列表 SQL：空关键字用 <see cref="BaseSql"/>；否则按报告名称/项目名称/
    /// 子编号/防伪编号/项目编号做 LIKE（@p0 由 FromSqlRaw 参数绑定）。</summary>
    public static string BuildListSql(string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return BaseSql;
        return BaseSql +
               " WHERE (ISNULL(r.ReportName,'') LIKE @p0 OR ISNULL(p.Name,'') LIKE @p0 OR ISNULL(r.SunReportNumber,'') LIKE @p0 OR ISNULL(r.PreventMark,'') LIKE @p0 OR ISNULL(p.ProjectNumber,'') LIKE @p0)";
    }

    private EntityServerModeSource? _serverSource;
    private SageLightDbContext? _queryDbContext;

    // 权限快照：Session 在页面生命周期内不变，避免每次焦点移动都查一遍角色表。
    private bool _isSuperUser;
    private bool _isProjectChangeUser;
    private ModuleAccess? _reportAccess;

    public ProjectReportListPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshPermissions();
        if (_serverSource == null) InitializeServerMode();
        UpdateToolbarState();
    }

    private void Page_Unloaded(object sender, RoutedEventArgs e) => DisposeServerMode();

    private void InitializeServerMode()
    {
        DisposeServerMode();
        _queryDbContext = new SageLightDbContext();

        var keyword = TxtKeyword.Text?.Trim();
        var sql = BuildListSql(keyword);
        var queryable = string.IsNullOrWhiteSpace(keyword)
            ? _queryDbContext.ProjectReportListRows.FromSqlRaw(sql)
            : _queryDbContext.ProjectReportListRows.FromSqlRaw(sql, $"%{keyword}%");

        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(ProjReportListRow),
            KeyExpression = nameof(ProjReportListRow.ReportId),
            DefaultSorting = nameof(ProjReportListRow.ReportId) + " DESC",
            QueryableSource = queryable
        };
        gridControl.ItemsSource = _serverSource;
    }

    private void DisposeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();
        _serverSource = null;
        _queryDbContext = null;
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        InitializeServerMode();
        UpdateToolbarState();
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e)
    {
        InitializeServerMode();
        UpdateToolbarState();
    }

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        TxtRecordCount.Text = $"共 {gridControl.VisibleRowCount} 条记录";
        UpdateToolbarState();
    }

    private void GridView_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenReport();

    private void ReportName_Click(object sender, MouseButtonEventArgs e) => OpenReport();

    #region 工具栏权限与增删改

    private void RefreshPermissions()
    {
        using var db = new SageLightDbContext();
        _isSuperUser = ProjectFilePermission.IsSuperUser(db);
        _isProjectChangeUser = ProjectFilePermission.IsProjectChangeUser(db);
        _reportAccess = Session.RolePermissions.TryGetValue(ReportModuleCode, out var access)
            ? access
            : null;
    }

    // 未登录（调试/离线）沿用既有语义：视为有权限。
    private bool CanCreateRole => !Session.IsLoggedIn || _isSuperUser || (_reportAccess?.CanCreate ?? false);
    private bool CanModifyRole => !Session.IsLoggedIn || _isSuperUser || (_reportAccess?.CanModify ?? false);
    private bool CanDeleteRole => !Session.IsLoggedIn || _isSuperUser || (_reportAccess?.CanDelete ?? false);

    private void UpdateToolbarState()
    {
        var row = gridControl.GetFocusedRow() as ProjReportListRow;
        NewButton.IsEnabled = CanCreateRole;
        ModifyButton.IsEnabled = row != null && CanModifyRole && StatusAllowsReportCrud(row.ReportId);
        DeleteButton.IsEnabled = row != null && CanDeleteRole && StatusAllowsReportCrud(row.ReportId);
    }

    /// <summary>项目状态/处理人门禁（与 ProjectWindow 报告 Tab 同规则）：
    /// 未开始/完成可操作；进行中/审核中要求当前处理人或项目修改角色。</summary>
    private bool StatusAllowsReportCrud(int reportId)
    {
        if (!Session.IsLoggedIn || _isSuperUser) return true;

        using var db = new SageLightDbContext();
        var project = (from r in db.ProjReportInfos.AsNoTracking()
                       join p in db.ProjBaseInfos.AsNoTracking()
                           on r.ProjectId equals p.ProjectId
                       where r.ReportId == reportId
                       select p).FirstOrDefault();
        if (project == null) return false;

        return ReportPermission.CanCrud(project.Status, _isProjectChangeUser,
            IsCurrentProjectHandler(db, project.TransationGuid), true);
    }

    private static bool IsCurrentProjectHandler(SageLightDbContext db, string? transationGuid)
    {
        var user = Session.CurrentUser;
        if (user == null || string.IsNullOrWhiteSpace(transationGuid)) return false;

        var todo = db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == transationGuid && t.IsCurrentDeal)
            .Select(t => t.ToDoUser)
            .FirstOrDefault();
        if (string.IsNullOrWhiteSpace(todo)) return false;

        return todo.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Any(x => int.TryParse(x.Trim(), out var id) && id == user.UserId);
    }

    private void NewButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanCreateRole) return;

        // 新建必须让用户先选项目：项目决定客户、服务子类与编号。
        var win = new ProjectReportWindow { Owner = Window.GetWindow(this) };
        win.ShowDialog();
        if (win.HasSavedChanges)
        {
            InitializeServerMode();
            UpdateToolbarState();
        }
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e) => OpenReport();

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not ProjReportListRow row) return;
        if (!CanDeleteRole || !StatusAllowsReportCrud(row.ReportId)) return;

        try
        {
            using var db = new SageLightDbContext();
            // 匹配老系统 HasSignReport：有修改记录的报告不能删。
            if (ReportInfoService.HasSignRecords(db, row.ReportId))
            {
                MessageBox.Show("报告中有修改记录，不能被删除。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var result = MessageBox.Show(
                $"确认删除报告【{row.ReportName}】？", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.Yes) return;

            if (!ReportInfoService.Delete(db, row.ReportId))
            {
                MessageBox.Show("删除失败：报告不存在或已有修改记录。", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            InitializeServerMode();
            UpdateToolbarState();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"删除报告失败：{ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    #endregion

    private void OpenReport()
    {
        if (gridControl.GetFocusedRow() is not ProjReportListRow row) return;
        var win = new ProjectReportWindow(row.ReportId)
        {
            Owner = Window.GetWindow(this)
        };
        win.ShowDialog();
        if (win.HasSavedChanges)
        {
            InitializeServerMode();
            UpdateToolbarState();
        }
    }
}
