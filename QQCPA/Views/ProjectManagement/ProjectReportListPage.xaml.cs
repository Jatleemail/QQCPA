using DevExpress.Data.Linq;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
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
    CASE WHEN r.Status IS NULL THEN '完结'
         ELSE ISNULL(st.Name, CONVERT(varchar(10), r.Status)) END AS StatusName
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

    public ProjectReportListPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        if (_serverSource == null) InitializeServerMode();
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

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => InitializeServerMode();

    private void SearchButton_Click(object sender, RoutedEventArgs e) => InitializeServerMode();

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        TxtRecordCount.Text = $"共 {gridControl.VisibleRowCount} 条记录";
    }

    private void ReportName_Click(object sender, MouseButtonEventArgs e) => OpenReport();

    private void OpenReport()
    {
        if (gridControl.GetFocusedRow() is not ProjReportListRow row) return;
        var win = new ProjectReportWindow(row.ReportId)
        {
            Owner = Window.GetWindow(this)
        };
        win.ShowDialog();
        if (win.HasSavedChanges) InitializeServerMode();
    }
}
