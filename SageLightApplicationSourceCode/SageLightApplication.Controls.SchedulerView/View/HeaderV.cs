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
using SageLightApplication.Controls.SchedulerView.Utility;

namespace SageLightApplication.Controls.SchedulerView.View
{
    public class HeaderV
    {
        #region Properties
        public Brush DayBackground_AnimationBrush { get; set; }
        public Brush DayBackground_BackgroundBrush { get; set; }
        public Brush DayBackground_BorderBrush { get; set; }
        public Brush DayHoverBrush { get; set; }
        public Brush DayNormalBrush { get; set; }
        public Brush DaySelectedBrush { get; set; }
        public Thickness DayBackground_BorderThickness { get; set; }

        public Brush WeekBackground_AnimationBrush { get; set; }
        public Brush WeekBackground_BackgroundBrush { get; set; }
        public Brush WeekBackground_BorderBrush { get; set; }
        public Brush WeekHoverBrush { get; set; }
        public Brush WeekNormalBrush { get; set; }
        public Brush WeekSelectedBrush { get; set; }
        public Thickness WeekBackground_BorderThickness { get; set; }

        public Brush MonthBackground_AnimationBrush { get; set; }
        public Brush MonthBackground_BackgroundBrush { get; set; }
        public Brush MonthBackground_BorderBrush { get; set; }
        public Brush MonthHoverBrush { get; set; }
        public Brush MonthNormalBrush { get; set; }
        public Brush MonthSelectedBrush { get; set; }
        public Thickness MonthBackground_BorderThickness { get; set; }

        public Brush YearBackground_AnimationBrush { get; set; }
        public Brush YearBackground_BackgroundBrush { get; set; }
        public Brush YearBackground_BorderBrush { get; set; }
        public Brush YearHoverBrush { get; set; }
        public Brush YearNormalBrush { get; set; }
        public Brush YearSelectedBrush { get; set; }
        public Thickness YearBackground_BorderThickness { get; set; }
        #endregion

        #region Constructor
        public HeaderV()
        {
            LoadView();
        }
        #endregion

        #region Methods
        #region LoadView
        private void LoadView()
        {
            ResourceDictionary rd = FunctionExtensions.LoadResourceDictionary("Header");

            DayBackground_AnimationBrush = rd["DayBackground_AnimationBrush"] as Brush;
            DayBackground_BackgroundBrush = rd["DayBackground_BackgroundBrush"] as Brush;
            DayBackground_BorderBrush = rd["DayBackground_BorderBrush"] as Brush;
            DayHoverBrush = rd["DayHoverBrush"] as Brush;
            DayNormalBrush = rd["DayNormalBrush"] as Brush;
            DaySelectedBrush = rd["DaySelectedBrush"] as Brush;
            DayBackground_BorderThickness = (Thickness)rd["DayBackground_BorderThickness"];

            WeekBackground_AnimationBrush = rd["WeekBackground_AnimationBrush"] as Brush;
            WeekBackground_BackgroundBrush = rd["WeekBackground_BackgroundBrush"] as Brush;
            WeekBackground_BorderBrush = rd["WeekBackground_BorderBrush"] as Brush;
            WeekHoverBrush = rd["WeekHoverBrush"] as Brush;
            WeekNormalBrush = rd["WeekNormalBrush"] as Brush;
            WeekSelectedBrush = rd["WeekSelectedBrush"] as Brush;
            WeekBackground_BorderThickness = (Thickness)rd["WeekBackground_BorderThickness"];

            MonthBackground_AnimationBrush = rd["MonthBackground_AnimationBrush"] as Brush;
            MonthBackground_BackgroundBrush = rd["MonthBackground_BackgroundBrush"] as Brush;
            MonthBackground_BorderBrush = rd["MonthBackground_BorderBrush"] as Brush;
            MonthHoverBrush = rd["MonthHoverBrush"] as Brush;
            MonthNormalBrush = rd["MonthNormalBrush"] as Brush;
            MonthSelectedBrush = rd["MonthSelectedBrush"] as Brush;
            MonthBackground_BorderThickness = (Thickness)rd["MonthBackground_BorderThickness"];

            YearBackground_AnimationBrush = rd["YearBackground_AnimationBrush"] as Brush;
            YearBackground_BackgroundBrush = rd["YearBackground_BackgroundBrush"] as Brush;
            YearBackground_BorderBrush = rd["YearBackground_BorderBrush"] as Brush;
            YearHoverBrush = rd["YearHoverBrush"] as Brush;
            YearNormalBrush = rd["YearNormalBrush"] as Brush;
            YearSelectedBrush = rd["YearSelectedBrush"] as Brush;
            YearBackground_BorderThickness = (Thickness)rd["YearBackground_BorderThickness"];
        }
        #endregion
        #endregion
    }
}
