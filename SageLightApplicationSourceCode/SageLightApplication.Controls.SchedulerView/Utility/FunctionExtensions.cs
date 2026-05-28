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
using System.Windows.Markup;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using System.Collections.ObjectModel;

namespace SageLightApplication.Controls.SchedulerView.Utility
{
    public class FunctionExtensions
    {
        #region AddRanage
        public static void AddRange<T>(List<T> _InList, ref List<T> _OutList, bool _ClearList)
        {
            if (_ClearList && (_OutList != null) && _OutList.Count > 0)
                _OutList.Clear();

            foreach (T _Item in _InList)
                _OutList.Add(_Item);
        }

        public static void AddRange<T>(List<T> _InList, ref UIElementCollection _OutList, bool _ClearList)
        {
            if (_ClearList && (_OutList != null) && _OutList.Count > 0)
                _OutList.Clear();

            foreach (T _Item in _InList)
                _OutList.Add((UIElement)((object)_Item));
        }

        public static UIElementCollection AddRange<T>(List<T> _InList, UIElementCollection _OutList, bool _ClearList)
        {
            if (_ClearList && (_OutList != null) && _OutList.Count > 0)
                _OutList.Clear();

            foreach (T _Item in _InList)
                _OutList.Add((UIElement)((object)_Item));

            return _OutList;
        }
        #endregion

        #region AddDays
        public static DateTime? AddDays(DateTime time, int days)
        {
            System.Globalization.Calendar cal = new GregorianCalendar();

            try
            {
                return cal.AddDays(time, days);
            }
            catch (System.ArgumentException)
            {
                return null;
            }
        }
        #endregion

        #region ConvertStringToColor
        public static SolidColorBrush ConvertStringToColor(string _Name)
        {
            if (_Name.Length > 0)
            {
                string _Color = "<SolidColorBrush xmlns='http://schemas.microsoft.com/client/2007'";
                _Color += " xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
                _Color += " Color='" + _Name + "'/>";
                return (SolidColorBrush)System.Windows.Markup.XamlReader.Load(_Color);
            }
            else
                return new SolidColorBrush();
        }
        #endregion

        #region DateDiff
        public static long DateDiff(DateInterval interval, DateTime dt1, DateTime dt2)
        {
            return DateDiff(interval, dt1, dt2, System.Globalization.DateTimeFormatInfo.CurrentInfo.FirstDayOfWeek);
        }

        public static long DateDiff(DateInterval interval, DateTime dt1, DateTime dt2, DayOfWeek eFirstDayOfWeek)
        {
            if (interval == DateInterval.Year)
                return dt2.Year - dt1.Year;

            if (interval == DateInterval.Month)
                return (dt2.Month - dt1.Month) + (12 * (dt2.Year - dt1.Year));

            TimeSpan ts = dt2 - dt1;

            if (interval == DateInterval.Day || interval == DateInterval.DayOfYear)
                return FunctionExtensions.Round(ts.TotalDays);

            if (interval == DateInterval.Hour)
                return FunctionExtensions.Round(ts.TotalHours);

            if (interval == DateInterval.Minute)
                return FunctionExtensions.Round(ts.TotalMinutes);

            if (interval == DateInterval.Second)
                return FunctionExtensions.Round(ts.TotalSeconds);

            if (interval == DateInterval.Weekday)
                return FunctionExtensions.Round(ts.TotalDays / 7.0);

            if (interval == DateInterval.WeekOfYear)
            {
                while (dt2.DayOfWeek != eFirstDayOfWeek)
                    dt2 = dt2.AddDays(-1);
                while (dt1.DayOfWeek != eFirstDayOfWeek)
                    dt1 = dt1.AddDays(-1);
                ts = dt2 - dt1;
                return FunctionExtensions.Round(ts.TotalDays / 7.0);
            }

            if (interval == DateInterval.Quarter)
            {
                double d1Quarter = GetQuarter(dt1.Month);
                double d2Quarter = GetQuarter(dt2.Month);
                double d1 = d2Quarter - d1Quarter;
                double d2 = (4 * (dt2.Year - dt1.Year));
                return FunctionExtensions.Round(d1 + d2);
            }

            return 0;
        }
        #endregion

