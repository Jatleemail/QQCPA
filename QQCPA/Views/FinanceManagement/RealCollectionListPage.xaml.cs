using DevExpress.Data.Linq;
using DevExpress.Xpf.Bars;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.FinanceManagement;

public partial class RealCollectionListPage : UserControl
{
    private EntityServerModeSource _serverSource;
    private SageLightDbContext _queryDbContext;
    private bool _initialized;

    private const string BaseSql = @"
SELECT
    rc.RealCollectionID,
    ISNULL(rc.Title, '') AS Title,
    rc.Amount,
    rc.RealCollectionTime,
    ISNULL(si.Name, '') AS InstitutionName,
    ISNULL(ba.AccountName + ' (' + ba.AccountNumber + ')', '') AS AccountInfo,
    ISNULL(rc.SerialNumber, '') AS SerialNumber,
    ISNULL(rc.Description, '') AS Description,
    rc.CreateTime,
    rc.CreateUserID,
    ISNULL(rc.EditorID, '') AS EditorId,
    ISNULL(rc.ReaderID, '') AS ReaderId,
    CAST(CASE WHEN rc.CreateUserID = {0} OR rc.EditorID LIKE '%' + {1} + '%' THEN 1 ELSE 0 END AS int) AS IsEditor
FROM Fina_RealCollection rc
LEFT JOIN Sys_Institution si ON si.InstitutionID = rc.InstitutionID
LEFT JOIN BankAccount ba ON ba.AccountID = rc.AccountID";

    public RealCollectionListPage()
    {
        InitializeComponent();
        Loaded += (s, e) =>
        {
            if (!_initialized)
            {
                _initialized = true;
                InitializeFilters();
                InitializeServerMode();
            }
        };
        Unloaded += (s, e) => DisposeServerMode();
    }

    #region EntityServerModeSource

    /// <summary>
    /// 列表查询（搜索条件真正作用到 SQL；供页面与直测共用）。
    /// 关键字/流水号用 CHARINDEX 做包含匹配，避免用户输入的 % _ 被当通配符。
    /// </summary>
    public static IQueryable<RealCollectionListRow> QueryRows(
        SageLightDbContext db,
        int currentUserId,
        string? keyword = null,
        string? serialNumber = null,
        byte? institutionId = null,
        int? accountId = null,
        DateTime? dateFrom = null,
        DateTime? dateTo = null)
    {
        var args = new List<object> { currentUserId, currentUserId.ToString() };
        var conditions = new List<string>();

        void AddCondition(string condition, object value)
        {
            // 把条件里的 {0} 换成当前参数序号的字面量（如 {2}），供 FromSqlRaw 占位符替换。
            conditions.Add(condition.Replace("{0}", "{" + args.Count + "}"));
            args.Add(value);
        }

        if (!string.IsNullOrWhiteSpace(keyword))
            AddCondition("CHARINDEX({0}, ISNULL(rc.Title, '')) > 0", keyword.Trim());
        if (!string.IsNullOrWhiteSpace(serialNumber))
            AddCondition("CHARINDEX({0}, ISNULL(rc.SerialNumber, '')) > 0", serialNumber.Trim());
        if (institutionId is > 0)
            AddCondition("rc.InstitutionID = {0}", institutionId.Value);
        if (accountId is > 0)
            AddCondition("rc.AccountID = {0}", accountId.Value);
        if (dateFrom != null)
            AddCondition("rc.RealCollectionTime >= {0}", dateFrom.Value.Date);
        if (dateTo != null)
            AddCondition("rc.RealCollectionTime < {0}", dateTo.Value.Date.AddDays(1));

        var sql = conditions.Count == 0
            ? BaseSql
            : BaseSql + Environment.NewLine + "WHERE " + string.Join(" AND ", conditions);

        return db.RealCollectionListRows.FromSqlRaw(sql, args.ToArray());
    }

