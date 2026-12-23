using DevExpress.Data.Linq;
using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Dynamic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.FinanceManagement;

public partial class ContractFinanceDataSummaryPage : UserControl
{
    private EntityServerModeSource _serverSource;
    private SageLightDbContext _queryDbContext;
    private bool _initialized;
    private List<dynamic> _allRows = new();

    /// <summary>
    /// 合同财务汇总基础SQL，匹配老系统 spGetFinanceListByCondition 的结果。
    /// 老系统原版是每行 10 个相关标量子查询 + 2 个标量函数(F_GetContracttNumber /
    /// F_SplitValueToName)，19827 行合同要跑约 19 秒(CPU)，页面加载约 1 分钟的元凶——
    /// 多语句标量函数不能被 SQL Server 2019+ 内联，整条查询被迫单线程逐行执行。
    /// 这里改成集合式写法(实测同数据 CPU 19s → 1.5s)：
    ///   · 10 个标量子查询 → 5 个预聚合 LEFT JOIN(顺带消掉了同一子查询被算 2~3 遍的重复)
    ///   · F_GetContracttNumber → 直接读存储列 Contract_BaseInfo.ContractNumber(入库时生成回填)
    ///   · F_SplitValueToName(销售名) → SQL 只返回 SalesUserID 原始串，客户端内存映射
    /// </summary>
    private const string BaseSql = @"
SELECT
    c.ContractID,
    ISNULL(c.Name, '') AS Name,
    ISNULL(c.ContractNumber, '') AS ContractNumber,
    ISNULL(rec.Amount, 0) AS AccountReceiveable,
    ISNULL(hr.Amount, 0) AS HasAmount,
    ISNULL(rec.Amount, 0) - ISNULL(hr.Amount, 0) AS NotHasAmount,
    CAST(0 AS money) AS RecivedBalanceAmount,
    ISNULL(pay.Amount, 0) AS Payable,
    ISNULL(hp.Amount, 0) AS HasPayable,
    ISNULL(pay.Amount, 0) - ISNULL(hp.Amount, 0) AS NotPayable,
    CAST(0 AS money) AS PayableBalanceAmount,
    ISNULL(rec.Amount, 0) - ISNULL(pay.Amount, 0) AS Profit,
    ISNULL(inv.Amount, 0) AS InvoiceAmount,
    c.IsSettlement,
    ISNULL(c.Customers, '') AS Customers,
    ISNULL(c.SalesUserID, '') AS SalesUserID,
    ISNULL(ch.Name, '') AS ChannelName,
    c.Annual,
    c.CreateUserID,
    ISNULL(c.EditorID, '') AS EditorId,
    ISNULL(c.ReaderID, '') AS ReaderId,
    CAST(CASE WHEN c.CreateUserID = {0} OR c.EditorID LIKE '%' + {1} + '%' THEN 1 ELSE 0 END AS int) AS IsEditor
FROM Contract_BaseInfo c
LEFT JOIN Cust_Channel ch ON ch.ChannelID = c.ChannelID
LEFT JOIN (SELECT ContractID, SUM(Amount) AS Amount FROM Contract_Receiveable GROUP BY ContractID) rec ON rec.ContractID = c.ContractID
LEFT JOIN (SELECT ContractID, SUM(Amount) AS Amount FROM Fina_HasReceived GROUP BY ContractID) hr ON hr.ContractID = c.ContractID
LEFT JOIN (SELECT ContractID, SUM(Amount) AS Amount FROM Contract_Payable GROUP BY ContractID) pay ON pay.ContractID = c.ContractID
LEFT JOIN (SELECT ContractID, SUM(Amount) AS Amount FROM Fina_HasPayable GROUP BY ContractID) hp ON hp.ContractID = c.ContractID
LEFT JOIN (SELECT ContractID, SUM(Amount) AS Amount FROM Fina_Invoice GROUP BY ContractID) inv ON inv.ContractID = c.ContractID";

    /// <summary>
    /// 合同编号列显示值：已分配时显示真实编号；未分配（NULL/空白）时回退为
    /// 「客户名称[年度][未分配编号]」，客户或年度缺失则省略对应段。
    /// </summary>
    public static string FormatContractNumberDisplay(string contractNumber, string customerName, string annual)
    {
        if (!string.IsNullOrWhiteSpace(contractNumber))
            return contractNumber;

        var annualPart = string.IsNullOrWhiteSpace(annual) ? string.Empty : $"[{annual}]";
        return $"{customerName}{annualPart}[未分配编号]";
    }