        #region FormatDate
        public static string FormatDate(DateFormat FormatValue, DateTime Value)
        {
            string returnDate = Value.ToShortDateString();

            switch (FormatValue)
            {
                case DateFormat.LongMonthDayLongStringYear:
                    returnDate = Value.ToString("MMMM dddd, yyyy");
                    break;
                case DateFormat.LongMonthDayNumberYear:
                    returnDate = Value.ToString("MMMM dd, yyyy");
                    break;
                case DateFormat.LongMonthYear:
                    returnDate = Value.ToString("MMMM yyyy");
                    break;
                case DateFormat.ShortMonthDayNumberYear:
                    returnDate = Value.ToString("MMM dd, yyyy");
                    break;
                case DateFormat.ShortMonthDayShortStringYear:
                    returnDate = Value.ToString("MMM ddd, yyyy");
                    break;
                case DateFormat.LongDay:
                    returnDate = Value.ToString("dddd");
                    break;
                case DateFormat.ShortMonth:
                    returnDate = Value.ToString("MMM");
                    break;
                case DateFormat.LongMonth:
                    returnDate = Value.ToString("MMMM");
                    break;
            }

            return returnDate;
        }
        #endregion

        #region GetQuarter
        private static int GetQuarter(int nMonth)
        {
            if (nMonth <= 3)
                return 1;
            if (nMonth <= 6)
                return 2;
            if (nMonth <= 9)
                return 3;
            return 4;
        }
        #endregion

        #region LoadResourceDictionary
        public static ResourceDictionary LoadResourceDictionary(String FileName)
        {
            XDocument xaml = XDocument.Load("/SageLightApplication.Controls.SchedulerView;component/Assets/Styles/" + FileName + "View.xaml");
            return XamlReader.Load(xaml.ToString()) as ResourceDictionary;
        }
        #endregion

        #region RoundTime
        public static TimeSpan RoundTime(TimeSpan ts, MinutesPerHour TimeSlot)
        {
            TimeSpan retVal = ts;

            switch (TimeSlot)
            {
                case MinutesPerHour.Five:
                    break;
                case MinutesPerHour.Six:
                    break;
                case MinutesPerHour.Ten:
                    break;
                case MinutesPerHour.Fifteen:
                    if (ts.Minutes > 0 && ts.Minutes <= 8)
                        retVal = retVal.Subtract(new TimeSpan(0, ts.Minutes, 0));
                    else if (ts.Minutes > 8 && ts.Minutes <= 15)
                        retVal = retVal.Add(new TimeSpan(0, 15 - ts.Minutes, 0));
                    else if (ts.Minutes > 15 && ts.Minutes <= 23)
                        retVal = retVal.Subtract(new TimeSpan(0, ts.Minutes - 15, 0));
                    else if (ts.Minutes > 23 && ts.Minutes <= 30)
                        retVal = retVal.Add(new TimeSpan(0, 30 - ts.Minutes, 0));
                    else if (ts.Minutes > 30 && ts.Minutes < 38)
                        retVal = retVal.Subtract(new TimeSpan(0, ts.Minutes - 30, 0));
                    else if (ts.Minutes > 38 && ts.Minutes <= 45)
                        retVal = retVal.Add(new TimeSpan(0, 45 - ts.Minutes, 0));
                    else if (ts.Minutes > 45 && ts.Minutes <= 53)
                        retVal = retVal.Subtract(new TimeSpan(0, ts.Minutes - 45, 0));
                    else if (ts.Minutes > 53 && ts.Minutes <= 60)
                    {
                        retVal = retVal.Add(new TimeSpan(1, 0, 0));
                        retVal = retVal.Subtract(new TimeSpan(0, ts.Minutes, 0));
                    }
                    break;
                case MinutesPerHour.Thirty:
                    break;
            }

            return retVal;
        }
        #endregion

        #region Round
        public static long Round(double dVal)
        {
            if (dVal >= 0)
                return (long)Math.Floor(dVal);
            return (long)Math.Ceiling(dVal);
        }
        #endregion
    }
}
