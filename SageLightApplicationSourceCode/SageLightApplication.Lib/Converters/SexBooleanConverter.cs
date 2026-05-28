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
using System.Windows.Data;

namespace SageLightApplication.Lib.Converters
{
    /// <summary>
    /// 双向 <see cref="IValueConverter"/>，使您可以将 boolean 属性的反向值绑定到依赖属性。
    /// </summary>
    public class SexBooleanConverter : IValueConverter
    {
        /// <summary>
        /// 将给定 <paramref name="value"/> 转换为其反向值。
        /// </summary>
        /// <param name="value">要转换的"男女"值。</param>
        /// <param name="targetType">要转换到的 type (已忽略)。</param>
        /// <param name="parameter">可选参数(已忽略)。</param>
        /// <param name="culture">转换的区域性(已忽略)。</param>
        /// <returns>输入 <paramref name="value"/> 的反向值。</returns>
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            string tempstr =(string)value;
            bool result = false;
            if (tempstr != null)
            {
                if (tempstr.Equals("男"))
                {
                    result = true;
                }
                else
                {
                    result = false;
                }
            }
            else
            {
                result = true;
            }

            return result;
        }

        /// <summary>
        /// <see cref="Convert"/> 的反向值。
        /// </summary>
        /// <param name="value">要转换回的值。</param>
        /// <param name="targetType">要转换到的 type (已忽略)。</param>
        /// <param name="parameter">可选参数(已忽略)。</param>
        /// <param name="culture">转换的区域性(已忽略)。</param>
        /// <returns>输入 <paramref name="value"/> 的反向值。</returns>
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            string tempstr = "男";
            bool tempbool = false;

            if (value != null)
            {
                tempbool = (bool)value;
            }
            else
            {
                tempbool = true;
            }

            if (tempbool)
            {
                tempstr = "男";
            }
            else
            {
                tempstr = "女";
            }

            return tempstr;
        }
    }
}
