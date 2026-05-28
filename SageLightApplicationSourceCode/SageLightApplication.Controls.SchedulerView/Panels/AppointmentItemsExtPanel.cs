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
using System.Collections.Generic;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView.Panels
{
    public class AppointmentItemsExtPanel : BaseAppointmentPanel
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

                    ChildSize = child.DesiredSize;
                    x = CalculateX((AppointmentVM)item.DataContext, finalSize.Width);
                    y = CalculateY(this.Children, (AppointmentVM)item.DataContext, i);
                    ChildSize = CalculateHeightWidth(finalSize, (AppointmentVM)item.DataContext);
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
                    Size tmpSize = child.DesiredSize;
                    ucAppointment item = (ucAppointment)child;

                    tmpSize = CalculateHeightWidth(availableSize, (AppointmentVM)item.DataContext);

                    child.Measure(tmpSize);
                }
            }

            return new Size(availableSize.Width, (((24 / (int)CalendarViewModel.HoursPerDay) * (60 / (int)CalendarViewModel.TimeSlotsPerHour) * CalendarViewModel.DayItemHeight) + 8));
        }
        #endregion

        #region CalculateHeightWidth
        private Size CalculateHeightWidth(Size AvailableSize, AppointmentVM vm)
        {
            double Width = 0;

            switch (CalendarViewModel.CurrentDateView)
            {
                case DateView.Day:
                case DateView.WorkWeek:
                case DateView.FullWeek:
                    int DayOffSet = 1;

                    if (CalendarViewModel.CurrentDateView == DateView.WorkWeek)
                        DayOffSet = 5;
                    else if (CalendarViewModel.CurrentDateView == DateView.FullWeek)
                        DayOffSet = 7;

                    Width = ((double)FunctionExtensions.DateDiff(DateInterval.Day,vm.StartDate, vm.EndDate) + 1) * (AvailableSize.Width / DayOffSet);
                    break;
            }

            if (Width < 0)
                Width = 0;

            return new Size(Width, CalendarViewModel.DayItemHeight);
        }
        #endregion

        #region CalculateX
        private double CalculateX(AppointmentVM vm, double width)
        {
            DateTime _MondaysDate = CalendarViewModel.CurrentDate.AddDays((int)System.DayOfWeek.Monday - (int)CalendarViewModel.CurrentDate.DayOfWeek);
            long DateDiff = FunctionExtensions.DateDiff(DateInterval.Day, _MondaysDate.Date, vm.StartDate.Date);

            if (CalendarViewModel.CurrentDateView == DateView.FullWeek)
                DateDiff += 1;

            return (double)DateDiff * CalendarViewModel.DayItemWidth;
        }
        #endregion

        #region CalculateY
        private double CalculateY(UIElementCollection _Children, AppointmentVM vm, int Index)
        {
            int Count = 0;

            for (int i = 0; i < Index; i++)
            {
                if ((_Children[i] as UIElement).GetType() == typeof(ucAppointment))
                {
                    UIElement ele = (UIElement)_Children[i];
                    AppointmentVM avm = (AppointmentVM)(ele as ucAppointment).DataContext;
                    if (avm.ID != vm.ID)
                    {
                        if (DateIntersection(avm.StartDate, avm.EndDate, vm.StartDate, vm.EndDate))
                            Count++;
                    }
                }
            }

            return Count * CalendarViewModel.DayItemHeight;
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
        #endregion
    }
}
