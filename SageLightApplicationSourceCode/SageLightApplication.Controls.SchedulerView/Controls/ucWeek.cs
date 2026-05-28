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
using System.Collections.ObjectModel;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.ViewModel;
using SageLightApplication.Controls.SchedulerView.Panels;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucWeek : ItemsControl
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
        public ucWeek()
        {
            DefaultStyleKey = typeof(ucWeek);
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
            WeekVM vm = (WeekVM)this.DataContext;
            ObservableCollection<UIElement> _List = new ObservableCollection<UIElement>();
            AppointmentItemsPanel pnl = new AppointmentItemsPanel();

            int DayOffSet = 0;

            if (vm.CalendarViewModel.CurrentDateView == DateView.WorkWeek)
                DayOffSet = 5;
            else if (vm.CalendarViewModel.CurrentDateView == DateView.FullWeek)
                DayOffSet = 7;

            DateTime _StartDate = new DateTime();

            if (vm.CalendarViewModel.CurrentDateView == DateView.WorkWeek)
                _StartDate = vm.CalendarViewModel.CurrentDate.AddDays((int)System.DayOfWeek.Monday - (int)vm.CalendarViewModel.CurrentDate.DayOfWeek);
            else
                _StartDate = vm.CalendarViewModel.CurrentDate.AddDays((int)System.DayOfWeek.Sunday - (int)vm.CalendarViewModel.CurrentDate.DayOfWeek);

            for (int i = 0; i < DayOffSet; i++)
            {
                DateTime _TempDate = _StartDate.AddDays(i);

                CalendarVM cvm = vm.CalendarViewModel.Copy();
                cvm.CurrentDate = _StartDate.AddDays(i);

                DayVM dvm = new DayVM(cvm)
                {
                    DayView = vm.WeekView.DayView,
                    IsInWeekView = true
                };

                if (dvm.CalendarViewModel.CurrentDate.Date == DateTime.Now.Date)
                {
                    Border brd = new Border();
                    brd.BorderBrush = vm.WeekView.CurrentDateBorderBrush;
                    brd.BorderThickness = vm.WeekView.CurrentDateBorderThickness;
                    ucDay dc = new ucDay();
                    dvm.CalendarViewModel.DayItemWidth -= vm.WeekView.CurrentDateBorderThickness.Left + vm.WeekView.CurrentDateBorderThickness.Right;
                    dc.AppointmentItem_Created += new EventHandler(AppointmentItem_Created);
                    dc.AppointmentItem_Updated += new EventHandler(AppointmentItem_Updated);
                    dc.DataContext = dvm;
                    brd.Child = dc;
                    _List.Add(brd);
                }
                else
                {
                    ucDay dc = new ucDay();
                    dc.AppointmentItem_Created += new EventHandler(AppointmentItem_Created);
                    dc.AppointmentItem_Updated += new EventHandler(AppointmentItem_Updated);
                    dc.DataContext = dvm;
                    _List.Add(dc);
                }

                pnl.CalendarViewModel = vm.CalendarViewModel;

                foreach (AppointmentVM app in vm.CalendarViewModel.Appointments)
                {
                    if (app.StartDate.Date >= _StartDate.Date && app.StartDate.Date <= _StartDate.Date.AddDays(DayOffSet) && app.Length == 0)
                    {
                        ucAppointment ucApp = new ucAppointment(vm.CalendarViewModel, pnl);
                        ucApp.AppointmentItem_Updated += new EventHandler(AppointmentItem_Updated);
                        ucApp.DataContext = app;
                        pnl.Children.Add(ucApp);
                    }
                }
            }

            ucTimeSlots ucTs = new ucTimeSlots();
            ucTs.DataContext = vm.TimeSlotViewModel;
            ccTimeSlots.Content = ucTs;
            ucTs.Content_Loaded += new EventHandler(TimeSlots_Loaded);

            ccAppointments.Content = pnl;

            this.ItemsSource = _List;
        }
        #endregion
        #endregion

        #region Events
        #region TimeSlots_Loaded
        private void TimeSlots_Loaded(object sender, EventArgs e)
        {
            ucTimeSlotItem currentTimeItem = (ucTimeSlotItem)(sender as ucTimeSlots).Items[0];
            double hi = currentTimeItem.Height;
            svContent.ScrollToVerticalOffset(hi * DateTime.Now.Hour);
        }
        #endregion
        #endregion
    }
}