    public ContractFinanceDataSummaryPage()
    {
        InitializeComponent();
        Loaded += (s, e) =>
        {
            if (!_initialized)
            {
                _initialized = true;
                InitializeFilters();
                LoadData();
            }
        };
    }

    #region 数据加载

    public void LoadData()
    {
        _queryDbContext?.Dispose();
        _queryDbContext = new SageLightDbContext();

        var currentUserId = Session.CurrentUser?.UserId ?? 0;
        var currentUserIdStr = currentUserId.ToString();

        var parameters = new List<object> { currentUserId, currentUserIdStr };

        var rows = _queryDbContext.ContractFinanceListRows
            .FromSqlRaw(BaseSql, parameters.ToArray())
            .OrderBy(r => r.ContractNumber)
            .ToList();

        // SalesName 在客户端映射(SQL 里逐行调 F_SplitValueToName 是加载慢的主因之一):
        // 用户表很小,一次查全,内存里把 "1,5" 这样的 ID 串翻成名字串。
        var userNameById = _queryDbContext.SysUsers
            .ToDictionary(u => u.UserId, u => u.Name);

        // 客户名同理：编号未分配时编号列要显示「客户[年度][未分配编号]」。
        var customerNameById = _queryDbContext.CustOrganizations
            .ToDictionary(o => o.CustId, o => o.Name);

        var displayNumbers = rows
            .Select(r => FormatContractNumberDisplay(
                r.ContractNumber, JoinNamesById(r.Customers, customerNameById), r.Annual))
            .ToList();

        _allRows = rows.Select((r, i) => (dynamic)new
        {
            r.ContractId, r.Name, r.ContractNumber,
            DisplayNumber = displayNumbers[i],
            r.AccountReceiveable, r.HasAmount, r.NotHasAmount,
            r.RecivedBalanceAmount, r.Payable, r.HasPayable, r.NotPayable,
            r.PayableBalanceAmount, r.Profit, r.InvoiceAmount,
            IsSettlementDisplay = r.IsSettlement == true ? "是" : "否",
            r.IsSettlement, r.Customers,
            SalesName = JoinNamesById(r.SalesUserId, userNameById),
            r.ChannelName,
            r.Annual, r.CreateUserId, r.EditorId, r.ReaderId, r.IsEditor,
            CollectionDetails = new List<object>(),
            PaymentDetails = new List<object>()
        }).ToList<dynamic>();

        // 关键字过滤原先在 SQL 端拼 WHERE(又要逐行调 F_GetContracttNumber 匹配编号),
        // 改在内存做——与 ApplyMemoryFilter 的关键字分支同一套匹配条件。
        var keyword = TxtKeyword?.Text?.Trim();
        var filtered = string.IsNullOrWhiteSpace(keyword)
            ? _allRows
            : _allRows.Where(r =>
                (r.Name?.Contains(keyword) == true) ||
                (r.ContractNumber?.Contains(keyword) == true)).ToList<dynamic>();

        gridControl.ItemsSource = filtered;
        UpdateSummaryFooter();

        // 合同编号既有长编号，也有「客户[年度][未分配编号]」回退串，按内容自适应。
        // 不用 DXGrid 的 BestFit(AllRows)：2 万行要 5~15 秒，这里在数据侧测量（毫秒级）。
        GridColumnWidthFitter.Fit(gridControl.Columns["DisplayNumber"], displayNumbers, "合同编号");
    }

    /// <summary>F_SplitValueToName 的客户端等价:逗号串的每个 ID 翻成名字再拼回逗号串。
    /// 查不到名字的 ID 跳过——与老函数行为一致。销售与客户两列共用。</summary>
    private static string JoinNamesById(string ids, IReadOnlyDictionary<int, string> namesById)
    {
        if (string.IsNullOrWhiteSpace(ids)) return string.Empty;

        var names = new List<string>();
        foreach (var part in ids.Split(','))
        {
            if (int.TryParse(part.Trim(), out var id) && namesById.TryGetValue(id, out var name))
                names.Add(name);
        }
        return string.Join(",", names);
    }

    #endregion

