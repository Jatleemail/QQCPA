using DevExpress.Data.Linq;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.CustomerManagement;

public partial class CustomerListPage : UserControl
{
    private EntityServerModeSource _serverSource;
    private SageLightDbContext _queryDbContext;
    private bool _initialized;

    /// <summary>
    /// 内联 SQL 查询：通过 LEFT JOIN Sys_Dictionary 翻译字典字段，
    /// 通过 STRING_AGG 聚合联系人。无需创建 SQL VIEW 数据库对象。
    /// 使用参数化查询防止 SQL 注入。
    /// </summary>
    private const string CustomerListSql = @"
SELECT
    c.CustID,
    c.Name,
    ISNULL(d1.Name, '') AS CustomerTypeName,
    ISNULL(ch.Name, '') AS ChannelName,
    ISNULL(c.SalesName, '') AS SalesName,
    ISNULL(cp.ContactNames, '') AS ConnectionPersonNames,
    ISNULL(d2.Name, '') AS OrganizationTypeName,
    ISNULL(d3.Name, '') AS TradeName,
    ISNULL(d4.Name, '') AS StatusName,
    c.CreateTime
FROM Cust_Organization c
LEFT JOIN Sys_Dictionary d1
    ON d1.Type = @p0 AND d1.DictionaryID = c.CustomerType
LEFT JOIN Cust_Channel ch
    ON ch.ChannelID = c.Channel
LEFT JOIN Sys_Dictionary d2
    ON d2.Type = @p1 AND d2.DictionaryID = c.OrganizationType
LEFT JOIN Sys_Dictionary d3
    ON d3.Type = @p2 AND d3.DictionaryID = c.Trade
LEFT JOIN Sys_Dictionary d4
    ON d4.Type = @p3 AND d4.DictionaryID = c.Status
LEFT JOIN (
    SELECT CustID, STRING_AGG(Name, ', ') AS ContactNames
    FROM Cust_ConnectionPerson
    GROUP BY CustID
) cp ON cp.CustID = c.CustID";

    public CustomerListPage()
    {
        InitializeComponent();
        Loaded += (s, e) =>
        {
            if (!_initialized)
            {
                _initialized = true;
                InitializeServerMode();
            }
        };
        Unloaded += (s, e) => DisposeServerMode();
    }

    #region EntityServerModeSource 生命周期

    /// <summary>
    /// 初始化 EntityServerModeSource，通过 FromSqlRaw 执行内联 SQL 查询。
    /// 字典翻译和联系人聚合在 SQL 层完成，所有列为普通绑定列。
    /// 支持服务端排序、筛选（DevExpress 自动将 OrderBy/Where 下推到 SQL）。
    /// </summary>
    private void InitializeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();

        _queryDbContext = new SageLightDbContext();

        var queryable = _queryDbContext.CustomerListRows
            .FromSqlRaw(CustomerListSql,
                "CustomerType",
                "OrganizationalType",
                "Industry",
                "Status");

        _serverSource = new EntityServerModeSource
        {
            ElementType = typeof(CustomerListRow),
            KeyExpression = nameof(CustomerListRow.CustId),
            DefaultSorting = nameof(CustomerListRow.Name),
            QueryableSource = queryable
        };

        gridControl.ItemsSource = _serverSource;
    }

    /// <summary>
    /// 页面卸载时释放 DbContext 和数据源。
    /// </summary>
    private void DisposeServerMode()
    {
        _serverSource?.Dispose();
        _queryDbContext?.Dispose();
        _serverSource = null;
        _queryDbContext = null;
    }

    #endregion

    #region 事件处理器

    private void GridView_RowDoubleClick(object sender, RowDoubleClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not CustomerListRow row)
            return;

        OpenCustomerEdit(row.CustId);
    }

    private void NameColumn_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not CustomerListRow row)
            return;

        OpenCustomerEdit(row.CustId);
    }

    /// <summary>
    /// 打开客户编辑窗口（带权限检查）。
    /// 检查当前模块的修改权限，有权限则打开编辑窗口，无权限则提示。
    /// </summary>
    private void OpenCustomerEdit(int custId)
    {
        if (!Session.CanModify(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有修改客户信息的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        using var db = new SageLightDbContext();
        var entity = db.CustOrganizations.Find(custId);
        if (entity == null)
        {
            MessageBox.Show("未找到该客户记录", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new CustomerWindow(entity, Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            RefreshData();
    }

    private void BtnAdd_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (!Session.CanCreate(Session.CurrentModuleId))
        {
            MessageBox.Show("您没有新增客户的权限", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new CustomerWindow(moduleCode: Session.CurrentModuleId);
        if (window.ShowDialog() == true)
            RefreshData();
    }

    private void BtnEdit_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not CustomerListRow row)
            return;

        OpenCustomerEdit(row.CustId);
    }

    private void BtnDelete_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not CustomerListRow row)
            return;

        var result = MessageBox.Show(
            $"确定要删除客户「{row.Name}」吗？",
            "确认删除",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes)
            return;

        using var db = new SageLightDbContext();
        var entity = db.CustOrganizations.Find(row.CustId);
        if (entity != null)
        {
            db.CustOrganizations.Remove(entity);
            db.SaveChanges();
            RefreshData();
        }
    }

    private void BtnRefresh_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        RefreshData();
    }

    /// <summary>
    /// 刷新数据：调用 Reload() 重新执行 SQL 查询，保留排序/筛选状态。
    /// </summary>
    private void RefreshData()
    {
        _serverSource?.Reload();
    }

    #endregion
}
