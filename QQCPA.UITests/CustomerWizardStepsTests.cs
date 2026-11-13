using System;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 客户新增向导节点条数据构造（纯逻辑，无数据库）。
/// 三步固定节点「基本信息 / 联系人 / 确认创建」，状态由当前步驱动。
/// </summary>
public sealed class CustomerWizardStepsTests
{
    [Fact]
    public void Step0_只有基本信息为当前()
    {
        var nodes = CustomerWizardSteps.BuildNodes(0);

        Assert.Equal(3, nodes.Count);
        Assert.Equal(new[] { "基本信息", "联系人", "确认创建" },
            new[] { nodes[0].NodeName, nodes[1].NodeName, nodes[2].NodeName });

        Assert.True(nodes[0].IsFirst);
        Assert.False(nodes[1].IsFirst);
        Assert.False(nodes[2].IsFirst);

        Assert.True(nodes[0].IsCurrent);
        Assert.False(nodes[0].IsCompleted);
        Assert.False(nodes[0].IsPending);
        Assert.Equal("进行中", nodes[0].StatusText);

        Assert.True(nodes[1].IsPending);
        Assert.False(nodes[1].IsCompleted);
        Assert.Equal("未开始", nodes[1].StatusText);

        Assert.True(nodes[2].IsPending);
        Assert.Equal("未开始", nodes[2].StatusText);
    }

    [Fact]
    public void Step1_基本信息完成_联系人进行中()
    {
        var nodes = CustomerWizardSteps.BuildNodes(1);

        Assert.True(nodes[0].IsCompleted);
        Assert.False(nodes[0].IsCurrent);
        Assert.Equal("已完成", nodes[0].StatusText);

        Assert.True(nodes[1].IsCurrent);
        Assert.False(nodes[1].IsCompleted);
        Assert.False(nodes[1].IsPending);
        Assert.Equal("进行中", nodes[1].StatusText);

        Assert.True(nodes[2].IsPending);
    }

    [Fact]
    public void Step2_前两步完成_确认创建进行中()
    {
        var nodes = CustomerWizardSteps.BuildNodes(2);

        Assert.True(nodes[0].IsCompleted);
        Assert.True(nodes[1].IsCompleted);
        Assert.Equal("已完成", nodes[1].StatusText);

        Assert.True(nodes[2].IsCurrent);
        Assert.False(nodes[2].IsCompleted);
        Assert.Equal("进行中", nodes[2].StatusText);
    }

    [Fact]
    public void 互斥性_每个节点恰好一种状态()
    {
        for (int step = 0; step < CustomerWizardSteps.TotalSteps; step++)
        {
            var nodes = CustomerWizardSteps.BuildNodes(step);
            foreach (var n in nodes)
            {
                int states = (n.IsCurrent ? 1 : 0) + (n.IsCompleted ? 1 : 0) + (n.IsPending ? 1 : 0);
                Assert.Equal(1, states);
            }
        }
    }

    [Fact]
    public void 越界抛参数异常()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CustomerWizardSteps.BuildNodes(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => CustomerWizardSteps.BuildNodes(CustomerWizardSteps.TotalSteps));
    }
}