    #region 筛选面板初始化

    private void InitializeFilters()
    {
        using var db = new SageLightDbContext();

        // 客户
        var customers = db.CustOrganizations.OrderBy(c => c.Name)
            .Select(c => new { c.CustId, c.Name }).ToList();
        customers.Insert(0, new { CustId = 0, Name = "全部" });
        CmbCustomer.ItemsSource = customers;
        CmbCustomer.DisplayMember = "Name";
        CmbCustomer.SelectedItem = customers[0];

        // 业务人员（只列业务人员角色授权用户）
        var salesUsers = RoleUserService.GetUsersInRole(db, RoleUserService.BusinessRoleId);
        salesUsers.Insert(0, new SysUser { UserId = 0, Name = "全部" });
        CmbSales.ItemsSource = salesUsers;
        CmbSales.DisplayMember = "Name";
        CmbSales.SelectedItem = salesUsers[0];

        // 渠道
        var channels = db.CustChannels.OrderBy(c => c.Name).ToList();
        channels.Insert(0, new CustChannel { ChannelId = 0, Name = "全部" });
        CmbChannel.ItemsSource = channels;
        CmbChannel.DisplayMember = "Name";
        CmbChannel.SelectedItem = channels[0];

        // 是否结算
        CmbSettlement.ItemsSource = new[] { "全部", "是", "否" };
        CmbSettlement.SelectedIndex = 0;

        // 汇款选项
        CmbPayment.ItemsSource = new[] { "全部", "有汇款", "无汇款", "已完成" };
        CmbPayment.SelectedIndex = 0;

        // 年度筛选
        var annuals = db.ContractBaseInfos
            .Where(c => c.Annual != null)
            .Select(c => c.Annual)
            .Distinct()
            .OrderByDescending(a => a)
            .ToList();
        annuals.Insert(0, "全部");
        CmbAnnual.ItemsSource = annuals;
        CmbAnnual.SelectedIndex = 0;
    }

    #endregion

    #region 筛选事件

    private void TxtKeyword_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
        => ApplyMemoryFilter();

    private void Filter_Changed(object sender, RoutedEventArgs e)
        => ApplyMemoryFilter();

