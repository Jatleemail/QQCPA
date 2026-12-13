using System.Security.Claims;
using QQCPA.Server.Features.UC006_ProjectList;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC006_ProjectList;

public class ProjectListQueryFlowTests
{
    private static PermissionService Permissions()
        => PermissionService.FromClaims(new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim("perm", "003002:L") }, "Test")));

    private static ProjectListRequest Request(string keyword)
        => new(keyword, null, null, null, null, null, null, null, null, null, Skip: 0, Take: 20);

    [Fact]
    public async Task Current_node_is_returned_for_project_in_progress()
    {
        await using var db = TestDb.Create();
        var query = new ProjectListQuery(db);

        var result = await query.ExecuteAsync(Request("北京境外非政府组织发展服务中心"), Permissions());

        var row = Assert.Single(result.Items, r => r.ProjectId == 53007);
        Assert.Equal("项目提交", row.CurrentFlowNode);
    }

    [Fact]
    public async Task Flow_without_current_row_has_no_current_node()
    {
        await using var db = TestDb.Create();
        var query = new ProjectListQuery(db);

        var result = await query.ExecuteAsync(Request("北京市华舟律师事务所2018审计"), Permissions());

        var row = Assert.Single(result.Items, r => r.ProjectId == 33832);
        Assert.Equal(string.Empty, row.CurrentFlowNode);
    }

    [Fact]
    public async Task Project_without_flow_guid_has_no_current_node()
    {
        await using var db = TestDb.Create();
        var query = new ProjectListQuery(db);

        var result = await query.ExecuteAsync(Request("北京通港网络有限公司四分公司"), Permissions());

        var row = Assert.Single(result.Items, r => r.ProjectId == 1);
        Assert.Equal(string.Empty, row.CurrentFlowNode);
    }
}
