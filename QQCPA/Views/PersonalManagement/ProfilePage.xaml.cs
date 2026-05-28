using QQCPA.Helpers;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class ProfilePage : UserControl
{
    public ProfilePage()
    {
        InitializeComponent();
        LoadProfile();
    }

    public void LoadProfile()
    {
        var u = Session.CurrentUser;
        if (u != null)
        {
            TxtLoginName.Text = u.LoginName;
            TxtName.Text = u.Name;
            TxtSex.Text = u.Sex;
            TxtEmail.Text = u.Email ?? "未设置";
            TxtPhone.Text = u.Phone ?? "未设置";
            TxtAddress.Text = u.Address ?? "未设置";
            TxtEducation.Text = u.Education ?? "未设置";
            TxtPosition.Text = u.Position ?? "未设置";
        }
    }

    private void BtnEdit_Click(object sender, RoutedEventArgs e)
    {
        var editPage = new UserEditPage();
        editPage.ProfileSaved += () => LoadProfile();
        new Window
        {
            Title = "编辑个人资料",
            Content = editPage,
            Width = 500,
            Height = 400,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }
}
