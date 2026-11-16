using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using QQCPA.Helpers;
using QQCPA.Services;

namespace QQCPA.Views.SystemManagement;

/// <summary>
/// 服务类型 / 子服务类型管理（系统管理 008013）。
///
/// 数据源与业务规则全部在 <see cref="ServiceTypeService"/>（Sys_FileDictionary 中
/// FileType='ServiceSystem' 的节点）：Level 1 = 业务大类（严格只读）、Level 2 = 服务类型、
/// Level 3+ = 子服务类型。页面只负责树/表单与权限闸门：
///   · 三个 *ForTest 方法先做 <see cref="Session.CanCreate/CanModify/CanDelete"/> 判断再调服务层；
///   · 所有 UI 事件处理器只调用 *ForTest，不绕过权限直接改库；
///   · 删除守卫顺序由 ServiceTypeService.CanDelete 决定，页面只显示原因。
/// 不做事件总线：主窗口切页会重建本页，树在构造/Loaded 时重新查库即反映最新数据。
/// </summary>
public partial class ServiceTypePage : UserControl
{
    public const string ModuleId = "008013";

    private const string RootName = "服务体系";

    private readonly ServiceTypeService _service = new();

    private List<ServiceTypeNode> _all = new();
    private Dictionary<int, ServiceTypeNode> _byId = new();
    private int? _selectedId;
    private ServiceTypeNode _selectedNode;

    /// <summary>新增模式：true 时保存走 Create，父级取自 <see cref="_createParentId"/>。</summary>
    private bool _isCreating;
    private int? _createParentId;

    public ServiceTypePage()
    {
        InitializeComponent();
        ResetForm();
    }

    // ============================ 公开直测缝（本仓无 InternalsVisibleTo） ============================

    /// <summary>新增服务类型/子服务类型；无新增权限时抛 <see cref="UnauthorizedAccessException"/>。</summary>
    public int CreateForTest(int parentId, string name, short? sort = null)
    {
        EnsurePermission(Session.CanCreate(ModuleId), "无新增权限");
        return _service.Create(parentId, name, sort);
    }

    /// <summary>改名/改排序；无修改权限时抛 <see cref="UnauthorizedAccessException"/>。
    /// 注意服务层的 sort 为 null 会清空排序——页面编辑流程必须传当前排序值。</summary>
    public void UpdateForTest(int id, string name, short? sort = null)
    {
        EnsurePermission(Session.CanModify(ModuleId), "无修改权限");
        _service.Update(id, name, sort);
    }

    /// <summary>删除叶子节点；无删除权限时抛 <see cref="UnauthorizedAccessException"/>。</summary>
    public void DeleteForTest(int id)
    {
        EnsurePermission(Session.CanDelete(ModuleId), "无删除权限");
        _service.Delete(id);
    }

    /// <summary>测试未把页面挂到窗口时 Loaded 不会触发，用它显式加载树。</summary>
    public void ReloadForTest() => ReloadTree();

