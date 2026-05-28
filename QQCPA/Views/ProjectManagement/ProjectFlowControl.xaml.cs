using QQCPA.Data;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class ProjectFlowControl : UserControl
{
    private readonly SageLightDbContext _db = new();
    public ProjectFlowControl()
    {
        InitializeComponent();
    }

    public void LoadFlow(string transationGuid)
    {
        if (string.IsNullOrEmpty(transationGuid))
        {
            TxtNoFlow.Visibility = System.Windows.Visibility.Visible;
            return;
        }

        var transactions = _db.FlowDealTransations
            .Where(t => t.TransationGuid == transationGuid)
            .OrderBy(t => t.CreateTime)
            .Select(t => new
            {
                t.TransationId,
                节点名称 = t.Node != null ? t.Node.NodeName : "",
                待处理用户 = t.ToDoUser,
                已处理用户 = t.DealUser,
                是否当前处理 = t.IsCurrentDeal ? "是" : "否",
                处理标识 = t.DealFlag,
                完成时间 = t.CompleteTime,
                创建时间 = t.CreateTime,
            })
            .ToList();

        if (transactions.Count == 0)
        {
            TxtNoFlow.Visibility = System.Windows.Visibility.Visible;
            return;
        }
        else
        {
            TxtNoFlow.Visibility = System.Windows.Visibility.Collapsed;
        }

        gridFlow.ItemsSource = transactions;
    }
}