    /// <summary>「已收信息」tab 主从表的明细行（只读展示）。</summary>
    public sealed class HasReceivedDetailRow
    {
        public int HasReceivedId { get; init; }
        public int RealCollectionId { get; init; }
        public string HasReceivedNumber { get; init; } = "";
        public string Title { get; init; } = "";
        public decimal? Amount { get; init; }
        public string ContractName { get; init; } = "";
        public string ProjectName { get; init; } = "";
        public DateTime? BeginTime { get; init; }
        public DateTime? EndTime { get; init; }
        public string Description { get; init; } = "";
    }

    /// <summary>
    /// 查询某条实收下的全部已收明细（一对多的「多」方），带出合同名/项目名。
    /// 只查当前实收涉及的合同与项目，避免整表加载。供页面与直测共用。
    /// </summary>
    public static List<HasReceivedDetailRow> QueryDetails(SageLightDbContext db, int realCollectionId)
    {
        if (realCollectionId <= 0) return new List<HasReceivedDetailRow>();

        var details = db.FinaHasReceiveds.AsNoTracking()
            .Where(h => h.RealCollectionId == realCollectionId)
            .OrderBy(h => h.CreateTime)
            .ThenBy(h => h.HasReceivedId)
            .ToList();
        if (details.Count == 0) return new List<HasReceivedDetailRow>();

        var contractIds = details.Where(h => h.ContractId.HasValue)
            .Select(h => h.ContractId!.Value).Distinct().ToList();
        var projectIds = details.Where(h => h.ProjectId.HasValue)
            .Select(h => h.ProjectId!.Value).Distinct().ToList();

        var contracts = contractIds.Count == 0
            ? new Dictionary<int, string>()
            : db.ContractBaseInfos.AsNoTracking()
                .Where(c => contractIds.Contains(c.ContractId))
                .Select(c => new { c.ContractId, c.Name })
                .ToDictionary(c => c.ContractId, c => c.Name ?? "");
        var projects = projectIds.Count == 0
            ? new Dictionary<int, string>()
            : db.ProjBaseInfos.AsNoTracking()
                .Where(p => projectIds.Contains(p.ProjectId))
                .Select(p => new { p.ProjectId, p.Name })
                .ToDictionary(p => p.ProjectId, p => p.Name ?? "");

        return details.Select(h => new HasReceivedDetailRow
        {
            HasReceivedId = h.HasReceivedId,
            RealCollectionId = h.RealCollectionId ?? 0,
            HasReceivedNumber = h.HasReceivedNumber ?? "",
            Title = h.Title ?? "",
            Amount = h.Amount,
            ContractName = h.ContractId is int cid ? contracts.GetValueOrDefault(cid, "") : "",
            ProjectName = h.ProjectId is int pid ? projects.GetValueOrDefault(pid, "") : "",
            BeginTime = h.BeginTime,
            EndTime = h.EndTime,
            Description = h.Description ?? ""
        }).ToList();
    }

    /// <summary>
    /// 「已收信息」tab 合并行：以已收明细为主，追加所属实收单字段。
    /// </summary>
    public sealed class HasReceivedMergedRow
    {
        // 已收明细字段
        public int HasReceivedId { get; init; }
        public int RealCollectionId { get; init; }
        public string HasReceivedNumber { get; init; } = "";
        public string Title { get; init; } = "";
        public decimal? Amount { get; init; }
        public string ContractName { get; init; } = "";
        public string ProjectName { get; init; } = "";
        public DateTime? BeginTime { get; init; }
        public DateTime? EndTime { get; init; }
        public string Description { get; init; } = "";
        public DateTime? DetailCreateTime { get; init; }

        // 关联实收单字段
        public string RealCollectionTitle { get; init; } = "";
        public decimal? RealCollectionAmount { get; init; }
        public DateTime? RealCollectionTime { get; init; }
        public string InstitutionName { get; init; } = "";
        public string AccountInfo { get; init; } = "";
        public string SerialNumber { get; init; } = "";
    }

