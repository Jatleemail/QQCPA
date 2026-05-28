using DevExpress.Xpf.Core;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class WorkFlowNodeEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FlowNode? _editNode;

    public WorkFlowNodeEditWindow(FlowNode? node = null)
    {
        InitializeComponent();
        _editNode = node;

        LoadDropdowns();

        if (node != null)
        {
            TxtNodeName.Text = node.NodeName;
            SpnOrder.Value = node.Sort ?? 1;
            SpnTimeout.Value = 0;

            if (int.TryParse(node.Roles?.Split(',')[0], out int roleId))
                CmbRole.EditValue = roleId;
            if (int.TryParse(node.Users?.Split(',')[0], out int userId))
                CmbUser.EditValue = userId;

            CmbCirculation.EditValue = (int)(node.CirculationMethod ?? 0);
            CmbRule.EditValue = (int)(node.CirculationRule ?? 0);

            ChkStart.IsChecked = node.IsStartNode == true;
            ChkGenerateNumber.IsChecked = node.IsCreateNumber;
            ChkSendEmail.IsChecked = node.SendEmail;
            ChkSendSms.IsChecked = node.SendSms;
            CmbStatus.EditValue = (int)(node.Status ?? 0);

            if (!string.IsNullOrEmpty(node.Description))
                TxtDescription.Text = node.Description;

            var otherNodes = _db.FlowNodes
                .Where(n => n.FlowId == node.FlowId && n.NodeId != node.NodeId)
                .OrderBy(n => n.Sort)
                .ToList();
            CmbNextNode.ItemsSource = otherNodes;
            CmbNextNode.DisplayMember = "NodeName";
            CmbNextNode.ValueMember = "NodeId";
            if (int.TryParse(node.NextNode?.Split(',')[0], out int nextNodeId))
                CmbNextNode.EditValue = nextNodeId;
        }
    }

    private void LoadDropdowns()
    {
        CmbRole.ItemsSource = _db.SysRoles.OrderBy(r => r.Name).ToList();
        CmbRole.DisplayMember = "Name";
        CmbRole.ValueMember = "RoleId";

        CmbUser.ItemsSource = _db.SysUsers.OrderBy(u => u.Name).ToList();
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

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_editNode != null)
        {
            var node = _db.FlowNodes.Find(_editNode.NodeId);
            if (node != null)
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
                _db.SaveChanges();
            }
        }
        else
        {
            var node = new FlowNode
            {
                NodeName = TxtNodeName.Text,
                Sort = (int?)SpnOrder.Value,
                Roles = CmbRole.EditValue?.ToString(),
                Users = CmbUser.EditValue?.ToString(),
                CirculationMethod = (short?)(CmbCirculation.EditValue as int? ?? 0),
                CirculationRule = (short?)(CmbRule.EditValue as int? ?? 0),
                IsStartNode = ChkStart.IsChecked == true,
                IsCreateNumber = ChkGenerateNumber.IsChecked,
                SendEmail = ChkSendEmail.IsChecked,
                SendSms = ChkSendSms.IsChecked,
                Status = (short?)(CmbStatus.EditValue as int? ?? 0),
                NextNode = CmbNextNode.EditValue?.ToString(),
                Description = TxtDescription.Text
            };
            _db.FlowNodes.Add(node);
            _db.SaveChanges();
        }
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
