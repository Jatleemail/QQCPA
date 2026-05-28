using System;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Browser;
using System.Collections.ObjectModel;
using SageLightApplication.Controls.SchedulerView.ViewModel;
using SageLightApplication.Controls.SchedulerView.Panels;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucDay : ItemsControl
    {
        #region Variables
        private ContentControl ccTimeSlots = null;
        private ContentControl ccAppointments = null;
        private ScrollViewer svContent = null;
        #endregion

        #region Event Variables
        public event EventHandler AppointmentItem_Updated;
        public event EventHandler AppointmentItem_Created;
        #endregion

        #region Constructor
        public ucDay()
        {
            DefaultStyleKey = typeof(ucDay);
        }
        #endregion

        #region Methods
        #region OnApplyTemplate
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            ccTimeSlots = (ContentControl)base.GetTemplateChild("ccTimeSlots");
            ccAppointments = (ContentControl)base.GetTemplateChild("ccAppointments");
            svContent = (ScrollViewer)base.GetTemplateChild("svContent");

            PopulateContent();
        }
        #endregion

        #region PopulateContent
        private void PopulateContent()
        {
            DayVM vm = (DayVM)this.DataContext;
            ObservableCollection<ucDayItem> _List = new ObservableCollection<ucDayItem>();
            int CurrentMinutes = 0;

            if (ccTimeSlots != null)
            {
                if (!vm.IsInWeekView)
                {
                    ucTimeSlots ucTs = new ucTimeSlots();
                    ucTs.Content_Loaded += new EventHandler(TimeSlots_Loaded);
                    ucTs.DataContext = vm.TimeSlotViewModel;
                    ccTimeSlots.Content = ucTs;
                }
                else
                    ccTimeSlots.Content = null;
            }

            for (int i = 0; i < vm.CalendarViewModel.TimeSlotsPerDay; i++)
            {
                ucDayItem di = new ucDayItem(CurrentMinutes);
                di.DataContext = vm.Copy();
                di.AppointmentItem_Created += new EventHandler(AppointmentItem_Created);
                _List.Add(di);
                CurrentMinutes += (int)vm.CalendarViewModel.MinutesPerHour;
            }

            this.ItemsSource = _List;

            if (!vm.IsInWeekView)
            {
                AppointmentItemsPanel pnl = new AppointmentItemsPanel();
                pnl.CalendarViewModel = vm.CalendarViewModel;

                foreach (AppointmentVM app in vm.CalendarViewModel.Appointments)
                {
                    if (app.StartDate.Date == vm.CalendarViewModel.CurrentDate.Date && app.Length == 0)
                    {
                        ucAppointment ucApp = new ucAppointment(vm.CalendarViewModel, pnl);
                        ucApp.AppointmentItem_Updated += new EventHandler(AppointmentItem_Updated);
                        ucApp.DataContext = app;                        
                        pnl.Children.Add(ucApp);
                    }
                }

                ccAppointments.Content = pnl;
            }
        }
        #endregion
        #endregion

        #region Events
        #region TimeSlots_Loaded
        private void TimeSlots_Loaded(object sender, EventArgs e)
        {
            ucTimeSlotItem currentTimeItem = (ucTimeSlotItem)(sender as ucTimeSlots).Items[0];
            double i = currentTimeItem.Height;
            svContent.ScrollToVerticalOffset(i * DateTime.Now.Hour);
        }
        #endregion
        #endregion
    }
}
