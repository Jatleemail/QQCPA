using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

public partial class WorkFlowNodeEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FlowNode _editNode;
    private readonly int _flowId;
    private readonly int _newSort;

    private ObservableCollection<CheckableItem<short>> _roleItems = new();
    private ObservableCollection<CheckableUserItem> _userItems = new();
    private ObservableCollection<CheckableNodeItem> _nodeItems = new();

    public WorkFlowNodeEditWindow(FlowNode node)
    {
        InitializeComponent();
        _editNode = node;
        _flowId = node.FlowId;

        LoadCheckLists(node.NodeId, ParseShortIds(node.Roles), ParseIntIds(node.Users), ParseIntIds(node.NextNode));
        LoadDropdowns();

        TxtNodeName.Text = node.NodeName;
        SpnOrder.Value = node.Sort ?? 1;
        SpnTimeout.Value = 0;

        CmbCirculation.EditValue = (int)(node.CirculationMethod ?? 0);
        CmbRule.EditValue = (int)(node.CirculationRule ?? 0);

        ChkStart.IsChecked = node.IsStartNode;
        ChkGenerateNumber.IsChecked = node.IsCreateNumber;
        ChkSendEmail.IsChecked = node.SendEmail;
        ChkSendSms.IsChecked = node.SendSms;
        CmbStatus.EditValue = (int)(node.Status ?? 0);
        TxtDescription.Text = node.Description ?? string.Empty;
    }

    public WorkFlowNodeEditWindow(int flowId, int newSort)
    {
        InitializeComponent();
        _editNode = null;
        _flowId = flowId;
        _newSort = newSort;

        LoadCheckLists(0, new HashSet<short>(), new HashSet<int>(), new HashSet<int>());
        LoadDropdowns();

        SpnOrder.Value = newSort;
        CmbCirculation.EditValue = 0;
        CmbRule.EditValue = 0;
        CmbStatus.EditValue = 0;
    }

    private void LoadCheckLists(int excludeNodeId, HashSet<short> checkedRoles, HashSet<int> checkedUsers, HashSet<int> checkedNextNodes)
    {
        var roles = _db.SysRoles.AsNoTracking().OrderBy(r => r.Sort).ThenBy(r => r.Name).ToList();
        _roleItems = new ObservableCollection<CheckableItem<short>>(
            roles.Select(r => new CheckableItem<short> { Id = r.RoleId, Name = r.Name, IsChecked = checkedRoles.Contains(r.RoleId) }));
        LstRoles.ItemsSource = _roleItems;

        var users = _db.SysUsers.AsNoTracking().Where(u => u.Status != 0).OrderBy(u => u.Name).ToList();
        _userItems = new ObservableCollection<CheckableUserItem>(
            users.Select(u => new CheckableUserItem { UserId = u.UserId, Name = u.Name, LoginName = u.LoginName, IsChecked = checkedUsers.Contains(u.UserId) }));
        LstUsers.ItemsSource = _userItems;

        var peers = _db.FlowNodes.AsNoTracking()
            .Where(n => n.FlowId == _flowId && n.NodeId != excludeNodeId)
            .OrderBy(n => n.Sort)
            .ToList();
        _nodeItems = new ObservableCollection<CheckableNodeItem>(
            peers.Select(n => new CheckableNodeItem { NodeId = n.NodeId, NodeName = n.NodeName, IsChecked = checkedNextNodes.Contains(n.NodeId) }));
        LstNextNodes.ItemsSource = _nodeItems;
    }

    private void LoadDropdowns()
    {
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
        node.Roles = string.Join(",", _roleItems.Where(r => r.IsChecked).Select(r => r.Id.ToString()));
        node.Users = string.Join(",", _userItems.Where(u => u.IsChecked).Select(u => u.UserId.ToString()));
        node.NextNode = string.Join(",", _nodeItems.Where(n => n.IsChecked).Select(n => n.NodeId.ToString()));
        node.CirculationMethod = (short?)(CmbCirculation.EditValue as int? ?? 0);
        node.CirculationRule = (short?)(CmbRule.EditValue as int? ?? 0);
        node.IsStartNode = ChkStart.IsChecked == true;
        node.IsCreateNumber = ChkGenerateNumber.IsChecked;
        node.SendEmail = ChkSendEmail.IsChecked;
        node.SendSms = ChkSendSms.IsChecked;
        node.Status = (short?)(CmbStatus.EditValue as int? ?? 0);
        node.Description = TxtDescription.Text;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();

    private static HashSet<short> ParseShortIds(string csv)
    {
        var set = new HashSet<short>();
        if (string.IsNullOrWhiteSpace(csv)) return set;
        foreach (var s in csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            if (short.TryParse(s.Trim(), out var v)) set.Add(v);
        return set;
    }

    private static HashSet<int> ParseIntIds(string csv)
    {
        var set = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(csv)) return set;
        foreach (var s in csv.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(s.Trim(), out var v)) set.Add(v);
        return set;
    }

    public sealed class CheckableItem<TKey> : INotifyPropertyChanged
    {
        public TKey Id { get; set; }
        public string Name { get; set; }
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { _isChecked = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class CheckableUserItem : INotifyPropertyChanged
    {
        public int UserId { get; set; }
        public string Name { get; set; }
        public string LoginName { get; set; }
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { _isChecked = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class CheckableNodeItem : INotifyPropertyChanged
    {
        public int NodeId { get; set; }
        public string NodeName { get; set; }
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { _isChecked = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }
}
