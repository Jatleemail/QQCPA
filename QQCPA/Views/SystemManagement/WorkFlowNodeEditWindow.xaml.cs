using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class WorkFlowNodeEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FlowNode _editNode;
    private readonly int _flowId;
    private readonly int _newSort;

    public WorkFlowNodeEditWindow(FlowNode node)
    {
        InitializeComponent();
        _editNode = node;
        _flowId = node.FlowId;

        LoadDropdowns();
        LoadNextNodeCombo(node.NodeId);

        TxtNodeName.Text = node.NodeName;
        SpnOrder.Value = node.Sort ?? 1;
        SpnTimeout.Value = 0;

        if (short.TryParse(node.Roles?.Split(',').FirstOrDefault(), out short roleId))
            CmbRole.EditValue = roleId;
        if (int.TryParse(node.Users?.Split(',').FirstOrDefault(), out int userId))
            CmbUser.EditValue = userId;

        CmbCirculation.EditValue = (int)(node.CirculationMethod ?? 0);
        CmbRule.EditValue = (int)(node.CirculationRule ?? 0);

        ChkStart.IsChecked = node.IsStartNode;
        ChkGenerateNumber.IsChecked = node.IsCreateNumber;
        ChkSendEmail.IsChecked = node.SendEmail;
        ChkSendSms.IsChecked = node.SendSms;
        CmbStatus.EditValue = (int)(node.Status ?? 0);
        TxtDescription.Text = node.Description ?? string.Empty;

        if (int.TryParse(node.NextNode?.Split(',').FirstOrDefault(), out int nextNodeId))
            CmbNextNode.EditValue = nextNodeId;
    }

    public WorkFlowNodeEditWindow(int flowId, int newSort)
    {
        InitializeComponent();
        _editNode = null;
        _flowId = flowId;
        _newSort = newSort;

        LoadDropdowns();
        LoadNextNodeCombo(0);

        SpnOrder.Value = newSort;
        CmbCirculation.EditValue = 0;
        CmbRule.EditValue = 0;
        CmbStatus.EditValue = 0;
    }

    private void LoadDropdowns()
    {
        CmbRole.ItemsSource = _db.SysRoles.AsNoTracking().OrderBy(r => r.Name).ToList();
        CmbRole.DisplayMember = "Name";
        CmbRole.ValueMember = "RoleId";

        CmbUser.ItemsSource = _db.SysUsers.AsNoTracking().OrderBy(u => u.Name).ToList();
        CmbUser.DisplayMember = "Name";
        CmbUser.ValueMember = "UserId";

        var circulationMethods = new[] { new { Name = "默认", Value = 0 }, new { Name = "选择", Value = 1 } };
        CmbCirculation.ItemsSource = circulationMethods;
        CmbCirculation.DisplayMember = "Name";
        CmbCirculation.ValueMember = "Value";

        var circulationRules = new[] { new { Name = "单人", Value = 0 }, new { Name = "多人", Value = 1 } };
        CmbRule.ItemsSource = circulationRules;
        CmbRule.DisplayMember = "Name";
        CmbRule.ValueMember = "Value";

        var statuses = new[] { new { Name = "启用", Value = 0 }, new { Name = "停用", Value = 1 } };
        CmbStatus.ItemsSource = statuses;
        CmbStatus.DisplayMember = "Name";
        CmbStatus.ValueMember = "Value";
    }

    private void LoadNextNodeCombo(int excludeNodeId)
    {
        var others = _db.FlowNodes.AsNoTracking()
            .Where(n => n.FlowId == _flowId && n.NodeId != excludeNodeId)
            .OrderBy(n => n.Sort)
            .ToList();
        CmbNextNode.ItemsSource = others;
        CmbNextNode.DisplayMember = "NodeName";
        CmbNextNode.ValueMember = "NodeId";
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtNodeName.Text))
        {
            MessageBox.Show("请填写节点名称", "提示");
            return;
        }

        if (_editNode != null)
        {
            var node = _db.FlowNodes.Find(_editNode.NodeId);
            if (node != null)
            {
                ApplyTo(node);
                _db.SaveChanges();
            }
        }
        else
        {
            var node = new FlowNode { FlowId = _flowId };
            ApplyTo(node);
            node.CreateTime = DateTime.Now;
            node.CreateUserId = Session.CurrentUser?.UserId;
            _db.FlowNodes.Add(node);
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void ApplyTo(FlowNode node)
    {
        node.NodeName = TxtNodeName.Text;
        node.Sort = (int?)SpnOrder.Value;
        node.Roles = CmbRole.EditValue?.ToString();
        node.Users = CmbUser.EditValue?.ToString();
        node.CirculationMethod = (short?)(CmbCirculation.EditValue as int? ?? 0);
        node.CirculationRule = (short?)(CmbRule.EditValue as int? ?? 0);
        node.IsStartNode = ChkStart.IsChecked == true;
        node.IsCreateNumber = ChkGenerateNumber.IsChecked;
        node.SendEmail = ChkSendEmail.IsChecked;
        node.SendSms = ChkSendSms.IsChecked;
        node.Status = (short?)(CmbStatus.EditValue as int? ?? 0);
        node.NextNode = CmbNextNode.EditValue?.ToString();
        node.Description = TxtDescription.Text;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
