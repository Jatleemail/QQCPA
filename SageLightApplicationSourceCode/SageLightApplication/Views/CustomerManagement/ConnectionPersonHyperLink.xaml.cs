using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Lib.Definitions;
using System.Windows.Media;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using System;
using System.Linq;
using System.ComponentModel;
using System.Windows.Markup;
using SageLightApplication.Windows;

namespace SageLightApplication.Views.CustomerManagement
{
    /// <summary>
    /// Description for FileView.
    /// </summary>
    public partial class CPHyperLink : UserControl
    {
        #region 注册Conditions依赖属性
        private Cust_OrganizationWithCP _connectionPerson;
        public Cust_OrganizationWithCP ConnectionPerson
        {
            get { return (Cust_OrganizationWithCP)_connectionPerson; }
            set { SetValue(ConnectionPersonProperty, value); }
        }

        public static readonly DependencyProperty ConnectionPersonProperty = DependencyProperty.Register(
            "ConnectionPerson", typeof(Cust_OrganizationWithCP), typeof(CPHyperLink), new PropertyMetadata(null, new PropertyChangedCallback(ConnectionPersonChanged)));

        private static void ConnectionPersonChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            CPHyperLink fb = (sender as CPHyperLink);
            if (fb != null)
            {
                if (fb._connectionPerson != null)
                {
                    fb._connectionPerson.PropertyChanged -= new PropertyChangedEventHandler(fb.ConnectionPerson_PropertyChanged);
                }
                fb._connectionPerson =(Cust_OrganizationWithCP)e.NewValue;
                if (fb._connectionPerson != null)
                {
                    fb._connectionPerson.PropertyChanged += new PropertyChangedEventHandler(fb.ConnectionPerson_PropertyChanged);
                }
            }
        }
        #endregion

        /// <summary>
        /// Initializes a new instance of the FileView class.
        /// </summary>
        public CPHyperLink()
        {
            InitializeComponent();
        }

        private void CPHyperLink_Click(object sender, RoutedEventArgs e)
        {
            if (sender != null)
            {
                HyperlinkButton link = sender as HyperlinkButton;
                if (link != null)
                {
                    ConnectionPersonChildWindow window = new ConnectionPersonChildWindow();
                    window.ConnectionPerson = link.Tag as Cust_ConnectionPerson;
                    window.Show();
                }
            }
        }
        private void ConnectionPerson_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName.Equals("ConnectionPerson"))
            {
                DisplayUri();
            }
        }

        private void DisplayUri()
        {
            Cust_OrganizationWithCP temp = _connectionPerson;
            if (temp.ConnectionPerson != null)
            {
                int[] tempints;
                int alllink = 0;
                RootStackPanel.Children.Clear();
                foreach (Cust_ConnectionPerson tempccp in temp.ConnectionPerson)
                {
                    string tempname;
                    HyperlinkButton temphlb;

                    if (alllink > 0)
                    {
                        tempname = ",";
                    }
                    else
                    {
                        tempname = string.Empty;
                    }

                    //设置显示名称
                    tempname = tempname + tempccp.Name;
                    //建立超链接
                    temphlb = new HyperlinkButton();
                    temphlb.Content = tempname;
                    temphlb.Foreground = (Brush)App.Current.Resources["LightBlueBrush"];
                    temphlb.Click += new RoutedEventHandler(CPHyperLink_Click);
                    //记录客户ID和联系人ID
                    tempints = new int[2];
                    tempints[0] = temp.CustOrganization.CustID;
                    tempints[1] = tempccp.ID;
                    //将两ID付给超链接的TAG
                    temphlb.Tag = tempccp;
                    RootStackPanel.Children.Add(temphlb);

                    alllink++;
                }
            }
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            DisplayUri();
        }

    }
}