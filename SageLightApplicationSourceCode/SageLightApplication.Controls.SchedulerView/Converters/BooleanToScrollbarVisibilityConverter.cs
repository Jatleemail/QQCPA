using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace SageLightApplication.Controls.SchedulerView.Converters
{
    public class BooleanToScrollbarVisibilityConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if ((bool)value)
                return ScrollBarVisibility.Hidden;
            else
                return ScrollBarVisibility.Auto;
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return new NotImplementedException("Convert back is not implemented on BooleanToScrollbarVisibilityConverter");
        } 
    }
}