    /// <summary>
    /// 「已收信息」tab 合并查询：以 Fina_HasReceived 为主表关联 Fina_RealCollection。
    /// 左侧搜索面板条件仍作用于实收单；projectKeyword 按项目编号或项目名称包含匹配
    /// （与 ProjectListPage 搜索框口径一致）。
    /// 排序：实收收款日期倒序，同实收内按明细创建时间正序。
    /// </summary>
    public static List<HasReceivedMergedRow> QueryMergedDetails(
        SageLightDbContext db,
        int currentUserId,
        string? keyword = null,
        string? serialNumber = null,
        byte? institutionId = null,
        int? accountId = null,
        DateTime? dateFrom = null,
        DateTime? dateTo = null,
        string? projectKeyword = null)
    {
        var realIds = QueryRows(db, currentUserId, keyword, serialNumber,
                institutionId, accountId, dateFrom, dateTo)
            .Select(r => r.RealCollectionId)
            .ToList();
        if (realIds.Count == 0) return new List<HasReceivedMergedRow>();

        var masters = db.FinaRealCollections.AsNoTracking()
            .Where(rc => realIds.Contains(rc.RealCollectionId))
            .ToList();
        if (masters.Count == 0) return new List<HasReceivedMergedRow>();

        var realIdSet = masters.Select(m => m.RealCollectionId).ToHashSet();

        List<int>? matchingProjectIds = null;
        if (!string.IsNullOrWhiteSpace(projectKeyword))
        {
            var text = projectKeyword.Trim();
            matchingProjectIds = db.ProjBaseInfos.AsNoTracking()
                .Where(p => (p.ProjectNumber != null && p.ProjectNumber.Contains(text))
                            || (p.Name != null && p.Name.Contains(text)))
                .Select(p => p.ProjectId)
                .ToList();
            if (matchingProjectIds.Count == 0) return new List<HasReceivedMergedRow>();
        }

        var detailQuery = db.FinaHasReceiveds.AsNoTracking()
            .Where(h => h.RealCollectionId != null
                        && realIdSet.Contains(h.RealCollectionId.Value));
        if (matchingProjectIds != null)
            detailQuery = detailQuery.Where(h => h.ProjectId != null
                                                 && matchingProjectIds.Contains(h.ProjectId.Value));

        var details = detailQuery.ToList();
        if (details.Count == 0) return new List<HasReceivedMergedRow>();

        var contractIds = details.Where(h => h.ContractId.HasValue)
            .Select(h => h.ContractId!.Value).Distinct().ToList();
        var projectIds = details.Where(h => h.ProjectId.HasValue)
            .Select(h => h.ProjectId!.Value).Distinct().ToList();

        var contracts = contractIds.Count == 0
            ? new Dictionary<int, string>()
            : db.ContractBaseInfos.AsNoTracking()
                .Where(c => contractIds.Contains(c.ContractId))
                .Select(c => new { c.ContractId, c.Name })
                .ToDictionary(c => c.ContractId, c => c.Name ?? "");
        var projects = projectIds.Count == 0
            ? new Dictionary<int, string>()
            : db.ProjBaseInfos.AsNoTracking()
                .Where(p => projectIds.Contains(p.ProjectId))
                .Select(p => new { p.ProjectId, p.Name })
                .ToDictionary(p => p.ProjectId, p => p.Name ?? "");
        var institutions = db.SysInstitutions.AsNoTracking()
            .ToDictionary(i => i.InstitutionId, i => i.Name ?? "");
        var accounts = db.BankAccounts.AsNoTracking()
            .ToDictionary(a => a.AccountId,
                a => a.AccountName + " (" + a.AccountNumber + ")");

        var masterById = masters.ToDictionary(m => m.RealCollectionId);

        return details
            .Select(h =>
            {
                var master = masterById[h.RealCollectionId!.Value];
                return new HasReceivedMergedRow
                {
                    HasReceivedId = h.HasReceivedId,
                    RealCollectionId = master.RealCollectionId,
                    HasReceivedNumber = h.HasReceivedNumber ?? "",
                    Title = h.Title ?? "",
                    Amount = h.Amount,
                    ContractName = h.ContractId is int cid ? contracts.GetValueOrDefault(cid, "") : "",
                    ProjectName = h.ProjectId is int pid ? projects.GetValueOrDefault(pid, "") : "",
                    BeginTime = h.BeginTime,
                    EndTime = h.EndTime,
                    Description = h.Description ?? "",
                    DetailCreateTime = h.CreateTime,
                    RealCollectionTitle = master.Title ?? "",
                    RealCollectionAmount = master.Amount,
                    RealCollectionTime = master.RealCollectionTime,
                    InstitutionName = master.InstitutionId is byte instId
                        ? institutions.GetValueOrDefault(instId, "")
                        : "",
                    AccountInfo = master.AccountId is int acctId
                        ? accounts.GetValueOrDefault(acctId, "")
                        : "",
                    SerialNumber = master.SerialNumber ?? ""
                };
            })
            .OrderByDescending(r => r.RealCollectionTime)
            .ThenBy(r => r.DetailCreateTime)
            .ThenBy(r => r.HasReceivedId)
            .ToList();
    }

