using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Controls;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using QQCPA.Views.KnowledgeManagement;
using QQCPA.Views.SystemManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 服务类型 / 子服务类型管理（系统管理 008013）—— 后端直测。
///
/// 数据源是知识库目录表 Sys_FileDictionary 中 FileType='ServiceSystem' 的节点：
/// Level 1 = 业务大类（只读）、Level 2 = 服务类型、Level 3+ = 子服务类型。
/// 测试走真实登录（liujw/961217）与真实库，所有新增节点以 UITEST_STYPE_ 前缀命名，
/// 成功创建后登记到 _created，Dispose 时按创建反序（先子后父）物理删除。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ServiceTypeManagementTests : IDisposable
{
    private const string Prefix = "UITEST_STYPE_";

    private readonly ITestOutputHelper _out;
    private readonly ServiceTypeService _svc = new();
    private readonly List<int> _created = new();

    public ServiceTypeManagementTests(ITestOutputHelper output)
    {
        _out = output;
        var user = BackendSession.LoginAsTestUser();
        _out.WriteLine($"登录用户 {user.LoginName} UserID={user.UserId}");
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-STYPE-01 在 Level 1 下新增服务类型")]
    public void Create_ServiceType_UnderLevel1()
    {
        var parent = FirstLevel1();
        var name = UniqueName("SVC");
        var id = _svc.Create(parent.Id, name, null);
        _created.Add(id);

        using var db = new SageLightDbContext();
        var row = db.SysFileDictionaries.Find(id)!;
        Assert.Equal(parent.Id, row.ParentId);
        Assert.Equal((byte)2, row.Level);
        Assert.Equal("ServiceSystem", row.FileType);
        Assert.EndsWith(name + "\\", row.Path);
        Assert.StartsWith("服务体系\\", row.Path);
        Assert.True(db.SysFileDictionaries.Find(parent.Id)!.IsHaveSun);
        Assert.False(_svc.Get(id).IsLegacy);
    }

    [Fact(DisplayName = "TC-STYPE-02 在服务类型下新增子服务类型")]
    public void Create_SubType_UnderServiceType()
    {
        var parentId = CreateServiceType();
        var name = UniqueName("SUB");
        var id = _svc.Create(parentId, name, null);
        _created.Add(id);

        var node = _svc.Get(id);
        Assert.Equal((byte)3, node.Level);
        Assert.Equal(parentId, node.ParentId);
        Assert.StartsWith(_svc.Get(parentId).Path, node.Path);
        Assert.EndsWith(name + "\\", node.Path);
    }

    [Fact(DisplayName = "TC-STYPE-03 非法新增全部拒绝")]
    public void Create_Invalid_Throws()
    {
        var serviceTypeId = CreateServiceType();
        var subId = _svc.Create(serviceTypeId, UniqueName("SUB"), null);
        _created.Add(subId);

        // 父级为 Level 3
        Assert.Throws<ArgumentException>(() => _svc.Create(subId, UniqueName("X"), null));
        // 父级是用户目录
        var folderId = FirstUserFolderId();
        Assert.Throws<ArgumentException>(() => _svc.Create(folderId, UniqueName("X"), null));
        // 空名 / 超长 / 分隔符
        Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, "   ", null));
        Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, new string('长', 51), null));
        Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, "A\\B", null));
        Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, "A/B", null));
        // 同级重名
        var existing = _svc.Get(subId)!.Name;
        Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, existing, null));
    }

    [Fact(DisplayName = "TC-STYPE-04 改名/排序并重建子树 Path")]
    public void Update_Rename_RebuildsPaths()
    {
        var parentId = CreateServiceType();
        var subId = Track(_svc.Create(parentId, UniqueName("SUB"), null));
        var newName = UniqueName("REN");

        _svc.Update(parentId, newName, 77);

        var parent = _svc.Get(parentId)!;
        Assert.Equal(newName, parent.Name);
        Assert.Equal((short)77, parent.Sort);
        Assert.EndsWith(newName + "\\", parent.Path);
        Assert.StartsWith(parent.Path, _svc.Get(subId)!.Path);

        // 子孙 Path 原本为空时也要按名称重建
        using (var db = new SageLightDbContext())
        {
            db.SysFileDictionaries.Find(subId)!.Path = null;
            db.SaveChanges();
        }
        _svc.Update(parentId, newName + "2", null);
        Assert.StartsWith(_svc.Get(parentId)!.Path, _svc.Get(subId)!.Path);

        // Level 1 只读
        Assert.Throws<InvalidOperationException>(() =>
            _svc.Update(FirstLevel1().Id, UniqueName("BAD"), null));
        // 同级重名 / 分隔符拒绝
        var sibling = Track(_svc.Create(parentId, UniqueName("SIB"), null));
        var siblingName = _svc.Get(sibling)!.Name;
        Assert.Throws<ArgumentException>(() => _svc.Update(subId, siblingName, null));
        Assert.Throws<ArgumentException>(() => _svc.Update(subId, "A/B", null));
    }

    [Fact(DisplayName = "TC-STYPE-05 删除新增的无引用叶子")]
    public void Delete_NewLeaf_Succeeds()
    {
        var parentId = CreateServiceType();
        var childId = Track(_svc.Create(parentId, UniqueName("SUB"), null));
        Assert.True(_svc.CanDelete(childId).CanDelete);
        _svc.Delete(childId);
        _created.Remove(childId);
        Assert.Null(SafeGet(childId));
        Assert.False(_svc.Get(parentId)!.IsLegacy);
        using var db = new SageLightDbContext();
        Assert.False(db.SysFileDictionaries.Find(parentId)!.IsHaveSun == true);
    }

    [Fact(DisplayName = "TC-STYPE-06 删除初始节点被拒绝")]
    public void Delete_Legacy_Rejected()
    {
        var legacy = _svc.GetAll().First(n => n.IsLegacy);
        var ex = Assert.Throws<InvalidOperationException>(() => _svc.Delete(legacy.Id));
        Assert.Contains("初始", ex.Message);
        Assert.False(_svc.CanDelete(legacy.Id).CanDelete);
    }

    [Fact(DisplayName = "TC-STYPE-07 有子节点时拒绝删除")]
    public void Delete_WithChildren_Rejected()
    {
        var parentId = CreateServiceType();
        var childId = Track(_svc.Create(parentId, UniqueName("SUB"), null));
        var ex = Assert.Throws<InvalidOperationException>(() => _svc.Delete(parentId));
        Assert.Contains("子节点", ex.Message);
        _svc.Delete(childId);
        _created.Remove(childId);
        _svc.Delete(parentId);
        _created.Remove(parentId);
    }

    [Fact(DisplayName = "TC-STYPE-08 被编号规则引用时拒绝删除")]
    public void Delete_Referenced_Rejected()
    {
        var id = CreateServiceType();
        using (var db = new SageLightDbContext())
        {
            var template = db.ProjNumberRules.AsNoTracking().First();
            db.ProjNumberRules.Add(new ProjNumberRule
            {
                ReferenceId = template.ReferenceId,
                InstitutionId = template.InstitutionId,
                Annual = "2099",
                ServiceTypeId = id,
                MarkName = "UTST" + Guid.NewGuid().ToString("N")[..3],
                DigitCapacity = 4,
                InitialNumber = 1,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId ?? 0
            });
            db.SaveChanges();
        }
        try
        {
            var ex = Assert.Throws<InvalidOperationException>(() => _svc.Delete(id));
            Assert.Contains("编号规则", ex.Message);
            Assert.Equal(1, _svc.CountReferences(id).NumberRules);
        }
        finally
        {
            using var db = new SageLightDbContext();
            foreach (var r in db.ProjNumberRules.Where(r => r.ServiceTypeId == id).ToList())
                db.ProjNumberRules.Remove(r);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-STYPE-09 节点下有知识库文件时拒绝删除")]
    public void Delete_WithKnowledgeFile_Rejected()
    {
        var id = CreateServiceType();
        var dir = new FileService().BuildFolderPath(id);
        using (var db = new SageLightDbContext())
        {
            db.FileManagements.Add(new FileManagement
            {
                Name = "UITEST_STYPE_file.txt",
                Profession = 0,
                ServiceType = 0,
                Path = dir,
                FullPath = dir + "/UITEST_STYPE_file.txt",
                FileSize = 1,
                FileType = "txt",
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId ?? 0
            });
            db.SaveChanges();
        }
        try
        {
            var ex = Assert.Throws<InvalidOperationException>(() => _svc.Delete(id));
            Assert.Contains("知识库文件", ex.Message);
        }
        finally
        {
            using var db = new SageLightDbContext();
            foreach (var f in db.FileManagements.Where(f => f.Name == "UITEST_STYPE_file.txt").ToList())
                db.FileManagements.Remove(f);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-STYPE-10 新增后 KnowledgeUploadTab 树立即可见")]
    public void Create_ReflectsInKnowledgeUploadTab()
    {
        var id = Track(_svc.Create(FirstLevel1().Id, UniqueName("VIS"), null));
        var name = _svc.Get(id)!.Name;

        var found = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            var tab = new KnowledgeUploadTab();
            var tree = (TreeView)tab.FindName("treeView")!;
            return ContainsName(tree.Items, name);
        });

        Assert.True(found, $"知识上传页的树中应包含新节点「{name}」");
    }

    [Fact(DisplayName = "TC-STYPE-11 模块 008013 与角色授权")]
    public void Module_008013_Registered()
    {
        using var db = new SageLightDbContext();
        var module = db.SysModules.AsNoTracking().FirstOrDefault(m => m.ModuleId == "008013");
        Assert.NotNull(module);
        Assert.Equal("008", module!.ParentModuleId);
        Assert.Equal("SystemManagement/ServiceTypePage.xaml", module.NavigateUri);
        Assert.True(module.IsListMenu == true);

        var roles = db.SysRoleModules.AsNoTracking()
            .Where(r => r.ModuleId == "008013").Select(r => r.RoleId).ToList();
        Assert.Contains((short)3, roles);
        Assert.Contains((short)4, roles);
    }

    [Fact(DisplayName = "TC-STYPE-12 无权限时不执行新增/删除")]
    public void Page_WithoutPermission_Rejects()
    {
        var parentId = FirstLevel1().Id;
        var (createDenied, deleteDenied, allowedId) = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            Session.CurrentModuleId = BackendSession.ServiceTypeModuleId;
            var page = new ServiceTypePage();
            var snapshot = BackendSession.EnterRestrictedScope();
            bool c, d;
            try
            {
                c = Throws<UnauthorizedAccessException>(() =>
                    page.CreateForTest(parentId, UniqueName("DENY"), null));
                d = Throws<UnauthorizedAccessException>(() =>
                    page.DeleteForTest(parentId));
            }
            finally { BackendSession.RestoreScope(snapshot); }

            var ok = page.CreateForTest(parentId, UniqueName("ALLOW"), null);
            return (c, d, ok);
        });

        Assert.True(createDenied);
        Assert.True(deleteDenied);
        _created.Add(allowedId);
        Assert.NotNull(_svc.Get(allowedId));
    }

    [Fact(DisplayName = "TC-STYPE-13 页面可构造并加载树")]
    public void Page_Constructs_And_LoadsTree()
    {
        var (hasTree, rootCount) = RunOnSta(() =>
        {
            BackendSession.LoginAsTestUser();
            Session.CurrentModuleId = BackendSession.ServiceTypeModuleId;
            var page = new ServiceTypePage();
            page.ReloadForTest();
            var tree = (TreeView)page.FindName("treeView")!;
            return (tree != null, tree.Items.Count);
        });
        Assert.True(hasTree);
        Assert.Equal(1, rootCount);   // 只有虚拟根「服务体系」
    }

    [Fact(DisplayName = "TC-STYPE-14 上线日前的业务节点仍按初始数据保护")]
    public void LegacyCutoff_CoversNodesBeforeGoLive()
    {
        // 回归：cutoff 曾写成 2026-01-01，早于实际上线日 2026-11-16，
        // 于是 2026 年中间插入的业务节点会被判成新数据、变成可删除。
        var id = CreateServiceType();
        try
        {
            using (var db = new SageLightDbContext())
            {
                db.SysFileDictionaries.Find(id)!.CreateTime = new DateTime(2026, 6, 1);
                db.SaveChanges();
            }

            using (var db = new SageLightDbContext())
            {
                var row = db.SysFileDictionaries.AsNoTracking()
                    .First(f => f.FileDictionaryId == id);
                Assert.True(FileDictionaryRules.IsLegacyBusinessNode(row));
            }

            Assert.True(_svc.Get(id)!.IsLegacy);
            var check = _svc.CanDelete(id);
            Assert.False(check.CanDelete);
            Assert.Contains("初始", check.Reason);

            var ex = Assert.Throws<InvalidOperationException>(() => _svc.Delete(id));
            Assert.Contains("初始", ex.Message);
        }
        finally
        {
            // 服务层拒绝删除，只能绕过服务直接清理；同时从 _created 移除，避免 Dispose 重试。
            _created.Remove(id);
            using var db = new SageLightDbContext();
            var row = db.SysFileDictionaries.Find(id);
            if (row != null)
            {
                db.SysFileDictionaries.Remove(row);
                db.SaveChanges();
            }
        }
    }

    // ============================ 辅助 ============================

    /// <summary>在 RunOnSta 的 lambda 里不能用 Assert.Throws（异常会被包装重抛），用它返回布尔值。</summary>
    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; }
        catch (T) { return true; }
    }

    /// <summary>树节点标题是「图标+文字」的 StackPanel（KnowledgeUploadTab.FolderHeader），
    /// 名字在其中的 TextBlock 上；递归查找整棵（含未展开分支）树。</summary>
    private static bool ContainsName(ItemCollection items, string name)
    {
        foreach (var obj in items)
        {
            if (obj is not TreeViewItem item) continue;
            var text = (item.Header as StackPanel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text;
            if (text == name) return true;
            if (ContainsName(item.Items, name)) return true;
        }
        return false;
    }

    /// <summary>在 STA 线程上跑 UI 构造/查询（KnowledgeUploadTab 是 WPF 控件）。
    /// 注意：异常会被包成 InvalidOperationException 抛出，所以断言要放在 lambda 外面。</summary>
    private static T RunOnSta<T>(Func<T> action)
    {
        T result = default!;
        Exception? error = null;
        var thread = new Thread(() => { try { result = action(); } catch (Exception ex) { error = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join(TimeSpan.FromSeconds(180));
        if (error != null) throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
        return result;
    }

    private ServiceTypeNode FirstLevel1() =>
        _svc.GetAll().First(n => n.Level == 1);

    private int CreateServiceType() =>
        Track(_svc.Create(FirstLevel1().Id, UniqueName("SVC"), null));

    private int FirstUserFolderId()
    {
        using var db = new SageLightDbContext();
        return db.SysFileDictionaries.First(f => f.FileType == "Folder").FileDictionaryId;
    }

    private ServiceTypeNode? SafeGet(int id) =>
        _svc.GetAll().FirstOrDefault(n => n.Id == id);

    private int Track(int id) { _created.Add(id); return id; }

    private static string UniqueName(string kind) =>
        $"UITEST_STYPE_{kind}_{Guid.NewGuid().ToString("N")[..6]}";

    // ============================ 清理 ============================

    /// <summary>按创建反序删除（先子后父）；失败只记日志，不影响其它用例。</summary>
    public void Dispose()
    {
        foreach (var id in _created.AsEnumerable().Reverse())
        {
            try
            {
                using var db = new SageLightDbContext();
                var row = db.SysFileDictionaries.Find(id);
                if (row == null) continue;
                db.SysFileDictionaries.Remove(row);
                db.SaveChanges();
            }
            catch (Exception ex)
            {
                _out.WriteLine($"清理节点 {id} 失败：{ex.Message}");
            }
        }
    }

    /// <summary>清理上次中断留下的测试节点：按 Level 降序（先子后父）删。</summary>
    private void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var leftovers = db.SysFileDictionaries
                .Where(f => f.Name != null && f.Name.StartsWith(Prefix))
                .OrderByDescending(f => f.Level ?? 0)
                .ToList();
            if (leftovers.Count == 0) return;

            db.SysFileDictionaries.RemoveRange(leftovers);
            db.SaveChanges();
            _out.WriteLine($"清理残留测试节点 {leftovers.Count} 行");
        }
        catch (Exception ex)
        {
            _out.WriteLine($"清理残留测试节点失败：{ex.Message}");
        }
    }
}
