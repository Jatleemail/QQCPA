using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using QQCPA.Data;

namespace QQCPA.Views.KnowledgeManagement;

/// <summary>
/// 知识管理一级页：顶部最新文件列表 + 中部注意事项 + 底部导航按钮
/// （对齐老 Knowledge OverviewPage 的 NewFileList + 红色虚线注意事项区）。
/// </summary>
public partial class OverviewPage : UserControl
{
    private const int TopN = 20;

    public OverviewPage()
    {
        InitializeComponent();
        Loaded += (s, e) => LoadDashboard();
    }

    private void LoadDashboard()
    {
        using var db = new SageLightDbContext();
        LstNewFiles.ItemsSource = db.FileManagements
            .OrderByDescending(f => f.CreateTime)
            .Take(TopN)
            .Select(f => new KnowledgeFileItem
            {
                FileId = f.FileId,
                Name = f.Name,
                CreateTime = f.CreateTime
            })
            .ToList();
    }

    private void Show(UserControl p, string t) { new Window { Title = t, Content = p, Width = 1000, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen }.ShowDialog(); }
    private void BtnFile_Click(object s, RoutedEventArgs e) => Show(new FileManagementPage(), "文件管理");
    private void BtnSearch_Click(object s, RoutedEventArgs e) => Show(new FileSearchPage(), "文件搜索");
    private void BtnInfo_Click(object s, RoutedEventArgs e) => Show(new InfoPage(), "通知公告");
}

/// <summary>知识 OverviewPage 最新文件列表展示项。</summary>
public sealed class KnowledgeFileItem
{
    public int FileId { get; set; }
    public string Name { get; set; }
    public DateTime CreateTime { get; set; }
    public string CreateTimeText => CreateTime.ToString("MM-dd");
}
