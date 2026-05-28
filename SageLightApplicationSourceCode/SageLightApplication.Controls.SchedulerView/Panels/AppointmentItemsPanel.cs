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
using System.Linq;
using System.Collections.Generic;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView.Panels
{
    public class AppointmentItemsPanel : BaseAppointmentPanel
    {
        #region Methods
        #region ArrangeOverride
        protected override Size ArrangeOverride(Size finalSize)
        {
            for (int i = 0; i < this.Children.Count; i++)
            {
                double y = 0;
                double x = 0;
                Size ChildSize = new Size();

                UIElement child = (UIElement)this.Children[i];

                if (child.GetType() == typeof(ucAppointment))
                {
                    ucAppointment item = (ucAppointment)child;

                    int count = 1;
                    int position = 0;
                    CalculateItemsInSlot(item, out count, out position);

                    ChildSize = CalculateHeightWidth(finalSize, (AppointmentVM)item.DataContext, count);

                    x = CalendarViewModel.TimeSlotWidth;

                    switch (CalendarViewModel.CurrentDateView)
                    {
                        case DateView.Day:
                            x += ChildSize.Width * position;
                            break;
                        case DateView.WorkWeek:
                        case DateView.FullWeek:
                            x += CalculateX((AppointmentVM)item.DataContext, finalSize.Width, count, position);
                            break;
                    }

                    y = CalculateY((AppointmentVM)item.DataContext);
                }

                child.Arrange(new Rect(x, y, ChildSize.Width, ChildSize.Height));
            }

            return base.ArrangeOverride(finalSize);
        }
        #endregion

        #region MeasureOverride
        protected override Size MeasureOverride(Size availableSize)
        {
            foreach (UIElement child in this.Children)
            {
                if (child != null && child.GetType() == typeof(ucAppointment))
                {
                    ucAppointment item = (ucAppointment)child;
                    int count = 1;
                    int position = 0;
                    CalculateItemsInSlot(item, out count, out position);

                    Size tmpSize = CalculateHeightWidth(availableSize, (AppointmentVM)item.DataContext, count);

                    child.Measure(tmpSize);
                }
            }

            return new Size(availableSize.Width, (((24 / (int)CalendarViewModel.HoursPerDay) * (60 / (int)CalendarViewModel.TimeSlotsPerHour) * CalendarViewModel.DayItemHeight) + 8));
        }
        #endregion

        #region CalculateItemsInSlot
        private void CalculateItemsInSlot(ucAppointment item, out int count, out int position)
        {
            AppointmentVM vm = (AppointmentVM)item.DataContext;
            count = 1;
            position = 0;

            List<ucAppointment> apps = this.Children.Select(c => c as ucAppointment).Where(c => c.GetType() == typeof(ucAppointment)).ToList();
            foreach (ucAppointment app in apps)
            {
                AppointmentVM avm = (AppointmentVM)app.DataContext;
                if (avm != vm && avm.StartDate.Date == vm.StartDate.Date && TimeIntersection(avm.StartTime, avm.EndTime, vm.StartTime, vm.EndTime))
                    count++;
            }

            for (int i = 0; i < apps.Count(); i++)
            {
                if (apps.ElementAt(i) == item)
                    position = i;
            }
        }
        #endregion

        #region CalculateHeightWidth
        private Size CalculateHeightWidth(Size AvailableSize, AppointmentVM vm, int count)
        {
            double Width = 0;
            double Height = 0;
            double MinuteHeight = 0;
            MinuteHeight += (vm.StartTime.Minutes / (60 / (int)CalendarViewModel.TimeSlotsPerHour)) * CalendarViewModel.DayItemHeight;

            if (vm.EndTime.Hours - vm.StartTime.Hours != 0)
                Height = ((vm.EndTime.Hours - vm.StartTime.Hours) * CalendarViewModel.DayItemHeight) * ((int)CalendarViewModel.TimeSlotsPerHour);

            if (vm.StartTime.Minutes > 0)
                Height -= MinuteHeight;

            MinuteHeight = (vm.EndTime.Minutes / (60 / (int)CalendarViewModel.TimeSlotsPerHour)) * CalendarViewModel.DayItemHeight;

            Height += MinuteHeight;

            switch (CalendarViewModel.CurrentDateView)
            {
                case DateView.Day:
                    Width = (AvailableSize.Width - CalendarViewModel.TimeSlotWidth) / count;
                    break;
                case DateView.WorkWeek:
                    Width = (AvailableSize.Width - CalendarViewModel.TimeSlotWidth) / 5 / count;
                    break;
                case DateView.FullWeek:
                    Width = (AvailableSize.Width - CalendarViewModel.TimeSlotWidth) / 7 / count;
                    break;
                case DateView.Month:
                case DateView.Year:
                    Width = 0;
                    break;
            }

            if (Width < 0)
                Width = 0;

            return new Size(Width, Height);
        }
        #endregion

        #region CalculateX
        private double CalculateX(AppointmentVM vm, double width, int count, int position)
        {
            DateTime _MondaysDate = CalendarViewModel.CurrentDate.AddDays((int)System.DayOfWeek.Monday - (int)CalendarViewModel.CurrentDate.DayOfWeek);
            long DateDiff = FunctionExtensions.DateDiff(DateInterval.Day, _MondaysDate.Date, vm.StartDate.Date);

            if (CalendarViewModel.CurrentDateView == DateView.FullWeek)
                DateDiff += 1;

            return (double)DateDiff * CalendarViewModel.DayItemWidth * width * count + width * position;
        }
        #endregion

        #region CalculateY
        private double CalculateY(AppointmentVM vm)
        {
            return (double)(vm.StartTime.Hours * CalendarViewModel.TimeSlotsPerHour * CalendarViewModel.DayItemHeight) + ((vm.StartTime.Minutes / (60 / (int)CalendarViewModel.TimeSlotsPerHour)) * CalendarViewModel.DayItemHeight);
        }
        #endregion

        #region DateIntersection
        private bool DateIntersection(DateTime r1start, DateTime r1end, DateTime r2start, DateTime r2end)
        {
            DateTime sStart = r1start.Date > r2start.Date ? r1start.Date : r2start.Date;
            DateTime sEnd = r1end.Date < r2end.Date ? r1end.Date : r2end.Date;
            return sStart.Date <= sEnd.Date;
        }
        #endregion

        #region TimeIntersection
        private bool TimeIntersection(TimeSpan r1start, TimeSpan r1end, TimeSpan r2start, TimeSpan r2end)
        {
            TimeSpan sStart = r1start > r2start ? r1start : r2start;
            TimeSpan sEnd = r1end < r2end ? r1end : r2end;
            return sStart <= sEnd;
        }
        #endregion
        #endregion
    }
}
