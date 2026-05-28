using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView.Converters
{
    public class AppointmentItemsExtVisibilityConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            CalendarVM cvm = (CalendarVM)value;

            if (cvm.CurrentDateView == Utility.DateView.WorkWeek || cvm.CurrentDateView == Utility.DateView.FullWeek)
                return Visibility.Visible;
            else
                return Visibility.Collapsed;
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return new NotImplementedException("Convert back is not implemented on BooleanToScrollbarVisibilityConverter");
        }
    }
}
