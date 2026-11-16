using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using QQCPA.Models;

namespace QQCPA.Controls;

/// <summary>
/// 通用「选择导出字段」对话框（普通 WPF Window，无 DevExpress 依赖）。
///
/// 用法：
/// <code>
/// var win = new ExportFieldSelectionWindow(fieldOptions);
/// if (win.ShowDialog() == true)
/// {
///     var selectedKeys = win.GetSelectedKeys(); // 保持传入顺序
///     // 按勾选字段导出；否则中止导出
/// }
/// </code>
///
/// 行为约定：
/// - 默认全部勾选；
/// - 「全选」「全不选」批量切换；
/// - <see cref="ExportFieldOption.IsRequired"/> 字段置灰锁定、恒为勾选，取消无效；
/// - 确定 → DialogResult=true，取消/关闭 → DialogResult=false（调用方中止导出）。
/// </summary>
public partial class ExportFieldSelectionWindow : Window
{
    private readonly List<ExportFieldRow> _rows;

    public ExportFieldSelectionWindow(
        IReadOnlyList<ExportFieldOption> options,
        string title = "选择导出字段")
    {
        ArgumentNullException.ThrowIfNull(options);

        InitializeComponent();

        Title = title ?? "选择导出字段";
        _rows = options.Select(o => new ExportFieldRow(o)).ToList();
        ItemsList.ItemsSource = _rows;
    }

    /// <summary>全选（含必选字段，必选字段本就恒选）</summary>
    public void SelectAll()
    {
        foreach (var row in _rows)
            row.SetChecked(true);
    }

    /// <summary>全不选（对 IsRequired 字段无效，它们保持勾选）</summary>
    public void ClearAll()
    {
        foreach (var row in _rows)
            row.SetChecked(false);
    }

    /// <summary>
    /// 勾选/取消单个字段。IsRequired 字段取消无效（仍保持勾选）。
    /// </summary>
    /// <returns>true 表示状态已生效；false 表示 key 不存在或锁定字段不允许取消。</returns>
    public bool SetChecked(string key, bool isChecked)
    {
        var row = _rows.FirstOrDefault(r => r.Key == key);
        return row != null && row.SetChecked(isChecked);
    }

    /// <summary>
    /// 返回当前勾选的字段 Key，顺序与构造时传入的 options 顺序一致。
    /// 仅在 ShowDialog() == true 后作为导出依据使用。
    /// </summary>
    public IReadOnlyList<string> GetSelectedKeys()
        => _rows.Where(r => r.IsChecked).Select(r => r.Key).ToList();

    private void BtnSelectAll_Click(object sender, RoutedEventArgs e) => SelectAll();

    private void BtnClearAll_Click(object sender, RoutedEventArgs e) => ClearAll();

    private void BtnOk_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    /// <summary>列表行视图模型：绑定复选框；必选字段始终勾选且禁用。</summary>
    private sealed class ExportFieldRow : INotifyPropertyChanged
    {
        private bool _isChecked = true;

        public ExportFieldRow(ExportFieldOption option)
        {
            Key = option.Key;
            Header = option.Header;
            IsRequired = option.IsRequired;
        }

        public string Key { get; }
        public string Header { get; }
        public bool IsRequired { get; }
        public bool IsNotRequired => !IsRequired;

        public bool IsChecked
        {
            get => _isChecked;
            set
            {
                if (IsRequired && !value) return; // 锁定字段不可取消
                if (_isChecked == value) return;
                _isChecked = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
            }
        }

        public bool SetChecked(bool value)
        {
            if (IsRequired && !value) return false;
            IsChecked = value;
            return true;
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }
}