    // ============================ 页面生命周期 ============================

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        ApplyPermissionState();
        ReloadTree(_selectedId);
    }

    private void ApplyPermissionState()
    {
        BtnAddServiceType.IsEnabled = Session.CanCreate(ModuleId);
        BtnAddSubType.IsEnabled = Session.CanCreate(ModuleId);
        BtnRefresh.IsEnabled = true;
        BtnDelete.IsEnabled = Session.CanDelete(ModuleId);
        BtnSave.IsEnabled = false;
    }

    // ============================ 树 ============================

    /// <summary>重建树（虚拟根「服务体系」+ 全部业务节点），并尽量恢复选中。
    /// 搜索词非空时只保留匹配节点及其祖先，并展开命中路径。</summary>
    private void ReloadTree(int? selectId = null)
    {
        var keepId = selectId ?? _selectedId;
        _all = _service.GetAll();
        _byId = _all.ToDictionary(n => n.Id);
        var byParent = _all.Where(n => n.ParentId is int).ToLookup(n => n.ParentId!.Value);
        var term = (TxtSearch.EditValue as string)?.Trim() ?? string.Empty;

        treeView.Items.Clear();
        var root = new TreeViewItem
        {
            Header = NodeHeader(RootName, false),
            Tag = 0,
            IsExpanded = true
        };
        AutomationProperties.SetName(root, RootName);

        foreach (var node in _all.Where(IsTopLevel))
        {
            if (IsVisible(node, term, byParent))
                root.Items.Add(BuildItem(node, term, byParent));
        }
        treeView.Items.Add(root);

        if (keepId is int id && FindTreeItem(treeView.Items, id) is TreeViewItem item)
        {
            ExpandAncestors(item);
            item.IsSelected = true;
            if (_byId.TryGetValue(id, out var node)) ShowNode(node);
        }
        else
        {
            ResetForm();
        }
    }

    /// <summary>虚拟根的直接子节点：Level 1，或父链断了/指向用户目录的历史业务节点。</summary>
    private bool IsTopLevel(ServiceTypeNode node) =>
        node.Level == 1 || node.ParentId is not int p || p <= 0 || !_byId.ContainsKey(p);

    /// <summary>搜索过滤：名称命中，或子孙中有命中（保留祖先）。</summary>
    private static bool IsVisible(ServiceTypeNode node, string term,
        ILookup<int, ServiceTypeNode> byParent)
    {
        if (string.IsNullOrEmpty(term)) return true;
        if ((node.Name ?? string.Empty).IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) return true;
        return byParent[node.Id].Any(child => IsVisible(child, term, byParent));
    }

    private static TreeViewItem BuildItem(ServiceTypeNode node, string term,
        ILookup<int, ServiceTypeNode> byParent)
    {
        var item = new TreeViewItem
        {
            Header = NodeHeader(node.Name, node.IsLegacy),
            Tag = node.Id,
            IsExpanded = !string.IsNullOrEmpty(term)   // 搜索时整条命中路径都展开
        };
        AutomationProperties.SetName(item, node.Name);

        foreach (var child in byParent[node.Id])
        {
            if (IsVisible(child, term, byParent))
                item.Items.Add(BuildItem(child, term, byParent));
        }
        return item;
    }

    /// <summary>节点标题：名称 +（初始节点）灰色「初始」小标签。</summary>
    private static StackPanel NodeHeader(string name, bool isLegacy)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(new TextBlock
        {
            Text = name,
            VerticalAlignment = VerticalAlignment.Center
        });
        if (isLegacy)
        {
            panel.Children.Add(new TextBlock
            {
                Text = "初始",
                Margin = new Thickness(6, 0, 0, 0),
                FontSize = 11,
                Foreground = Brushes.Gray,
                VerticalAlignment = VerticalAlignment.Center
            });
        }
        return panel;
    }

    private static TreeViewItem FindTreeItem(ItemCollection items, int id)
    {
        foreach (var obj in items)
        {
            if (obj is not TreeViewItem item) continue;
            if (item.Tag is int tag && tag == id) return item;
            var found = FindTreeItem(item.Items, id);
            if (found != null) return found;
        }
        return null;
    }

    private static void ExpandAncestors(TreeViewItem item)
    {
        for (var parent = item.Parent as TreeViewItem; parent != null; parent = parent.Parent as TreeViewItem)
            parent.IsExpanded = true;
    }

    private void Tree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is not TreeViewItem item || item.Tag is not int id) return;
        if (id <= 0)
        {
            ResetForm();
            return;
        }
        ShowNode(_byId.TryGetValue(id, out var node) ? node : null);
    }

    // ============================ 右侧表单 ============================

    private void ShowNode(ServiceTypeNode node)
    {
        _isCreating = false;
        _createParentId = null;

        if (node == null)
        {
            ResetForm();
            return;
        }

        _selectedNode = node;
        _selectedId = node.Id;

        TxtName.EditValue = node.Name;
        // SpinEdit 的 EditValue 是 decimal：显式转，别塞 boxed short（ReadSort 靠 decimal 判断有无值）。
        TxtSort.EditValue = (decimal?)node.Sort;
        TxtParent.Text = BuildParentPath(node);
        TxtType.Text = TypeLabel(node.Level);
        TxtCreated.Text = FormatCreated(node);
        TxtOrigin.Text = node.IsLegacy ? "初始数据（不可删除）" : "新增";

        var level1 = node.Level == 1;                       // 业务大类严格只读
        var canModify = Session.CanModify(ModuleId) && !level1;
        TxtName.IsEnabled = canModify;
        TxtSort.IsEnabled = canModify;
        BtnSave.IsEnabled = canModify;
        BtnCancelEdit.IsEnabled = !level1;
        BtnDelete.IsEnabled = !node.IsLegacy && Session.CanDelete(ModuleId);
    }

    private void ResetForm()
    {
        _isCreating = false;
        _createParentId = null;
        _selectedNode = null;
        _selectedId = null;

        TxtName.EditValue = null;
        TxtSort.EditValue = null;
        TxtParent.Text = string.Empty;
        TxtType.Text = string.Empty;
        TxtCreated.Text = string.Empty;
        TxtOrigin.Text = string.Empty;
        TxtName.IsEnabled = false;
        TxtSort.IsEnabled = false;
        BtnSave.IsEnabled = false;
        BtnCancelEdit.IsEnabled = false;
        BtnDelete.IsEnabled = false;
    }

    /// <summary>上级路径：从虚拟根到父节点，按名称链拼。</summary>
    private string BuildParentPath(ServiceTypeNode node)
    {
        var names = new List<string>();
        var current = node;
        var guard = 0;
        while (current.ParentId is int pid && _byId.TryGetValue(pid, out var parent) && guard++ < 20)
        {
            names.Insert(0, parent.Name);
            current = parent;
        }
        names.Insert(0, RootName);
        return string.Join(" / ", names);
    }

    /// <summary>与 FileDictionaryRules.ColumnTypeLabel 同义：Level 2 才是「服务类型」。</summary>
    private static string TypeLabel(byte level) => level switch
    {
        1 => "业务大类",
        2 => "服务类型",
        _ => "子服务类型"
    };

    private static string FormatCreated(ServiceTypeNode node)
    {
        if (node.CreateTime is not DateTime time) return "—";
        var text = time.ToString("yyyy-MM-dd HH:mm");
        return node.CreateUserId is int uid ? $"{text} / uid {uid}" : text;
    }

    /// <summary>按层级找当前节点自身或其祖先（新增父级定位用）。</summary>
    private ServiceTypeNode FindAncestorAtLevel(ServiceTypeNode node, byte level)
    {
        var guard = 0;
        while (node != null && guard++ < 20)
        {
            if (node.Level == level) return node;
            node = node.ParentId is int pid && _byId.TryGetValue(pid, out var parent) ? parent : null;
        }
        return null;
    }

    private short? NextSort(int parentId)
    {
        var max = _all.Where(n => n.ParentId == parentId).Max(n => n.Sort);
        return (short)((max ?? 0) + 1);
    }

    private void EnterCreateMode(int parentId, byte childLevel)
    {
        _byId.TryGetValue(parentId, out var parent);
        _isCreating = true;
        _createParentId = parentId;
        _selectedNode = parent;
        _selectedId = parentId;

        TxtName.EditValue = string.Empty;
        TxtSort.EditValue = (decimal)(NextSort(parentId) ?? 0);
        TxtParent.Text = parent == null
            ? string.Empty
            : BuildParentPath(parent) + " / " + parent.Name;
        TxtType.Text = TypeLabel(childLevel);
        TxtCreated.Text = "—";
        TxtOrigin.Text = "新增";

        var canCreate = Session.CanCreate(ModuleId);
        TxtName.IsEnabled = canCreate;
        TxtSort.IsEnabled = canCreate;
        BtnSave.IsEnabled = canCreate;
        BtnCancelEdit.IsEnabled = true;
        BtnDelete.IsEnabled = false;
        TxtStatus.Text = "新增模式：填写名称与排序后保存";
        TxtName.Focus();
    }

    // ============================ 工具栏事件 ============================

    private void BtnAddServiceType_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanCreate(ModuleId))
        {
            ShowError("无新增权限");
            return;
        }
        var parent = FindAncestorAtLevel(_selectedNode, 1);
        if (parent == null)
        {
            TxtStatus.Text = "请先选择一个业务大类";
            MessageBox.Show("请先选择一个业务大类", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        EnterCreateMode(parent.Id, 2);
    }

    private void BtnAddSubType_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanCreate(ModuleId))
        {
            ShowError("无新增权限");
            return;
        }
        var parent = FindAncestorAtLevel(_selectedNode, 2);
        if (parent == null)
        {
            TxtStatus.Text = "请先选择一个服务类型";
            MessageBox.Show("请先选择一个服务类型", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        EnterCreateMode(parent.Id, 3);
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var name = ((TxtName.EditValue as string) ?? string.Empty).Trim();
        // 服务层 sort=null 会清空排序：编辑流程必须带所选节点的当前排序值。
        // SpinEdit 取不到值时回退到节点当前 Sort，绝不因界面空值把排序清掉。
        var sort = _isCreating ? ReadSort() : ReadSort() ?? _selectedNode?.Sort;

        try
        {
            if (_isCreating)
            {
                if (_createParentId is not int parentId) return;
                var id = CreateForTest(parentId, name, sort);
                TxtStatus.Text = "已保存";
                ReloadTree(id);
                return;
            }

            if (_selectedNode == null)
            {
                TxtStatus.Text = "请先选择一个节点";
                return;
            }
            if (_selectedNode.Level == 1)
            {
                MessageBox.Show("一级业务大类只读", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (_selectedNode.IsLegacy &&
                !string.Equals(name, _selectedNode.Name, StringComparison.Ordinal))
            {
                if (MessageBox.Show("改名会影响历史项目/报告的显示，确认继续？", "确认改名",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                    return;
            }

            var id2 = _selectedNode.Id;
            UpdateForTest(id2, name, sort);
            TxtStatus.Text = "已保存";
            ReloadTree(id2);
        }
        catch (Exception ex) when (ex is ArgumentException
                                    || ex is InvalidOperationException
                                    || ex is UnauthorizedAccessException)
        {
            ShowError(ex.Message);
        }
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (_isCreating || _selectedNode == null)
        {
            TxtStatus.Text = "请先选择一个节点";
            return;
        }

        // 守卫顺序与原因由服务层决定，页面只显示，不绕过。
        var check = _service.CanDelete(_selectedNode.Id);
        if (!check.CanDelete)
        {
            TxtStatus.Text = check.Reason;
            MessageBox.Show(check.Reason, "不能删除", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (MessageBox.Show($"确定删除「{_selectedNode.Name}」吗？", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var id = _selectedNode.Id;
        try
        {
            DeleteForTest(id);
            TxtStatus.Text = "已删除";
            _selectedId = null;
            ReloadTree();
        }
        catch (Exception ex) when (ex is ArgumentException
                                    || ex is InvalidOperationException
                                    || ex is UnauthorizedAccessException)
        {
            ShowError(ex.Message);
        }
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => ReloadTree(_selectedId);

    private void Search_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e) =>
        ReloadTree(_selectedId);

    private void BtnCancelEdit_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedId is int id) ReloadTree(id);
        else
        {
            ResetForm();
            if (treeView.Items.Count > 0 && treeView.Items[0] is TreeViewItem root)
                root.IsSelected = true;
        }
    }

    // ============================ 辅助 ============================

    private short? ReadSort() => TxtSort.EditValue is decimal value ? (short)value : null;

    private void ShowError(string message)
    {
        TxtStatus.Text = message;
        MessageBox.Show(message, "操作失败", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private static void EnsurePermission(bool allowed, string message)
    {
        if (!allowed) throw new UnauthorizedAccessException(message);
    }
}
