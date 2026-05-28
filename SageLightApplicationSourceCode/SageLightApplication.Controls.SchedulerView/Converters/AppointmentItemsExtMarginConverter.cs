using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView.Converters
{
    public class AppointmentItemsExtMarginConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            AppointmentVM cvm = (AppointmentVM)value;

            if (parameter.ToString() == "Text")
            {
                if (cvm.Length > 0)
                    return new Thickness(2, 0, 0, 0);
                else
                    return new Thickness(5);
            }
            else if (parameter.ToString() == "Root")
            {
                if (cvm.Length > 0)
                    return new Thickness(1.5);
                else
                    return new Thickness(3);
            }
            else
                return new Thickness(0);
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return new NotImplementedException("Convert back is not implemented on BooleanToScrollbarVisibilityConverter");
        }
    }
}
