using QQCPA.Server.Data.Entities;
using QQCPA.Server.Features.UC012_ProjectDetail;
using Xunit;

namespace QQCPA.Server.Tests.Features.UC012_ProjectDetail;

public class FlowProgressBuilderTests
{
    [Fact]
    public void History_row_without_current_flag_or_complete_time_does_not_throw()
    {
        var node = new FlowNode { NodeId = 1, FlowId = 1, NodeName = "节点A", Sort = 1 };
        var history = new List<FlowDealTransation>
        {
            new()
            {
                TransationId = 1,
                FlowId = 1,
                NodeId = 1,
                IsCurrentDeal = false,
                CompleteTime = null,
            },
        };

        var items = FlowProgressBuilder.Build(history, new[] { node });

        var item = Assert.Single(items);
        Assert.True(item.IsCompleted);
        Assert.Equal(string.Empty, item.DealUserText);
        Assert.Equal("节点A", item.NodeName);
    }
}