    /// <summary>可搜索下拉（客户/业务人员/渠道）选中后触发；输入过滤阶段不改 EditValue，不会误触发。</summary>
    private void LookupFilter_Changed(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
        => ApplyMemoryFilter();

    private void BtnSearch_Click(object sender, RoutedEventArgs e)
        => LoadData();

    private void ApplyMemoryFilter()
    {
        if (_allRows == null || _allRows.Count == 0) return;

        var filtered = _allRows.AsEnumerable();
        var keyword = TxtKeyword?.Text?.Trim();

        if (!string.IsNullOrWhiteSpace(keyword))
            filtered = filtered.Where(r =>
                (r.Name?.Contains(keyword) == true) ||
                (r.ContractNumber?.Contains(keyword) == true));

        // 客户筛选：用选中项的 Name（LookUpEdit 的 Text 在输入过滤阶段是搜索词，不能当客户名）
        if (CmbCustomer.SelectedItem is { } cust
            && cust.GetType().GetProperty("CustId")?.GetValue(cust) is int custId && custId > 0
            && cust.GetType().GetProperty("Name")?.GetValue(cust) is string customerName)
            filtered = filtered.Where(r => r.Customers?.Contains(customerName) == true);

        // 渠道筛选
        if (CmbChannel.SelectedItem is CustChannel ch && ch.ChannelId > 0)
            filtered = filtered.Where(r => r.ChannelName == ch.Name);

        // 是否结算
        if (CmbSettlement.SelectedIndex == 1)
            filtered = filtered.Where(r => r.IsSettlement == true);
        else if (CmbSettlement.SelectedIndex == 2)
            filtered = filtered.Where(r => r.IsSettlement != true);

        // 汇款选项
        if (CmbPayment.SelectedIndex == 1)
            filtered = filtered.Where(r => (decimal)(r.HasAmount ?? 0m) > 0);
        else if (CmbPayment.SelectedIndex == 2)
            filtered = filtered.Where(r => (decimal)(r.HasAmount ?? 0m) == 0);
        else if (CmbPayment.SelectedIndex == 3)
            filtered = filtered.Where(r => (decimal)(r.NotHasAmount ?? 0m) == 0);

        // 年度筛选
        if (CmbAnnual.SelectedIndex > 0 && CmbAnnual.SelectedItem is string annual && annual != "全部")
            filtered = filtered.Where(r => r.Annual == annual);

        gridControl.ItemsSource = filtered.ToList();
        UpdateSummaryFooter();
    }

    #endregion

    #region 汇总栏

    private void UpdateSummaryFooter()
    {
        var rows = gridControl.ItemsSource as IEnumerable<dynamic>;
        if (rows == null) return;

        var list = rows.ToList();
        TxtSumReceiveable.Text = list.Sum(r => (decimal)(r.AccountReceiveable ?? 0m)).ToString("N2");
        TxtSumHasAmount.Text = list.Sum(r => (decimal)(r.HasAmount ?? 0m)).ToString("N2");
        TxtSumNotHasAmount.Text = list.Sum(r => (decimal)(r.NotHasAmount ?? 0m)).ToString("N2");
        TxtSumProfit.Text = list.Sum(r => (decimal)(r.Profit ?? 0m)).ToString("N2");
        TxtSumPayable.Text = list.Sum(r => (decimal)(r.Payable ?? 0m)).ToString("N2");
        TxtSumHasPayable.Text = list.Sum(r => (decimal)(r.HasPayable ?? 0m)).ToString("N2");
        TxtSumNotPayable.Text = list.Sum(r => (decimal)(r.NotPayable ?? 0m)).ToString("N2");
        TxtSumInvoice.Text = list.Sum(r => (decimal)(r.InvoiceAmount ?? 0m)).ToString("N2");
    }

    #endregion

    #region Grid 事件

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
    {
        var count = gridControl.VisibleRowCount;
        // 不在此处更新文本，汇总在底部
    }

    private void ContractNumber_Click(object sender, MouseButtonEventArgs e)
    {
        var row = gridControl.GetFocusedRow() as dynamic;
        if (row == null) return;

        using var db = new SageLightDbContext();
        var contract = db.ContractBaseInfos.Find((int)row.ContractId);
        if (contract != null)
        {
            var window = new CustomerManagement.ContractWindow(contract, Session.CurrentModuleId);
            window.ShowDialog();
            LoadData();
        }
    }

    private void BtnSettlement_Click(object sender, RoutedEventArgs e)
    {
        var row = gridControl.GetFocusedRow() as dynamic;
        if (row == null) return;

        using var db = new SageLightDbContext();
        var contract = db.ContractBaseInfos.Find((int)row.ContractId);
        if (contract != null)
        {
            contract.IsSettlement = !(contract.IsSettlement ?? false);
            db.SaveChanges();

            // 保存后要整页重载(结算与各行金额都来自那条聚合查询),重载这段由等待画面盖住——
            // 用户报告「点修改后很慢、毫无反馈」卡的就是这一段。
            WaitOverlay.Run(Window.GetWindow(this), "正在更新结算状态…", LoadData);
        }
    }

    #endregion

    #region 导出

    public void ExportToExcel()
    {
        string? path = null;
        var exported = GridExportHelper.ExportWithFieldSelection(gridView, "选择导出字段", () =>
        {
            var dialog = new System.Windows.Forms.SaveFileDialog
            {
                Filter = "Excel Files (*.xlsx)|*.xlsx",
                FileName = $"合同财务汇总_{DateTime.Now:yyyyMMdd}.xlsx"
            };
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return null;
            path = dialog.FileName;
            return path;
        });
        if (!exported) return;

        MessageBox.Show("导出成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    #endregion

    #region 搜索面板显隐

    /// <summary>搜索面板展开宽度：维持老系统 310px 查询面板的量级。</summary>
    private const double SearchPanelDefaultWidth = 310;

    /// <summary>切换搜索面板（面板 + Splitter + 列宽一起切，拖过的宽度记在面板上）。</summary>
    private void ToggleSearchPanel()
    {
        var visible = SearchPanelToggle.Toggle(SearchPanel, SearchSplitter, SearchColumn, SearchPanelDefaultWidth);
        SearchToggleBtn.Content = visible ? "收起面板" : "搜索面板";
    }

    private void SearchToggleBtn_Click(object sender, RoutedEventArgs e) => ToggleSearchPanel();

    #endregion
}
