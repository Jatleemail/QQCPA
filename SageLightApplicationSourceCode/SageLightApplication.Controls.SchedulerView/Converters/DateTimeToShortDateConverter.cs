using System;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SageLightApplication.Controls.SchedulerView.Converters
{
    public class DateTimeToShortDateConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return DateTime.Parse(value.ToString()).ToShortDateString();
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return new NotImplementedException("Convert back is not implemented on BooleanToScrollbarVisibilityConverter");
        } 
    }
}
