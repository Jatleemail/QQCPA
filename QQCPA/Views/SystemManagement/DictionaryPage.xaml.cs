using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class DictionaryPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private string _selectedCategory = "";

    public DictionaryPage()
    {
        InitializeComponent();
        LoadCategories();
    }

    private void LoadCategories()
    {
        listCategories.Items.Clear();
        var categories = _db.SysDictionaries
            .Select(d => d.Type)
            .Distinct()
            .OrderBy(t => t)
            .ToList();

        foreach (var cat in categories)
            listCategories.Items.Add(cat);

        if (listCategories.Items.Count > 0)
        {
            listCategories.SelectedIndex = 0;
            _selectedCategory = listCategories.Items[0]?.ToString() ?? "";
            LoadData();
        }
    }

    private void LoadData()
    {
        var query = _db.SysDictionaries.AsQueryable();
        if (!string.IsNullOrEmpty(_selectedCategory))
            query = query.Where(d => d.Type == _selectedCategory);

        gridControl.ItemsSource = query
            .OrderBy(d => d.Type)
            .ThenBy(d => d.Sort)
            .ThenBy(d => d.Name)
            .ToList();
    }

    private void ListCategories_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (listCategories.SelectedItem is string cat)
        {
            _selectedCategory = cat;
            LoadData();
        }
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var win = new DictionaryEditWindow(_selectedCategory);
        if (win.ShowDialog() == true)
        {
            LoadData();
            LoadCategories();
        }
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysDictionary;
        if (sel == null) return;

        var win = new DictionaryEditWindow(_selectedCategory, sel);
        if (win.ShowDialog() == true)
        {
            LoadData();
            LoadCategories();
        }
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysDictionary;
        if (sel == null) return;

        if (MessageBox.Show($"确认删除字典项 \"{sel.Name}\"?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var dict = _db.SysDictionaries.Find(sel.DictionaryId);
            if (dict != null)
            {
                _db.SysDictionaries.Remove(dict);
                _db.SaveChanges();
                LoadData();
            }
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e)
    {
        LoadCategories();
        LoadData();
    }

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysDictionary;
        if (sel == null) return;

        var win = new DictionaryEditWindow(_selectedCategory, sel);
        if (win.ShowDialog() == true)
        {
            LoadData();
            LoadCategories();
        }
    }
}
