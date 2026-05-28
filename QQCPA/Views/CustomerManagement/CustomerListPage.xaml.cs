using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DevExpress.Xpf.Bars;
using DevExpress.Xpf.Grid;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;

namespace QQCPA.Views.CustomerManagement;

public partial class CustomerListPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private List<CustomerListItem> _items = new();
    private string? _moduleId;

    public CustomerListPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        // Pre-filter dictionary subsets for LEFT JOINs
        var customerTypes = _db.SysDictionaries
            .Where(d => d.Type != null && d.Type.Contains("客户类型"));
        var orgTypes = _db.SysDictionaries
            .Where(d => d.Type != null && d.Type.Contains("组织形式"));
        var trades = _db.SysDictionaries
            .Where(d => d.Type != null && d.Type.Contains("所属行业"));
        var statuses = _db.SysDictionaries
            .Where(d => d.Type != null && d.Type.Contains("状态"));

        var query = from c in _db.CustOrganizations
                    join ch in _db.CustChannels
                        on c.Channel equals ch.ChannelId into chG
                    from ch in chG.DefaultIfEmpty()
                    join dct in customerTypes
                        on c.CustomerType equals dct.DictionaryId into dctG
                    from dct in dctG.DefaultIfEmpty()
                    join dot in orgTypes
                        on c.OrganizationType equals dot.DictionaryId into dotG
                    from dot in dotG.DefaultIfEmpty()
                    join dtr in trades
                        on c.Trade equals dtr.DictionaryId into dtrG
                    from dtr in dtrG.DefaultIfEmpty()
                    join dst in statuses
                        on c.Status equals dst.DictionaryId into dstG
                    from dst in dstG.DefaultIfEmpty()
                    orderby c.Name
                    select new CustomerListItem
                    {
                        CustId = c.CustId,
                        Name = c.Name,
                        CustomerTypeName = dct != null ? dct.Name : "",
                        ChannelName = ch != null ? ch.Name : "",
                        SalesName = c.SalesName ?? "",
                        OrganizationTypeName = dot != null ? dot.Name : "",
                        TradeName = dtr != null ? dtr.Name : "",
                        StatusName = dst != null ? dst.Name : "",
                        CreateTime = c.CreateTime
                    };

        _items = query.ToList();

        // Load connection person names and attach to each item
        var allCustIds = _items.Select(i => i.CustId).ToHashSet();
        var cpLookup = _db.CustConnectionPeople
            .Where(cp => allCustIds.Contains(cp.CustId))
            .GroupBy(cp => cp.CustId)
            .ToDictionary(
                g => g.Key,
                g => string.Join("，", g.Select(cp => cp.Name)));

        foreach (var item in _items)
        {
            cpLookup.TryGetValue(item.CustId, out var names);
            item.ConnectionPersonNames = names ?? "";
        }

        gridControl.ItemsSource = _items;
    }

    /// <summary>
    /// 获取当前页面对应的模块 ID（优先使用 Session 中的当前模块，否则从数据库查找）
    /// </summary>
    private string GetModuleId()
    {
        if (!string.IsNullOrEmpty(_moduleId))
            return _moduleId;

        _moduleId = !string.IsNullOrEmpty(Session.CurrentModuleId)
            ? Session.CurrentModuleId
            : _db.SysModules
                .Where(m => m.NavigateUri != null && m.NavigateUri.Contains("CustomerListPage"))
                .Select(m => m.ModuleId)
                .FirstOrDefault() ?? "";

        return _moduleId;
    }

    private bool HasEditPermission() => Session.CanModify(GetModuleId());

    private void BtnAdd_Click(object s, ItemClickEventArgs e)
    {
        var w = new CustomerWindow();
        if (w.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_Click(object s, ItemClickEventArgs e) => EditSelectedCustomer();

    private void BtnDelete_Click(object s, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as CustomerListItem;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除 {sel.Name}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var c = _db.CustOrganizations.Find(sel.CustId);
            if (c != null)
            {
                _db.CustOrganizations.Remove(c);
                _db.SaveChanges();
                LoadData();
            }
        }
    }

    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();

    /// <summary>
    /// 双击列表行时，若有编辑权限则打开编辑对话框（等同于点击"编辑"按钮）
    /// </summary>
    private void GridView_RowDoubleClick(object sender, RowDoubleClickEventArgs e)
    {
        if (!HasEditPermission()) return;
        EditSelectedCustomer();
    }

    private void EditSelectedCustomer()
    {
        var sel = gridControl.GetFocusedRow() as CustomerListItem;
        if (sel != null)
        {
            var entity = _db.CustOrganizations.Find(sel.CustId);
            if (entity != null)
            {
                var w = new CustomerWindow(entity);
                if (w.ShowDialog() == true) LoadData();
            }
        }
    }
}
