using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.SystemManagement;

public partial class DictionaryPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private string _selectedCategory = "";
    private List<SysDictionary> _categoryItems = new();

    public DictionaryPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadCategories();
    }

    private void LoadCategories()
    {
        var groups = _db.SysDictionaries.AsNoTracking()
            .GroupBy(d => d.Type)
            .Select(g => new CategoryViewModel { Name = g.Key, Count = g.Count() })
            .OrderBy(c => c.Name)
            .ToList();

        var keepSel = _selectedCategory;
        listCategories.ItemsSource = groups;

        if (!string.IsNullOrEmpty(keepSel))
        {
            var match = groups.FirstOrDefault(g => g.Name == keepSel);
            if (match != null) listCategories.SelectedItem = match;
        }
        if (listCategories.SelectedItem == null && groups.Count > 0)
            listCategories.SelectedIndex = 0;
    }

    private void LoadData()
    {
        if (string.IsNullOrEmpty(_selectedCategory))
        {
            _categoryItems = new List<SysDictionary>();
        }
        else
        {
            _categoryItems = _db.SysDictionaries.AsNoTracking()
                .Where(d => d.Type == _selectedCategory)
                .OrderBy(d => d.Sort).ThenBy(d => d.Name)
                .ToList();
        }
        ApplyFilters();
    }

    private void ApplyFilters()
    {
        IEnumerable<SysDictionary> q = _categoryItems;
        var kw = TxtSearch.Text?.Trim();
        if (!string.IsNullOrEmpty(kw))
            q = q.Where(d => (d.Name ?? "").Contains(kw, System.StringComparison.OrdinalIgnoreCase) ||
                              (d.Des ?? "").Contains(kw, System.StringComparison.OrdinalIgnoreCase));
        var list = q.ToList();
        gridControl.ItemsSource = list;
        DataCountText.Text = $"共 {list.Count} 条字典项";
    }

    private void ListCategories_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (listCategories.SelectedItem is CategoryViewModel cat)
        {
            _selectedCategory = cat.Name;
            LoadData();
        }
    }

    private void TxtSearch_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e) => ApplyFilters();

    private void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new DictionaryEditWindow(_selectedCategory);
        if (win.ShowDialog() == true) { LoadCategories(); LoadData(); }
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysDictionary;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        var win = new DictionaryEditWindow(_selectedCategory, sel);
        if (win.ShowDialog() == true) { LoadCategories(); LoadData(); }
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysDictionary;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        if (MessageBox.Show($"确认删除字典项【{sel.Name}】?", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var dict = _db.SysDictionaries.Find(sel.DictionaryId);
        if (dict != null) { _db.SysDictionaries.Remove(dict); _db.SaveChanges(); LoadCategories(); LoadData(); }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) { LoadCategories(); LoadData(); }

    private void gridControl_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ModifyButton_Click(sender, e);

    public sealed class CategoryViewModel
    {
        public string Name { get; set; }
        public int Count { get; set; }
    }
}
