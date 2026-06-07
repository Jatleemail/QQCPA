using DevExpress.Xpf.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.CustomerManagement;

/// <summary>
/// 通用选择弹窗（用于销售渠道、业务人员、负责部门等按钮选择场景）。
/// 显示一个可搜索的列表，用户选择后返回选中项。
/// </summary>
public partial class SelectionWindow : DXWindow
{
    private readonly List<SelectionItem> _allItems;
    public SelectionItem? SelectedItem { get; private set; }

    public SelectionWindow(string title, List<SelectionItem> items, string? preselectedId = null)
    {
        InitializeComponent();
        Title = title;
        _allItems = items;

        LstItems.ItemsSource = _allItems;

        // 预选中项
        if (!string.IsNullOrEmpty(preselectedId))
        {
            var pre = _allItems.FirstOrDefault(i => i.Id == preselectedId);
            if (pre != null)
                LstItems.SelectedItem = pre;
        }

        TxtSearch.EditValueChanged += (s, e) => FilterItems();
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
            LstItems.ItemsSource = _allItems
                .Where(i => !string.IsNullOrEmpty(i.Name)
                    && i.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        SelectedItem = LstItems.SelectedItem as SelectionItem;
        if (SelectedItem == null)
        {
            MessageBox.Show("请先选择一个项目", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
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
public sealed record SelectionItem(string Id, string? Name);
