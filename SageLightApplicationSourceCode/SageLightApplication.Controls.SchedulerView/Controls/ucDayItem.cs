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
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucDayItem : ucBaseContentControl
    {
        #region Variables
        private int _CurrentTimeSlot = 0;
        private ChildWindow cw = null;
        #endregion

        #region Event Variables
        public event EventHandler AppointmentItem_Created;
        #endregion

        #region Constructor
        public ucDayItem(int CurrentTimeSlot)
        {
            DefaultStyleKey = typeof(ucDayItem);
            _CurrentTimeSlot = CurrentTimeSlot;
            this.Loaded += new RoutedEventHandler(ucDayContentItem_Loaded);
            base.MouseEnter += new MouseEventHandler(ucDayContentItem_MouseEnter);
            base.MouseLeave += new MouseEventHandler(ucDayContentItem_MouseLeave);
            base.MouseDoubleClick += new MouseDblClickHandler(ucDayContentItem_MouseDoubleClick);
        }
        #endregion

        #region Methods
        #region PopulateContent
        private void PopulateContent()
        {
            DayVM vm = (DayVM)this.DataContext;
            TimeSpan CurrentHour = new TimeSpan(0, _CurrentTimeSlot, 0);

            if ((CurrentHour.Hours < 8 || CurrentHour.Hours > 17) || vm.CalendarViewModel.CurrentDate.DayOfWeek == System.DayOfWeek.Saturday || vm.CalendarViewModel.CurrentDate.DayOfWeek == System.DayOfWeek.Sunday)
                vm.ActiveContentBackground = vm.DayView.ContentNonWorkHoursBackground;
            else
                vm.ActiveContentBackground = vm.DayView.ContentWorkHoursBackground;

            this.DataContext = vm;
        }
        #endregion
        #endregion

        #region Events
        #region ucDayContentItem_Loaded
        private void ucDayContentItem_Loaded(object sender, RoutedEventArgs e)
        {
            PopulateContent();
        }
        #endregion

        #region ucDayContentItem_MouseLeave
        private void ucDayContentItem_MouseLeave(object sender, MouseEventArgs e)
        {
            (this.DataContext as DayVM).MouseOverOpacity = 0;
        }
        #endregion

        #region ucDayContentItem_MouseEnter
        private void ucDayContentItem_MouseEnter(object sender, MouseEventArgs e)
        {
            (this.DataContext as DayVM).MouseOverOpacity = 1;
        }
        #endregion

        #region ucDayContentItem_MouseDoubleClick
        private void ucDayContentItem_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            cw = new ChildWindow();
            ucAppointmentItem ai = new ucAppointmentItem();
            ai.Created += new EventHandler(ai_Created);
            ai.DataContext = new AppointmentVM()
            {
                StartDate = DateTime.Now.Date,
                EndDate = DateTime.Now.Date,
                StartTime = DateTime.Now.TimeOfDay,
                EndTime = DateTime.Now.TimeOfDay,
                IsNewAppointment = true
            };
            cw.Content = ai;
            cw.Show();
        }
        #endregion

        #region ai_Created
        private void ai_Created(object sender, EventArgs e)
        {
            if (cw != null)
                cw.Close();

            if (AppointmentItem_Created != null)
                AppointmentItem_Created(sender, e);
        }
        #endregion
        #endregion
    }
}
