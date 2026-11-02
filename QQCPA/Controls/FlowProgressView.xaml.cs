using System.Collections;
using System.Windows.Controls;

namespace QQCPA.Controls;

/// <summary>
/// 流程节点进度条（与 ProjectWindow 的流程进度控件同款视觉）。
/// 只管显示，节点数据由 <see cref="QQCPA.Views.ProjectManagement.FlowProgressBuilder"/> 构造。
/// </summary>
public partial class FlowProgressView : UserControl
{
    public FlowProgressView() => InitializeComponent();

    public IEnumerable? ItemsSource
    {
        get => PART_Items.ItemsSource;
        set => PART_Items.ItemsSource = value;
    }
}
