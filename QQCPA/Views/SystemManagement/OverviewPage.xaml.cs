using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class OverviewPage : UserControl
{
    public OverviewPage()
    {
        InitializeComponent();
    }

    private void ShowInWindow(UserControl page, string title)
    {
        var window = new Window
        {
            Title = title,
            Content = page,
            Width = 1000,
            Height = 700,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        window.ShowDialog();
    }

    private void BtnUser_Click(object sender, RoutedEventArgs e) => ShowInWindow(new UserPage(), "用户管理");
    private void BtnRole_Click(object sender, RoutedEventArgs e) => ShowInWindow(new RolePage(), "角色管理");
    private void BtnAuthority_Click(object sender, RoutedEventArgs e) => ShowInWindow(new AuthorityPage(), "权限查看");
    private void BtnOrg_Click(object sender, RoutedEventArgs e) => ShowInWindow(new OrganizationPage(), "组织架构");
    private void BtnInstitution_Click(object sender, RoutedEventArgs e) => ShowInWindow(new InstitutionPage(), "机构管理");
    private void BtnDict_Click(object sender, RoutedEventArgs e) => ShowInWindow(new DictionaryPage(), "字典管理");
    private void BtnWorkflow_Click(object sender, RoutedEventArgs e) => ShowInWindow(new WorkflowPage(), "流程设置");
    private void BtnLog_Click(object sender, RoutedEventArgs e) => ShowInWindow(new LogPage(), "系统日志");
    private void BtnProjNum_Click(object sender, RoutedEventArgs e) => ShowInWindow(new ProjectNumberPage(), "项目编号规则");
    private void BtnOther_Click(object sender, RoutedEventArgs e) => ShowInWindow(new OtherPage(), "其他设置");
}
