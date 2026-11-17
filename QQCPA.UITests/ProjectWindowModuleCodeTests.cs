using QQCPA.Helpers;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目窗权限模块号解析：必须取 DataConfig 的 ProjectInfoPage（003002），
/// 不能跟随宿主 Session.CurrentModuleId——客户窗口打开项目窗时宿主是 002001。
/// 静态 Session 会被改写，故与后端集合串行。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class ProjectWindowModuleCodeTests
{
    [Fact(DisplayName = "TC-PWIN-04 项目模块号不随宿主模块变化")]
    public void ResolveProjectModuleCode_IgnoresHostModule()
    {
        var original = Session.CurrentModuleId;
        try
        {
            Session.CurrentModuleId = "002001"; // 客户模块（CustomerWindow 的宿主）
            Assert.Equal("003002", ProjectWindow.ResolveProjectModuleCode());

            Session.CurrentModuleId = "003002";
            Assert.Equal("003002", ProjectWindow.ResolveProjectModuleCode());
        }
        finally
        {
            Session.CurrentModuleId = original;
        }
    }
}
