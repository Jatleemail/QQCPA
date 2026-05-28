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

namespace SageLightApplication.Controls.SchedulerView.Utility
{
    public enum DayOfWeekShortDesc
    {
        Sun = 1,
        Mon = 2,
        Tue = 3,
        Wed = 4,
        Thr = 5,
        Fri = 6,
        Sat = 7
    }

    public enum DayOfWeekLongDesc
    {
        Sunday = 1,
        Monday = 2,
        Tuesday = 3,
        Wednesday = 4,
        Thursday = 5,
        Friday = 6,
        Saturday = 7
    }

    public enum MonthsInYearShortDesc
    {
        Jan = 1,
        Feb = 2,
        Mar = 3,
        Apr = 4,
        May = 5,
        Jun = 6,
        Jul = 7,
        Aug = 8,
        Sep = 9,
        Oct = 10,
        Nov = 11,
        Dec = 12
    }

    public enum MonthsInYearLongDesc
    {
        January = 1,
        Febuary = 2,
        March = 3,
        April = 4,
        May = 5,
        June = 6,
        July = 7,
        August = 8,
        September = 9,
        October = 10,
        November = 11,
        December = 12
    }

    public enum BaseDescToUse
    {
        Default = 1,
        Short = 2,
        Long = 3
    }

    public enum MinutesPerHour
    {
        Five = 5,
        Six = 6,
        Ten = 10,
        Fifteen = 15,
        Thirty = 30,
        Sixty = 60
    }

    public enum HoursPerDay
    {
        Two = 2,
        Four = 4,
        Eight = 8,
        Twelve = 12,
        TwentyFour = 24
    }

    public enum DateInterval
    {
        Day,
        DayOfYear,
        Hour,
        Minute,
        Month,
        Quarter,
        Second,
        Weekday,
        WeekOfYear,
        Year
    }

    public enum DateView
    {
        Day = 1,
        WorkWeek = 2,
        FullWeek = 3,
        Month = 4,
        Year = 5
    }

    public enum AppointmentValueOptions
    {
        Urgent = 1,
        Normal = 2
    }

    public enum DateFormat
    {
        LongMonthDayNumberYear = 1,
        ShortMonthDayNumberYear = 2,
        LongMonthDayLongStringYear = 3,
        ShortMonthDayShortStringYear = 4,
        LongMonthYear = 5,
        ShortMonthYear = 6,
        LongDay = 7,
        ShortMonth = 8,
        LongMonth = 9
    }

    public enum GuideButtonType
    {
        Day = 1,
        Week = 2,
        Month = 3,
        Year = 4
    }

    public enum GuideButtonState
    {
        MouseEnter = 0,
        Pressed = 1,
        Normal = 2
    }
}
