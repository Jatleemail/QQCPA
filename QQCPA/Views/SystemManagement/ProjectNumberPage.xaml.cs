using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.SystemManagement;

public partial class ProjectNumberPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private List<NumberRuleViewModel> _all = new();
    private List<NumberRuleViewModel> _filtered = new();
    private Dictionary<byte, string> _instMap = new();
    private Dictionary<short, string> _refMap = new();
    private Dictionary<int, string> _svcMap = new();

    // 分页
    private int _pageIndex;       // 0-based
    private int _pageSize = 20;
    private int TotalPages => _pageSize <= 0 ? 1 : (int)System.Math.Ceiling(_filtered.Count / (double)_pageSize);

    public ProjectNumberPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        InitPageSizeCombo();
        LoadDropdowns();
        LoadData();
    }

    private void InitPageSizeCombo()
    {
        CmbPageSize.ItemsSource = new[] { "20", "50", "100", "全部" };
        CmbPageSize.EditValue = "20";
    }

    private void LoadDropdowns()
    {
        var insts = _db.SysInstitutions.AsNoTracking().OrderBy(i => i.Sort).ThenBy(i => i.Name).ToList();
        _instMap = insts.ToDictionary(i => i.InstitutionId, i => i.Name);

        _refMap = _db.SysReferenceNumbers.AsNoTracking()
            .ToDictionary(r => r.ReferenceId, r => r.Name);

        _svcMap = _db.SysFileDictionaries.AsNoTracking()
            .ToDictionary(d => d.FileDictionaryId, d => d.Name);

        var instList = new List<SysInstitution> { new SysInstitution { InstitutionId = 0, Name = "<全部>" } };
        instList.AddRange(insts);
        CmbInstFilter.ItemsSource = instList;
        CmbInstFilter.EditValue = (byte)0;
    }

    private void LoadData()
    {
        var rules = _db.ProjNumberRules.AsNoTracking()
            .OrderBy(r => r.Annual).ThenBy(r => r.Sort).ToList();
        _all = rules.Select(r => new NumberRuleViewModel
        {
            NumberRoleId = r.NumberRoleId,
            Annual = r.Annual,
            InstitutionId = r.InstitutionId,
            InstitutionName = _instMap.TryGetValue(r.InstitutionId, out var i) ? i : r.InstitutionId.ToString(),
            ReferenceId = r.ReferenceId,
            ReferenceName = _refMap.TryGetValue(r.ReferenceId, out var rn) ? rn : "",
            ServiceTypeId = r.ServiceTypeId,
            ServiceTypeName = _svcMap.TryGetValue(r.ServiceTypeId, out var sn) ? sn : "",
            MarkName = r.MarkName,
            DigitCapacity = r.DigitCapacity,
            InitialNumber = r.InitialNumber,
            SequenceNumber = r.SequenceNumber,
            Expression = r.Expression,
            Sort = r.Sort
        }).ToList();

        var annuals = new List<object> { "<全部>" };
        annuals.AddRange(_all.Select(x => x.Annual).Distinct().OrderByDescending(s => s));
        CmbAnnualFilter.ItemsSource = annuals;
        if (CmbAnnualFilter.EditValue == null) CmbAnnualFilter.EditValue = "<全部>";

        ApplyFilters();
    }

    private void ApplyFilters()
    {
        IEnumerable<NumberRuleViewModel> q = _all;
        var ann = CmbAnnualFilter.EditValue?.ToString();
        if (!string.IsNullOrEmpty(ann) && ann != "<全部>")
            q = q.Where(x => x.Annual == ann);
        if (CmbInstFilter.EditValue is byte b && b != 0)
            q = q.Where(x => x.InstitutionId == b);
        _filtered = q.ToList();
        _pageIndex = 0;
        RenderPage();
    }

    private void RenderPage()
    {
        IEnumerable<NumberRuleViewModel> page = _filtered;
        if (_pageSize > 0)
            page = _filtered.Skip(_pageIndex * _pageSize).Take(_pageSize);
        var list = page.ToList();
        gridControl.ItemsSource = list;
        DataCountText.Text = $"共 {_filtered.Count} 条规则";
        if (TxtPageInfo != null)
            TxtPageInfo.Text = _pageSize <= 0
                ? "全部"
                : $"第 {(_filtered.Count == 0 ? 0 : _pageIndex + 1)} / {System.Math.Max(TotalPages, 1)} 页";
        UpdatePageButtonState();
    }

    private void UpdatePageButtonState()
    {
        var hasPrev = _pageSize > 0 && _pageIndex > 0;
        var hasNext = _pageSize > 0 && _pageIndex < TotalPages - 1;
        if (BtnFirstPage != null) BtnFirstPage.IsEnabled = hasPrev;
        if (BtnPrevPage != null) BtnPrevPage.IsEnabled = hasPrev;
        if (BtnNextPage != null) BtnNextPage.IsEnabled = hasNext;
        if (BtnLastPage != null) BtnLastPage.IsEnabled = hasNext;
    }

    private void CmbPageSize_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        var val = CmbPageSize.EditValue?.ToString();
        _pageSize = val switch
        {
            "全部" => 0,
            "50" => 50,
            "100" => 100,
            _ => 20
        };
        _pageIndex = 0;
        RenderPage();
    }

    private void BtnFirstPage_Click(object sender, RoutedEventArgs e) { _pageIndex = 0; RenderPage(); }
    private void BtnPrevPage_Click(object sender, RoutedEventArgs e) { if (_pageIndex > 0) { _pageIndex--; RenderPage(); } }
    private void BtnNextPage_Click(object sender, RoutedEventArgs e) { if (_pageIndex < TotalPages - 1) { _pageIndex++; RenderPage(); } }
    private void BtnLastPage_Click(object sender, RoutedEventArgs e) { _pageIndex = System.Math.Max(0, TotalPages - 1); RenderPage(); }

    private void Filter_Changed(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e) => ApplyFilters();

    private void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new ProjectNumberEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as NumberRuleViewModel;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        var rule = _db.ProjNumberRules.AsNoTracking().FirstOrDefault(r => r.NumberRoleId == sel.NumberRoleId);
        if (rule == null) return;
        var win = new ProjectNumberEditWindow(rule);
        if (win.ShowDialog() == true) LoadData();
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as NumberRuleViewModel;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        if (MessageBox.Show($"确认删除编号规则【{sel.Annual} {sel.MarkName}】?", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var r = _db.ProjNumberRules.Find(sel.NumberRoleId);
        if (r != null) { _db.ProjNumberRules.Remove(r); _db.SaveChanges(); LoadData(); }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadData();

    private void gridControl_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ModifyButton_Click(sender, e);

    public sealed class NumberRuleViewModel
    {
        public int NumberRoleId { get; set; }
        public string Annual { get; set; }
        public byte InstitutionId { get; set; }
        public string InstitutionName { get; set; }
        public short ReferenceId { get; set; }
        public string ReferenceName { get; set; }
        public int ServiceTypeId { get; set; }
        public string ServiceTypeName { get; set; }
        public string MarkName { get; set; }
        public byte DigitCapacity { get; set; }
        public int InitialNumber { get; set; }
        public int? SequenceNumber { get; set; }
        public string Expression { get; set; }
        public int? Sort { get; set; }
    }
}