    /// <summary>按搜索面板当前值构造查询（页面初始化与直测共用）。</summary>
    private IQueryable<RealCollectionListRow> BuildCurrentQuery(SageLightDbContext db)
        => QueryRows(
            db,
            Session.CurrentUser?.UserId ?? 0,
            keyword: TxtKeyword.Text,
            serialNumber: TxtSerial.Text,
            institutionId: (CmbInstitution.SelectedItem as InstitutionFilterOption)?.InstitutionId,
            accountId: (CmbAccount.SelectedItem as AccountFilterOption)?.AccountId,
            // DateEdit.DateTime 是非空类型且默认返回当天；只有 EditValue 被用户实际设置时才启用日期筛选。
            dateFrom: DatDateFrom.EditValue is DateTime ? DatDateFrom.DateTime : null,
            dateTo: DatDateTo.EditValue is DateTime ? DatDateTo.DateTime : null);

    /// <summary>直测缝：按页面当前筛选条件取行（本仓没有 InternalsVisibleTo）。</summary>
    public List<RealCollectionListRow> QueryCurrentRowsForTest(int take = 50)
    {
        using var db = new SageLightDbContext();
        return BuildCurrentQuery(db).Take(take).ToList();
    }

    private void InitializeServerMode()
    {
        DisposeServerMode();

        _queryDbContext = new SageLightDbContext();
        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(RealCollectionListRow),
            KeyExpression = nameof(RealCollectionListRow.RealCollectionId),
            DefaultSorting = nameof(RealCollectionListRow.RealCollectionTime) + " DESC",
            QueryableSource = BuildCurrentQuery(_queryDbContext)
        };
        gridControl.ItemsSource = _serverSource;

        // 「已收信息」tab：已收明细 + 实收单字段的合并列表（与 Tab1 共用左侧筛选条件）
        LoadMergedDetails();

