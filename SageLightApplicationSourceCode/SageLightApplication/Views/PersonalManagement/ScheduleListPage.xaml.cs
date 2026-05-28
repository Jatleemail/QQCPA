using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Navigation;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Views.PersonalManagement
{
    public partial class ScheduleListPage : Page
    {
        List<AppointmentVM> AVMlist = new List<AppointmentVM>();
        public ScheduleListPage()
        {
            InitializeComponent();
        }

        // Executes when the user navigates to this page.
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            for (int index = 0; index < 1; index++)
            {
                AppointmentVM v = new AppointmentVM();
                v.IsNewAppointment = true;
                v.StartDate = DateTime.Now.Date;
                v.StartTime = TimeSpan.Parse("10:00");
                v.EndDate = DateTime.Now.Date;
                v.EndTime = TimeSpan.Parse("11:30");
                v.ID = 1;
                v.Desc = "test";
                AVMlist.Add(v);
            }
            outlook.ItemsSource = AVMlist;
        }

    }
}
