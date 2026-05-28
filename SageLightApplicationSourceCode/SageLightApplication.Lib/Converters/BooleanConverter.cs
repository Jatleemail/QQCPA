using System.Windows.Data;
using System;

namespace SageLightApplication.Lib.Converters
{
    /// <summary>
    /// 判断两个值是否相等
    /// </summary>
    public class BooleanConverter : IValueConverter
    {
        #region Methods
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            if (value == null) return false;
            else return (Boolean)value;
        }

        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            return (Boolean)value;
        }
        #endregion Methods 
      }
}
