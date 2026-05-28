using System;
using System.Net;
using System.Windows;
using System.Windows.Data;

namespace SageLightApplication.Controls.SchedulerView.Converters
{
    public class DateToDayStringConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            DateTime dt = DateTime.Parse(value.ToString());

            if (parameter.ToString() == "LongDay")
                return System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.DayNames[(int)dt.DayOfWeek].ToString();
            else if (parameter.ToString() == "ShortDay")
                return dt.Day.ToString();
            else
                return string.Empty;
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return new NotImplementedException("Convert Back is not implemented in DateToDayStringConverter");
        } 
    }
}
