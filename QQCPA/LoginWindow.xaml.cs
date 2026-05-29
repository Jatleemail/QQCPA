using DevExpress.Xpf.Editors;
using Microsoft.Data.SqlClient;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using System;
using System.Windows;
using System.Windows.Input;

namespace QQCPA;

public partial class LoginWindow : Window
{
    public LoginWindow()
    {
        InitializeComponent();
        TxtPassword.KeyDown += (s, e) => { if (e.Key == Key.Enter) BtnLogin_Click(s, e); };
        TxtLoginName.Focus();
    }

    private void BtnLogin_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var db = new SageLightDbContext();
            var auth = new AuthService(db);

            var user = auth.Login(TxtLoginName.Text, TxtPassword.Text);
            if (user != null)
            {
                DictCache.Init();

                var main = new MainWindow();
                main.Show();
                Close();
            }
            else
            {
                TxtError.Text = "用户名或密码不正确，请重新输入";
                TxtError.Visibility = Visibility.Visible;
            }
        }
        catch (InvalidOperationException ex)
        {
            TxtError.Text = ex.Message;
            TxtError.Visibility = Visibility.Visible;
            MessageBox.Show(ex.Message, "数据库配置错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (SqlException)
        {
            const string message = "无法连接到 SQL Server。请检查 App.config 中的 SageLightDb 连接字符串、SQL Server 服务状态以及实例名是否正确。";
            TxtError.Text = message;
            TxtError.Visibility = Visibility.Visible;
            MessageBox.Show(message, "数据库连接失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }
}
