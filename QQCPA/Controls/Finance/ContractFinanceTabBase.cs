using System.Windows;
using System.Windows.Controls;
using QQCPA.Helpers;

namespace QQCPA.Controls.Finance;

/// <summary>
/// 财务 Tab 的公共基类：合同 ID、默认项目、只读模式、权限与编辑状态接口。
/// 不标 abstract，因为 WPF XAML 的根元素需要可实例化的类型。
/// </summary>
public class ContractFinanceTabBase : UserControl
{
    public static readonly DependencyProperty ContractIdProperty = DependencyProperty.Register(
        nameof(ContractId), typeof(int), typeof(ContractFinanceTabBase),
        new PropertyMetadata(0));

    public int ContractId
    {
        get => (int)GetValue(ContractIdProperty);
        set => SetValue(ContractIdProperty, value);
    }

    public static readonly DependencyProperty DefaultProjectIdProperty =
        DependencyProperty.Register(
            nameof(DefaultProjectId), typeof(int?), typeof(ContractFinanceTabBase),
            new PropertyMetadata(null));

    public int? DefaultProjectId
    {
        get => (int?)GetValue(DefaultProjectIdProperty);
        set => SetValue(DefaultProjectIdProperty, value);
    }

    public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(
        nameof(IsReadOnly), typeof(bool), typeof(ContractFinanceTabBase),
        new PropertyMetadata(false, OnIsReadOnlyChanged));

    public bool IsReadOnly
    {
        get => (bool)GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    private static void OnIsReadOnlyChanged(
        DependencyObject d, DependencyPropertyChangedEventArgs e)
        => (d as ContractFinanceTabBase)?.ApplyReadOnly((bool)e.NewValue);

    protected virtual void ApplyReadOnly(bool readOnly) { }

    public virtual void Load() { }

    public virtual bool HasUnsavedChanges => false;

    public virtual void CancelEdit() { }

    protected int CurrentUserId => Session.CurrentUser?.UserId ?? 0;

    protected bool PermissionBypassed => Session.CurrentUser == null;

    protected bool HasCreate(string moduleId)
        => PermissionBypassed || Session.CanCreate(moduleId);

    protected bool HasModify(string moduleId)
        => PermissionBypassed || Session.CanModify(moduleId);

    protected bool HasDelete(string moduleId)
        => PermissionBypassed || Session.CanDelete(moduleId);
}
