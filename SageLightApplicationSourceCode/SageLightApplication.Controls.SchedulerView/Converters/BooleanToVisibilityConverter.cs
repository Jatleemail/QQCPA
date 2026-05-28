using System;
using System.Net;
using System.Windows;
using System.Windows.Data;

namespace SageLightApplication.Controls.SchedulerView.Converters
{
    public class BooleanToVisibilityConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if ((bool)value)
                return Visibility.Visible;
            else
                return Visibility.Collapsed;
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if ((Visibility)value == Visibility.Visible)
                return true;
            else if ((Visibility)value == Visibility.Collapsed)
                return false;
            else
                return false;
        } 
    }
}