        using (var permDb = new SageLightDbContext())
            btnImportLog.IsVisible = RealCollectionImportLogService.CanUse(permDb);
    }

    private void ReloadData() => InitializeServerMode();

    private void DisposeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();
        _serverSource = null;
        _queryDbContext = null;
    }

    #endregion

    #region 筛选面板

    private sealed class InstitutionFilterOption
    {
        public byte InstitutionId { get; init; }
        public string Name { get; init; } = "";
    }

    private sealed class AccountFilterOption
    {
        public int AccountId { get; init; }
        public string DisplayName { get; init; } = "";
    }

    private void InitializeFilters()
    {
        using var db = new SageLightDbContext();

        var institutions = db.SysInstitutions.OrderBy(i => i.Name)
            .Select(i => new InstitutionFilterOption { InstitutionId = i.InstitutionId, Name = i.Name })
            .ToList();
        institutions.Insert(0, new InstitutionFilterOption { InstitutionId = 0, Name = "全部" });
        CmbInstitution.ItemsSource = institutions;
        CmbInstitution.DisplayMember = "Name";
        CmbInstitution.SelectedIndex = 0;

        var accounts = db.BankAccounts.OrderBy(a => a.AccountName)
            .Select(a => new AccountFilterOption
            {
                AccountId = a.AccountId,
                DisplayName = a.AccountName + " (" + a.AccountNumber + ")"
            })
            .ToList();
        accounts.Insert(0, new AccountFilterOption { AccountId = 0, DisplayName = "全部" });
        CmbAccount.ItemsSource = accounts;
        CmbAccount.DisplayMember = "DisplayName";
        CmbAccount.SelectedIndex = 0;
    }

    #endregion

    #region 筛选事件

    private void TxtKeyword_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
        => ReloadData();

    private void Filter_Changed(object sender, RoutedEventArgs e)
        => ReloadData();

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
        => ReloadData();

    #endregion

    #region 工具栏事件

    private void BtnAdd_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有新增实收的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new RealCollectionInfoWindow(moduleCode: Session.CurrentModuleId);
        if (window.ShowDialog() == true) ReloadData();
    }

    private void BtnEdit_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改实收的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (GetActiveRow() is not { } row) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaRealCollections.Find(row.RealCollectionId);
        if (entity == null) return;

        var window = new RealCollectionInfoWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true) ReloadData();
    }

    private void BtnDelete_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanDelete(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有删除实收的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (GetActiveRow() is not { } row) return;

        var result = MessageBox.Show($"确定要删除实收「{row.Title}」吗？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaRealCollections.Find(row.RealCollectionId);
        if (entity != null)
        {
            db.FinaRealCollections.Remove(entity);
            db.SaveChanges();
            ReloadData();
        }
    }

    /// <summary>工具栏操作对象：当前选中行所属的实收单（两个 tab 都指向实收单）。</summary>
    private sealed record ActiveCollectionRow(int RealCollectionId, string Title);

    private ActiveCollectionRow? GetActiveRow()
    {
        if (tabMain.SelectedIndex == 1)
        {
            return hasReceivedMergedGrid.GetFocusedRow() is HasReceivedMergedRow merged
                ? new ActiveCollectionRow(merged.RealCollectionId, merged.RealCollectionTitle)
                : null;
        }

        return gridControl.GetFocusedRow() is RealCollectionListRow row
            ? new ActiveCollectionRow(row.RealCollectionId, row.Title)
            : null;
    }

    private void BtnRefresh_Click(object sender, ItemClickEventArgs e) => ReloadData();

    /// <summary>按页面当前筛选条件导出「实收信息」「已收信息」两个 sheet。</summary>
    public void ExportCurrentResults(string filePath)
    {
        using var db = new SageLightDbContext();
        var realRows = BuildCurrentQuery(db).ToList();
        var receivedRows = QueryMergedForCurrentFilters(db);
        ExportToWorkbook(filePath, realRows, receivedRows);
    }

    /// <summary>导出为一个 xlsx 的两个 sheet（实收信息 + 已收信息）。</summary>
    public static void ExportToWorkbook(
        string filePath,
        IEnumerable<RealCollectionListRow> realRows,
        IEnumerable<HasReceivedMergedRow> receivedRows)
    {
        ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

        using var pkg = new ExcelPackage();

        var real = pkg.Workbook.Worksheets.Add("实收信息");
        WriteHeader(real, "实收内容", "实收金额", "收款日期", "收款机构", "收款账户", "流水号");
        var realIndex = 2;
        foreach (var row in realRows)
        {
            real.Cells[realIndex, 1].Value = row.Title;
            SetMoney(real.Cells[realIndex, 2], row.Amount);
            SetDate(real.Cells[realIndex, 3], row.RealCollectionTime);
            real.Cells[realIndex, 4].Value = row.InstitutionName;
            real.Cells[realIndex, 5].Value = row.AccountInfo;
            real.Cells[realIndex, 6].Value = row.SerialNumber;
            realIndex++;
        }

        var received = pkg.Workbook.Worksheets.Add("已收信息");
        WriteHeader(received, "编号", "已收内容", "已收金额", "合同", "项目", "开始时间", "结束时间",
            "说明", "实收内容", "实收金额", "收款日期", "收款机构", "收款账户", "流水号");
        var receivedIndex = 2;
        foreach (var row in receivedRows)
        {
            received.Cells[receivedIndex, 1].Value = row.HasReceivedNumber;
            received.Cells[receivedIndex, 2].Value = row.Title;
            SetMoney(received.Cells[receivedIndex, 3], row.Amount);
            received.Cells[receivedIndex, 4].Value = row.ContractName;
            received.Cells[receivedIndex, 5].Value = row.ProjectName;
            SetDate(received.Cells[receivedIndex, 6], row.BeginTime);
            SetDate(received.Cells[receivedIndex, 7], row.EndTime);
            received.Cells[receivedIndex, 8].Value = row.Description;
            received.Cells[receivedIndex, 9].Value = row.RealCollectionTitle;
            SetMoney(received.Cells[receivedIndex, 10], row.RealCollectionAmount);
            SetDate(received.Cells[receivedIndex, 11], row.RealCollectionTime);
            received.Cells[receivedIndex, 12].Value = row.InstitutionName;
            received.Cells[receivedIndex, 13].Value = row.AccountInfo;
            received.Cells[receivedIndex, 14].Value = row.SerialNumber;
            receivedIndex++;
        }

        pkg.SaveAs(new FileInfo(filePath));
    }

    private static void WriteHeader(ExcelWorksheet sheet, params string[] headers)
    {
        for (var i = 0; i < headers.Length; i++)
        {
            var cell = sheet.Cells[1, i + 1];
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
        }
        sheet.View.FreezePanes(2, 1);
    }

    private static void SetMoney(ExcelRange cell, decimal? value)
    {
        if (!value.HasValue) return;
        cell.Value = value.Value;
        cell.Style.Numberformat.Format = "N2";
    }

    private static void SetDate(ExcelRange cell, DateTime? value)
    {
        if (!value.HasValue) return;
        cell.Value = value.Value;
        cell.Style.Numberformat.Format = "yyyy-MM-dd";
    }

    private void BtnExport_Click(object sender, ItemClickEventArgs e)
    {
        var dialog = new System.Windows.Forms.SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"实收列表_{DateTime.Now:yyyyMMdd}.xlsx"
        };

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

        try
        {
            ExportCurrentResults(dialog.FileName);
            MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    /// <summary>直测缝：不经过文件对话框，按页面同一服务路径解析并提交。</summary>
    public RealCollectionImportResult ImportFileForTest(string path)
    {
        var preview = RealCollectionImportService.ParseAndValidate(path);
        return RealCollectionImportService.Commit(preview, Session.CurrentUser?.UserId ?? 0);
    }

    // 直测缝：x:Name 字段是 internal，测试程序集用属性取按钮。
    public DevExpress.Xpf.Bars.BarButtonItem ImportButtonForTest => btnImport;

    public DevExpress.Xpf.Bars.BarButtonItem ImportTemplateButtonForTest => btnImportTemplate;

    public DevExpress.Xpf.Bars.BarButtonItem ImportLogButtonForTest => btnImportLog;

    private void BtnImportTemplate_Click(object sender, ItemClickEventArgs e)
    {
        var dialog = new System.Windows.Forms.SaveFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            FileName = $"实收导入模板_{DateTime.Now:yyyyMMdd}.xlsx"
        };
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;

        try
        {
            RealCollectionImportService.CreateTemplate(dialog.FileName);
            MessageBox.Show("模板生成成功", "提示", MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"模板生成失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void BtnImport_Click(object sender, ItemClickEventArgs e)
    {
        if (!Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有导入实收的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Excel Files (*.xlsx)|*.xlsx",
            CheckFileExists = true
        };
        if (dialog.ShowDialog() != true) return;

        RealCollectionImportPreview preview;
        try
        {
            preview = RealCollectionImportService.ParseAndValidate(dialog.FileName);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入文件解析失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        bool? confirmed;
        try
        {
            confirmed = ShowOwnedWindow(new RealCollectionImportPreviewWindow(preview));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"无法打开导入预览：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (confirmed != true) return;

        var userId = Session.CurrentUser?.UserId ?? 0;
        RealCollectionImportResult result;
        try
        {
            result = await KnowledgeManagement.ProgressDialog.RunModalAsync(
                "正在导入实收数据",
                dlg => Task.Run(() => RealCollectionImportService.Commit(
                    preview, userId,
                    new Progress<RealCollectionImportProgress>(p =>
                        dlg.Report(new KnowledgeManagement.ProgressState(
                            p.Done, p.Total, p.Current))))));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var fileName = System.IO.Path.GetFileName(dialog.FileName);
        int? batchId = null;
        string? logError = null;
        try
        {
            batchId = RealCollectionImportLogService.SaveBatch(
                result, fileName,
                Session.CurrentUser?.UserId, Session.CurrentUser?.Name);
        }
        catch (Exception ex)
        {
            logError = ex.Message;
        }

        try
        {
            ReloadData();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入已完成，但刷新列表失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        // async void 的调用方（工具栏按钮）没法 catch：数据已提交，后续任何异常
        // 都不能让它逃出事件处理器（应用没有全局 DispatcherUnhandledException 兜底）。
        try
        {
            bool canViewHistory;
            using (var permDb = new SageLightDbContext())
                canViewHistory = RealCollectionImportLogService.CanUse(permDb);

            if (batchId.HasValue && canViewHistory)
            {
                ShowOwnedWindow(new RealCollectionImportLogWindow(batchId));
            }
            else
            {
                if (!batchId.HasValue)
                {
                    MessageBox.Show(
                        $"实收已写入 {result.Total} 单（成功 {result.Success} / 失败 {result.Fail}），" +
                        $"但导入日志保存失败：{logError}",
                        "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                }

                // 无历史日志权限时只展示本次结果，不暴露其他批次。
                ShowOwnedWindow(new RealCollectionImportLogWindow(result, fileName));
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"实收已写入 {result.Total} 单（成功 {result.Success} / 失败 {result.Fail}），" +
                $"但打开导入日志失败：{ex.Message}",
                "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void BtnImportLog_Click(object sender, ItemClickEventArgs e)
    {
        try
        {
            using var db = new SageLightDbContext();
            if (!RealCollectionImportLogService.CanUse(db))
            {
                MessageBox.Show("您没有查看导入日志的权限", "提示",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            ShowOwnedWindow(new RealCollectionImportLogWindow());
        }
        catch (Exception ex)
        {
            MessageBox.Show($"打开导入日志失败：{ex.Message}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static bool? ShowOwnedWindow(Window window)
    {
        window.Owner = KnowledgeManagement.ProgressDialog.PickOwnerWindow(
            Application.Current?.Windows?.OfType<Window>() ?? Enumerable.Empty<Window>());
        return window.ShowDialog();
    }

    #endregion

    #region Grid 事件

    private void Title_Click(object sender, MouseButtonEventArgs e)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改实收的权限", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (gridControl.GetFocusedRow() is not RealCollectionListRow row) return;

        using var db = new SageLightDbContext();
        var entity = db.FinaRealCollections.Find(row.RealCollectionId);
        if (entity == null) return;

        var window = new RealCollectionInfoWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true) ReloadData();
    }

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        var count = gridControl.VisibleRowCount;
        TxtRecordCount.Text = $"共 {count} 条记录";
        UpdateSum();
    }

    private void UpdateSum()
    {
        var rows = gridControl.VisibleRowCount;
        // 汇总通过遍历可见行计算
    }

    private void MenuIcon_Click(object sender, MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not RealCollectionListRow row) return;

        var menu = new ContextMenu();
        bool isAdmin = Session.CurrentUser?.LoginName == "admin";

        if (isAdmin || row.IsEditor == 1)
        {
            var shareItem = new MenuItem { Header = "共享设置" };
            shareItem.Click += (s, args) =>
                MessageBox.Show($"共享设置：实收「{row.Title}」", "共享设置",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            menu.Items.Add(shareItem);
        }

        if (isAdmin || row.IsEditor == 1)
        {
            var modifyItem = new MenuItem { Header = "修改" };
            modifyItem.Click += (s, args) =>
            {
                using var db = new SageLightDbContext();
                var entity = db.FinaRealCollections.Find(row.RealCollectionId);
                if (entity != null)
                {
                    var window = new RealCollectionInfoWindow(entity, Session.CurrentModuleId);
                    if (window.ShowDialog() == true) ReloadData();
                }
            };
            menu.Items.Add(modifyItem);
        }

        if (menu.Items.Count > 0) menu.IsOpen = true;
    }

    #endregion

    #region 已收信息 tab（合并列表）

    /// <summary>按左侧搜索面板 + 项目名称搜索框刷新合并列表。</summary>
    private void LoadMergedDetails()
    {
        using var db = new SageLightDbContext();
        hasReceivedMergedGrid.ItemsSource = QueryMergedForCurrentFilters(db);
    }

    /// <summary>「已收信息」按页面当前筛选条件取数（列表刷新与导出共用）。</summary>
    private List<HasReceivedMergedRow> QueryMergedForCurrentFilters(SageLightDbContext db)
        => QueryMergedDetails(
            db,
            Session.CurrentUser?.UserId ?? 0,
            keyword: TxtKeyword.Text,
            serialNumber: TxtSerial.Text,
            institutionId: (CmbInstitution.SelectedItem as InstitutionFilterOption)?.InstitutionId,
            accountId: (CmbAccount.SelectedItem as AccountFilterOption)?.AccountId,
            dateFrom: DatDateFrom.EditValue is DateTime ? DatDateFrom.DateTime : null,
            dateTo: DatDateTo.EditValue is DateTime ? DatDateTo.DateTime : null,
            projectKeyword: TxtProjectSearch.Text);

    private void BtnProjectSearch_Click(object sender, RoutedEventArgs e)
        => LoadMergedDetails();

    private void TxtProjectSearch_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) LoadMergedDetails();
    }

    /// <summary>切到「已收信息」tab 时刷新合并列表（搜索条件可能已变化）。</summary>
    private void TabMain_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != tabMain || tabMain.SelectedIndex != 1) return;
        LoadMergedDetails();
    }

    #endregion

    #region 搜索面板显隐

    /// <summary>搜索面板展开宽度：维持老系统 310px 查询面板的量级。</summary>
    private const double SearchPanelDefaultWidth = 310;

    /// <summary>切换搜索面板（面板 + Splitter + 列宽一起切，拖过的宽度记在面板上）。</summary>
    private void ToggleSearchPanel()
    {
        var visible = SearchPanelToggle.Toggle(SearchPanel, SearchSplitter, SearchColumn, SearchPanelDefaultWidth);
        btnSearchPanel.Content = visible ? "收起面板" : "搜索面板";
    }

    private void BtnSearchPanel_ItemClick(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e) => ToggleSearchPanel();

    #endregion
}
