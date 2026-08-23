using QQCPA.Data;
using QQCPA.Helpers;
using System;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class UserEditPage : UserControl
{
    public event Action? ProfileSaved;

    public UserEditPage()
    {
        InitializeComponent();
        var user = Session.CurrentUser;
        if (user != null)
        {
            TxtLoginName.Text = user.LoginName;
            TxtUserName.Text = user.Name;
            TxtEmail.Text = user.Email;
            TxtPhone.Text = user.Phone;
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var user = Session.CurrentUser;
        if (user != null)
        {
            var db = new SageLightDbContext();
            var u = db.SysUsers.Find(user.UserId);
            if (u != null)
            {
                u.Name = TxtUserName.Text;
                u.Email = TxtEmail.Text;
                u.Phone = TxtPhone.Text;

                if (!string.IsNullOrEmpty(TxtPassword.Text))
                {
                    u.EncryptPassword = TxtPassword.Text; // 老系统明文存储，登录端同时兼容明文/MD5
                }

                db.SaveChanges();

                Session.CurrentUser.Name = u.Name;
                Session.CurrentUser.Email = u.Email;
                Session.CurrentUser.Phone = u.Phone;

                ProfileSaved?.Invoke();
                MessageBox.Show("个人信息更新成功", "提示", MessageBoxButton.OK);
            }
        }
    }
}
