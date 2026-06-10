using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace QQCPA.Views.SystemManagement;

public partial class WorkFlowNodePage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private readonly int _flowTypeId;
    private readonly string _flowTypeName;
    private Dictionary<int, string> _userMap = new();
    private Dictionary<short, string> _roleMap = new();

    public WorkFlowNodePage(int flowTypeId, string flowTypeName)
    {
        InitializeComponent();
        _flowTypeId = flowTypeId;
        _flowTypeName = flowTypeName;
        TxtTitle.Text = $"流程节点配置 — {flowTypeName}";
        Loaded += (s, e) => { LoadMaps(); LoadData(); };
    }

    private void LoadMaps()
    {
        _userMap = _db.SysUsers.AsNoTracking().ToDictionary(u => u.UserId, u => u.Name);
        _roleMap = _db.SysRoles.AsNoTracking().ToDictionary(r => r.RoleId, r => r.Name);
    }

    private void LoadData()
    {
        var nodes = _db.FlowNodes.AsNoTracking()
            .Where(n => n.FlowId == _flowTypeId)
            .OrderBy(n => n.Sort).ToList();
        var nodeNames = nodes.ToDictionary(n => n.NodeId, n => n.NodeName);

        var vms = nodes.Select(n => new NodeViewModel
        {
            NodeId = n.NodeId,
            FlowId = n.FlowId,
            NodeName = n.NodeName,
            Sort = n.Sort,
            Roles = n.Roles,
            Users = n.Users,
            RoleNames = ResolveCsvNames(n.Roles, id => short.TryParse(id, out var i) && _roleMap.TryGetValue(i, out var nm) ? nm : id),
            UserNames = ResolveCsvNames(n.Users, id => int.TryParse(id, out var i) && _userMap.TryGetValue(i, out var nm) ? nm : id),
            CirculationMethod = n.CirculationMethod,
            CirculationMethodText = (n.CirculationMethod ?? 0) == 1 ? "选择" : "默认",
            CirculationRule = n.CirculationRule,
            CirculationRuleText = (n.CirculationRule ?? 0) == 1 ? "多人" : "单人",
            IsStartNode = n.IsStartNode,
            IsCreateNumber = n.IsCreateNumber,
            IsCreateNumberText = (n.IsCreateNumber ?? false) ? "✓" : "",
            Status = n.Status,
            StatusText = (n.Status ?? 0) == 1 ? "停用" : "启用",
            NextNode = n.NextNode,
            NextNodeName = ResolveCsvNames(n.NextNode, id => int.TryParse(id, out var i) && nodeNames.TryGetValue(i, out var nm) ? nm : id),
            Description = n.Description
        }).ToList();

        gridControl.ItemsSource = vms;
        RefreshPreview(vms);
    }

    private static string ResolveCsvNames(string csv, System.Func<string, string> resolver)
    {
        if (string.IsNullOrWhiteSpace(csv)) return string.Empty;
        return string.Join(",", csv.Split(',', System.StringSplitOptions.RemoveEmptyEntries).Select(resolver));
    }

    private void RefreshPreview(List<NodeViewModel> nodes)
    {
        FlowPreview.Items.Clear();
        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            Color color;
            if (node.IsStartNode) color = (Color)ColorConverter.ConvertFromString("#FF22A06B");
            else if (i == nodes.Count - 1) color = (Color)ColorConverter.ConvertFromString("#FFE2574C");
            else color = (Color)ColorConverter.ConvertFromString("#FF0072C6");

            var border = new Border
            {
                Background = new SolidColorBrush(color),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(4, 0, 4, 0),
                MinWidth = 100
            };
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = node.NodeName,
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            if (!string.IsNullOrEmpty(node.RoleNames))
                sp.Children.Add(new TextBlock
                {
                    Text = node.RoleNames,
                    Foreground = Brushes.White,
                    FontSize = 10,
                    Opacity = 0.85,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            border.Child = sp;
            border.ToolTip = $"序号: {node.Sort}\n角色: {node.RoleNames}\n办理人: {node.UserNames}";
            FlowPreview.Items.Add(border);

            if (i < nodes.Count - 1)
            {
                FlowPreview.Items.Add(new TextBlock
                {
                    Text = "▶",
                    FontSize = 16,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 0, 2, 0),
                    Foreground = (Brush)new BrushConverter().ConvertFromString("#888")
                });
            }
        }
    }

    private NodeViewModel GetSelected() => gridControl.GetFocusedRow() as NodeViewModel;

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        var nextSort = (_db.FlowNodes.Where(n => n.FlowId == _flowTypeId).Max(n => (int?)n.Sort) ?? 0) + 1;
        var win = new WorkFlowNodeEditWindow(_flowTypeId, nextSort);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_Click(object sender, RoutedEventArgs e)
    {
        var sel = GetSelected();
        if (sel == null) { MessageBox.Show("请先选择一个节点", "提示"); return; }
        var node = _db.FlowNodes.AsNoTracking().FirstOrDefault(n => n.NodeId == sel.NodeId);
        if (node == null) return;
        var win = new WorkFlowNodeEditWindow(node);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        var sel = GetSelected();
        if (sel == null) { MessageBox.Show("请先选择一个节点", "提示"); return; }
        if (MessageBox.Show($"确认删除节点【{sel.NodeName}】?", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var node = _db.FlowNodes.Find(sel.NodeId);
        if (node != null) { _db.FlowNodes.Remove(node); _db.SaveChanges(); LoadData(); }
    }

    private void BtnMoveUp_Click(object sender, RoutedEventArgs e)
    {
        var sel = GetSelected();
        if (sel == null) return;
        var prev = _db.FlowNodes.Where(n => n.FlowId == _flowTypeId && n.Sort < (sel.Sort ?? 0))
            .OrderByDescending(n => n.Sort).FirstOrDefault();
        if (prev == null) return;
        Swap(sel.NodeId, prev.NodeId);
        LoadData();
    }

    private void BtnMoveDown_Click(object sender, RoutedEventArgs e)
    {
        var sel = GetSelected();
        if (sel == null) return;
        var next = _db.FlowNodes.Where(n => n.FlowId == _flowTypeId && n.Sort > (sel.Sort ?? 0))
            .OrderBy(n => n.Sort).FirstOrDefault();
        if (next == null) return;
        Swap(sel.NodeId, next.NodeId);
        LoadData();
    }

    private void Swap(int aId, int bId)
    {
        var a = _db.FlowNodes.Find(aId);
        var b = _db.FlowNodes.Find(bId);
        if (a == null || b == null) return;
        (a.Sort, b.Sort) = (b.Sort, a.Sort);
        _db.SaveChanges();
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => LoadData();

    private void gridControl_MouseDoubleClick(object sender, MouseButtonEventArgs e) => BtnEdit_Click(sender, e);

    public sealed class NodeViewModel
    {
        public int NodeId { get; set; }
        public int FlowId { get; set; }
        public string NodeName { get; set; }
        public int? Sort { get; set; }
        public string Roles { get; set; }
        public string Users { get; set; }
        public string RoleNames { get; set; }
        public string UserNames { get; set; }
        public short? CirculationMethod { get; set; }
        public string CirculationMethodText { get; set; }
        public short? CirculationRule { get; set; }
        public string CirculationRuleText { get; set; }
        public bool IsStartNode { get; set; }
        public bool? IsCreateNumber { get; set; }
        public string IsCreateNumberText { get; set; }
        public short? Status { get; set; }
        public string StatusText { get; set; }
        public string NextNode { get; set; }
        public string NextNodeName { get; set; }
        public string Description { get; set; }
    }
}
