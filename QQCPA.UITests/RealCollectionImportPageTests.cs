using System;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using QQCPA.Views.FinanceManagement;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportPageTests
{
    private const string TitlePrefix = "UITEST_导入_";

    public RealCollectionImportPageTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.CollectionModuleId;
    }

    [Fact(DisplayName = "TC-RC-IMP-PAGE-01 工具栏存在导入/模板/日志按钮")]
    public void Page_HasImportButtons()
    {
        var names = RealCollectionImportTestData.RunOnSta(() =>
        {
            var page = new RealCollectionListPage();
            return (
                Import: page.ImportButtonForTest != null,
                Template: page.ImportTemplateButtonForTest != null,
                Log: page.ImportLogButtonForTest != null);
        });

        Assert.True(names.Import);
        Assert.True(names.Template);
        Assert.True(names.Log);
    }

    [Fact(DisplayName = "TC-RC-IMP-PAGE-02 页面导入入口写入主表与明细")]
    public void Page_ImportFileForTest_WritesMasterAndDetails()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var title = TitlePrefix + Guid.NewGuid().ToString("N")[..8];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", title, 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });

        try
        {
            Assert.True(Session.CanCreate(Session.CurrentModuleId),
                "测试用户应有收款管理新增权限");

            var result = RealCollectionImportTestData.RunOnSta(() =>
            {
                var page = new RealCollectionListPage();
                return page.ImportFileForTest(path);
            });

            Assert.Equal(1, result.Success);
            using var db = new SageLightDbContext();
            var master = db.FinaRealCollections.AsNoTracking()
                .Single(r => r.Title == title);
            Assert.Equal(10m, master.Amount);
            Assert.True(db.FinaHasReceiveds.AsNoTracking()
                .Any(h => h.RealCollectionId == master.RealCollectionId));
        }
        finally
        {
            File.Delete(path);
            RealCollectionImportTestData.CleanupByTitlePrefix(TitlePrefix);
        }
    }
}
