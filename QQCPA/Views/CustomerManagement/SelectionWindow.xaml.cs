using DevExpress.Xpf.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.CustomerManagement;

/// <summary>
/// 通用选择弹窗，支持单选和多选两种模式。
/// 单选：选择一个项目后点确定返回。
/// 多选：勾选多个 CheckBox 后点确定返回所有选中项。
/// </summary>
public partial class SelectionWindow : DXWindow
{
    private readonly List<SelectionItem> _allItems;
    private readonly bool _multiSelect;

    /// <summary>单选模式返回值</summary>
    public SelectionItem? SelectedItem { get; private set; }

    /// <summary>多选模式返回值</summary>
    public List<SelectionItem> SelectedItems { get; private set; } = new();

    /// <summary>
    /// 单选选择窗口
    /// </summary>
    public SelectionWindow(string title, List<SelectionItem> items, string? preselectedId = null)
    {
        InitializeComponent();
        Title = title;
        _allItems = items;
        _multiSelect = false;

        LstItems.DisplayMemberPath = "Name";
        LstItems.ItemsSource = _allItems;

        if (!string.IsNullOrEmpty(preselectedId))
        {
            var pre = _allItems.FirstOrDefault(i => i.Id == preselectedId);
            if (pre != null) LstItems.SelectedItem = pre;
        }

        TxtSearch.EditValueChanged += (s, e) => FilterItems();
    }

    /// <summary>
    /// 多选选择窗口
    /// </summary>
    public SelectionWindow(string title, List<SelectionItem> items, bool multiSelect, IEnumerable<string>? preselectedIds = null)
    {
        InitializeComponent();
        Title = title;
        _allItems = items;
        _multiSelect = multiSelect;

        if (multiSelect)
        {
            // 多选模式：CheckBox + SelectionMode="Multiple"
            LstItems.SelectionMode = SelectionMode.Multiple;
            LstItems.ItemTemplate = CreateCheckBoxTemplate();
            LstItems.ItemsSource = _allItems;

            // 预选
            if (preselectedIds != null)
            {
                var idSet = new HashSet<string>(preselectedIds);
                foreach (var item in _allItems)
                {
                    item.IsSelected = idSet.Contains(item.Id);
                }
            }
        }
        else
        {
            LstItems.DisplayMemberPath = "Name";
            LstItems.ItemsSource = _allItems;
        }

        TxtSearch.EditValueChanged += (s, e) => FilterItems();
    }

    private DataTemplate CreateCheckBoxTemplate()
    {
        var template = new DataTemplate();
        var factory = new FrameworkElementFactory(typeof(CheckBox));
        factory.SetValue(CheckBox.MarginProperty, new Thickness(5, 3, 5, 3));
        factory.SetValue(CheckBox.FontSizeProperty, 13.0);
        factory.SetBinding(CheckBox.ContentProperty, new System.Windows.Data.Binding("Name"));
        factory.SetBinding(CheckBox.IsCheckedProperty, new System.Windows.Data.Binding("IsSelected")
        {
            Mode = System.Windows.Data.BindingMode.TwoWay
        });
        template.VisualTree = factory;
        return template;
    }

    private void FilterItems()
    {
        var keyword = TxtSearch.Text?.Trim();
        if (string.IsNullOrEmpty(keyword))
        {
            LstItems.ItemsSource = _allItems;
        }
        else
        {
            // Name 允许为空：调用方直接拿库里的 Name 建项，历史数据里存在空名行
            // （合同表就有 14 行 Name 为 NULL）。这里若用 i.Name.Contains 会在第一个
            // 空名项上抛 NullReferenceException，异常从 EditValueChanged 里冒出去，
            // 表现为「输入关键字毫无反应、列表不筛选」。
            LstItems.ItemsSource = _allItems
                .Where(i => i.Name?.Contains(keyword, StringComparison.OrdinalIgnoreCase) == true)
                .ToList();
        }
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        if (_multiSelect)
        {
            SelectedItems = _allItems.Where(i => i.IsSelected).ToList();
            if (SelectedItems.Count == 0)
            {
                MessageBox.Show("请至少选择一个项目", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        else
        {
            SelectedItem = LstItems.SelectedItem as SelectionItem;
            if (SelectedItem == null)
            {
                MessageBox.Show("请先选择一个项目", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}

/// <summary>
/// 选择项（通用）
/// </summary>
public sealed record SelectionItem(string Id, string Name)
{
    /// <summary>多选模式下 CheckBox 的选中状态</summary>
    public bool IsSelected { get; set; }
}
