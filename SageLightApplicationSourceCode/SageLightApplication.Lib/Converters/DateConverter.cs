using System.Windows.Data;
using System;

namespace SageLightApplication.Lib.Converters
{
    public class DateConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value != null)
            {
                DateTime date = (DateTime)value;
                return date.ToString("yyyy年%M月%d日");
            }
            return null;
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            DateTime date = (DateTime)value;
            return date.ToString("yyyy年%M月%d日");
        }
        public object ConvertDBTime(object value)
        {
            if (value != null)
            {
                DateTime date = (DateTime)value;
                return date.ToString("yyyy-%M-%d");
            }
            return null;
        }
    }

    public class ContentDateConverter : IValueConverter
    {
        public object Convert(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            object obj = null;
            if (value == null)
            {
                return "没有";
            }
            switch (parameter.ToString())
            {
                case "IsPerformance":
                    if ((bool)value == true)
                    {
                        obj = "有";
                    }
                    else
                    {
                        obj = "没有";
                    }
                    break;
                case "IsSettlement":
                    if ((bool)value == true)
                    {
                        obj = "有";
                    }
                    else
                    {
                        obj = "没有";
                    }
                    break;  
            }
            return obj;
        }

        public object ConvertBack(object value, System.Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return null;
        }
    }
}
