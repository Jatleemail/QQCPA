using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace QQCPA.Views.SystemManagement;

public partial class WorkFlowNodePage : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly int _flowTypeId;

    public WorkFlowNodePage(int flowTypeId, string flowTypeName)
    {
        InitializeComponent();
        _flowTypeId = flowTypeId;
        TxtTitle.Text = $"流程: {flowTypeName}";
        LoadData();
    }

    private void LoadData()
    {
        var nodes = _db.FlowNodes.Where(n => n.FlowId == _flowTypeId).OrderBy(n => n.Sort).ToList();
        gridControl.ItemsSource = nodes;
        RefreshPreview(nodes);
    }

    private void RefreshPreview(List<FlowNode> nodes)
    {
        FlowPreview.Items.Clear();
        foreach (var node in nodes)
        {
            var color = node.IsStartNode == true ? Colors.Green : Colors.SteelBlue;
            var border = new Border
            {
                Background = new SolidColorBrush(color),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(4),
                Child = new TextBlock
                {
                    Text = $"{node.Sort}. {node.NodeName}",
                    Foreground = Brushes.White,
                    FontSize = 12,
                    FontWeight = FontWeights.Bold
                },
                ToolTip = $"角色ID: {node.Roles}\n起始: {node.IsStartNode}"
            };
            FlowPreview.Items.Add(border);

            FlowPreview.Items.Add(new TextBlock
            {
                Text = "→",
                FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 2, 0),
                Foreground = Brushes.Gray
            });
        }
    }

    private void BtnAdd_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var node = new FlowNode { FlowId = _flowTypeId, NodeName = "新节点", Sort = 99 };
        _db.FlowNodes.Add(node); _db.SaveChanges(); LoadData();
    }

    private void BtnEdit_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FlowNode;
        if (sel == null) return;
        var win = new WorkFlowNodeEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FlowNode;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除节点 {sel.NodeName}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var node = _db.FlowNodes.Find(sel.NodeId);
            if (node != null) { _db.FlowNodes.Remove(node); _db.SaveChanges(); LoadData(); }
        }
    }

    private void BtnMoveUp_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FlowNode;
        if (sel == null) return;
        var prev = _db.FlowNodes.Where(n => n.FlowId == _flowTypeId && n.Sort < sel.Sort)
            .OrderByDescending(n => n.Sort).FirstOrDefault();
        if (prev != null)
        {
            var tmp = sel.Sort;
            var selEntity = _db.FlowNodes.Find(sel.NodeId);
            var prevEntity = _db.FlowNodes.Find(prev.NodeId);
            if (selEntity != null && prevEntity != null)
            {
                selEntity.Sort = prev.Sort;
                prevEntity.Sort = tmp;
                _db.SaveChanges(); LoadData();
            }
        }
    }

    private void BtnMoveDown_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FlowNode;
        if (sel == null) return;
        var next = _db.FlowNodes.Where(n => n.FlowId == _flowTypeId && n.Sort > sel.Sort)
            .OrderBy(n => n.Sort).FirstOrDefault();
        if (next != null)
        {
            var tmp = sel.Sort;
            var selEntity = _db.FlowNodes.Find(sel.NodeId);
            var nextEntity = _db.FlowNodes.Find(next.NodeId);
            if (selEntity != null && nextEntity != null)
            {
                selEntity.Sort = next.Sort;
                nextEntity.Sort = tmp;
                _db.SaveChanges(); LoadData();
            }
        }
    }

    private void BtnRefresh_Click(object sender, DevExpress.Xpf.Bars.ItemClickEventArgs e) => LoadData();
}
