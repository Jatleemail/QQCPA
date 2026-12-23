using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows.Threading;
using DevExpress.Xpf.Grid;
using QQCPA.Views.SystemManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// RoleEditWindow 模块权限列表按 Sys_Module.ParentModuleID 自引用展示为树：
/// 同名模块（如 6 个「基本信息」）应分别挂在各自父模块下，而不是平铺成重复行。
/// </summary>
[Collection("QQCPA Backend")]
public class RoleEditWindowTreeTests
{
    public RoleEditWindowTreeTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-ROLEWIN-TREE-01 模块列表使用自引用树，同名子模块挂在各自父模块下")]
    public void ModuleGrid_UsesSelfReferenceTree()
    {
        var r = RunOnSta(() =>
        {
            var win = new RoleEditWindow();
            var view = Assert.IsType<TreeListView>(win.FindName("gridViewModules"));
            var control = Assert.IsType<TreeListControl>(win.FindName("gridModules"));
            var items = Assert.IsAssignableFrom<IEnumerable<ModulePermissionItem>>(control.ItemsSource).ToList();

            var parentNode = view.GetNodeByKeyValue("002001");
            var childNode = view.GetNodeByKeyValue("002001001");
            return (
                mode: view.TreeDerivationMode.ToString(),
                keyField: view.KeyFieldName,
                parentField: view.ParentFieldName,
                autoExpand: view.AutoExpandAllNodes,
                total: items.Count,
                child: items.FirstOrDefault(i => i.ModuleId == "002001001"),
                parentIsParent: parentNode != null && childNode?.ParentNode == parentNode);
        });

        Assert.Equal("Selfreference", r.mode);
        Assert.Equal("ModuleId", r.keyField);
        Assert.Equal("ParentModuleId", r.parentField);
        Assert.True(r.autoExpand);
        Assert.True(r.total >= 100, $"应加载全部模块，实际 {r.total}");
        Assert.NotNull(r.child);
        Assert.Equal("002001", r.child!.ParentModuleId);
        Assert.Equal("基本信息", r.child.ModuleName);
        Assert.True(r.parentIsParent, "「客户信息 / 基本信息」节点应挂在 002001 节点下");
    }

    private static T RunOnSta<T>(Func<T> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);
        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new DispatcherSynchronizationContext(dispatcher));
                result = action();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        if (!done.Wait(TimeSpan.FromSeconds(60)))
            throw new TimeoutException("STA 线程超时");
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }
}
