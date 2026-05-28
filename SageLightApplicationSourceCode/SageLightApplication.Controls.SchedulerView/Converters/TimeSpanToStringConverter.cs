using System;
using System.Windows;
using System.Windows.Data;

namespace SageLightApplication.Controls.SchedulerView.Converters
{
    public class TimeSpanToStringConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            TimeSpan ts = (TimeSpan)value;
            string retVal = "";

            if (ts.Hours > 12)
            {
                retVal += ts.Hours - 12;
                retVal += ":" + ts.Minutes + " PM";
            }
            else
            {
                retVal += ts.Hours;
                retVal += ":" + ts.Minutes + " AM";
            }

            return retVal;
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return DateTime.Parse(value.ToString()).TimeOfDay;
        }
    }
}
