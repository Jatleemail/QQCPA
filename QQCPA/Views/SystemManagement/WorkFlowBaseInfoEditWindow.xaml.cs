using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

/// <summary>
/// 流程（Flow_BaseInfo）编辑窗口 —— 老系统 WorkflowPage 右侧“流程”数据表单。
///
/// 表单类型 → 流程 → 节点 三层结构中，只有 Flow_BaseInfo 是运行期真正启动的流程；
/// Flow_Node.FlowID 必须指向 Flow_BaseInfo.FlowID。
///
/// 字段：表单类型（可现场新增）、流程名称、版本、创建时间、创建人、注释。
/// 校验：名称必填/无标点；(流程名称, 版本) 全局唯一。
/// </summary>
public partial class WorkFlowBaseInfoEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FlowBaseInfo? _editItem;

    /// <summary>保存后的流程编号。</summary>
    public int SavedFlowId { get; private set; }

    /// <summary>保存后的表单类型编号（用户可能在窗口内改选表单类型）。</summary>
    public int SavedFormTypeId { get; private set; }

    public WorkFlowBaseInfoEditWindow(FlowBaseInfo? item = null, int? presetFormTypeId = null)
    {
        InitializeComponent();
        _editItem = item;

        LoadFormTypes();
        LoadUsers();

        if (item != null)
        {
            CmbFormType.EditValue = item.FormTypeId;
            TxtFlowName.Text = item.FlowName;
            SpnVersion.Value = item.Version ?? 1;
            DtCreateTime.DateTime = item.CreateTime ?? DateTime.Now;
            CmbCreateUser.EditValue = item.CreateUserId;
            TxtDescription.Text = item.Description ?? string.Empty;
        }
        else
        {
            if (presetFormTypeId.HasValue)
                CmbFormType.EditValue = presetFormTypeId.Value;
            SpnVersion.Value = 1;
            DtCreateTime.DateTime = DateTime.Now;
            CmbCreateUser.EditValue = Session.CurrentUser?.UserId;
        }
    }

    private void LoadFormTypes()
    {
        var formTypes = _db.FlowFormTypes.AsNoTracking()
            .OrderBy(f => f.FormTypeName).ToList();
        CmbFormType.ItemsSource = formTypes;
        CmbFormType.DisplayMember = "FormTypeName";
        CmbFormType.ValueMember = "FormTypeId";
    }

    private void LoadUsers()
    {
        var users = _db.SysUsers.AsNoTracking()
            .Where(u => u.Status != UserStatus.Abort)
            .OrderBy(u => u.Name).ToList();
        if (users.Count == 0)
            users = _db.SysUsers.AsNoTracking().OrderBy(u => u.Name).ToList();

        CmbCreateUser.ItemsSource = users;
        CmbCreateUser.DisplayMember = "Name";
        CmbCreateUser.ValueMember = "UserId";
    }

    private void BtnAddFormType_Click(object sender, RoutedEventArgs e)
    {
        var win = new WorkFlowFormTypeEditWindow();
        if (win.ShowDialog() != true) return;

        LoadFormTypes();
        CmbFormType.EditValue = win.SavedFormTypeId;
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var formTypeId = CmbFormType.EditValue is FlowFormType selectedType
            ? selectedType.FormTypeId
            : CmbFormType.EditValue as int?;
        if (!formTypeId.HasValue || formTypeId.Value <= 0)
        {
            MessageBox.Show("请选择表单类型", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            CmbFormType.Focus();
            return;
        }

        var name = TxtFlowName.Text?.Trim();
        var error = WorkflowConfigService.ValidateName(name, 30);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtFlowName.Focus();
            return;
        }

        var version = (short?)((int?)SpnVersion.Value);
        var excludeFlowId = _editItem?.FlowId ?? 0;
        if (WorkflowConfigService.IsFlowNameDuplicate(_db, name, version, excludeFlowId))
        {
            MessageBox.Show("已存在相同名称和版本的流程", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtFlowName.Focus();
            return;
        }

        var createTime = DtCreateTime.DateTime;
        if (createTime == default) createTime = DateTime.Now;
        var createUserId = CmbCreateUser.EditValue is SysUser selectedUser
            ? selectedUser.UserId
            : CmbCreateUser.EditValue as int?;
        var description = string.IsNullOrWhiteSpace(TxtDescription.Text)
            ? null : TxtDescription.Text.Trim();

        if (_editItem != null)
        {
            var flow = _db.FlowBaseInfos.Find(_editItem.FlowId);
            if (flow == null)
            {
                MessageBox.Show("记录已不存在，请刷新后重试", "提示");
                DialogResult = false;
                Close();
                return;
            }
            flow.FormTypeId = formTypeId.Value;
            flow.FlowName = name;
            flow.Version = version;
            flow.CreateTime = createTime;
            flow.CreateUserId = createUserId;
            flow.Description = description;
            _db.SaveChanges();
            SavedFlowId = flow.FlowId;
            SavedFormTypeId = flow.FormTypeId;
        }
        else
        {
            var flow = new FlowBaseInfo
            {
                FormTypeId = formTypeId.Value,
                FlowName = name,
                Version = version,
                CreateTime = createTime,
                CreateUserId = createUserId ?? Session.CurrentUser?.UserId,
                Description = description
            };
            _db.FlowBaseInfos.Add(flow);
            _db.SaveChanges();
            SavedFlowId = flow.FlowId;
            SavedFormTypeId = flow.FormTypeId;
        }

        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();
}
