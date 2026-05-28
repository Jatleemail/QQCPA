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
    public class MonthV
    {
        #region Properties
        public Brush HeaderBackground { get; set; }
        public Brush HeaderBorderBrush { get; set; }
        public Thickness HeaderBorderThickness { get; set; }
        public Brush HeaderForeground { get; set; }
        public Brush ContentBackground { get; set; }
        public Brush ContentBorderBrush { get; set; }
        public Thickness ContentBorderThickness { get; set; }
        public Brush CurrentDateHeaderBackground { get; set; }
        public Brush CurrentDateHeaderBorderBrush { get; set; }
        public Thickness CurrentDateHeaderBorderThickness { get; set; }
        public Brush CurrentDateHeaderForeground { get; set; }
        public Brush CurrentDateContentBackground { get; set; }
        public Brush CurrentDateContentBorderBrush { get; set; }
        public Thickness CurrentDateContentBorderThickness { get; set; }
        public Brush LegendForeground { get; set; }
        public Brush LegendBackground { get; set; }
        public Brush LegendBorderBrush { get; set; }
        public Thickness LegendBorderThickness { get; set; }
        #endregion

        #region Constructor
        public MonthV(string MonthYear)
        {
            LoadView(MonthYear);
        }
        #endregion

        #region Methods
        #region LoadView
        private void LoadView(string MonthYear)
        {
            ResourceDictionary rd = FunctionExtensions.LoadResourceDictionary(MonthYear);

            HeaderBackground = rd["ContentHeaderBackground"] as Brush;
            HeaderBorderBrush = rd["ContentHeaderBorderBrush"] as Brush;
            HeaderBorderThickness = (Thickness)rd["ContentHeaderBorderThickness"];
            HeaderForeground = rd["ContentHeaderForeground"] as Brush;
            ContentBackground = rd["ContentBackground"] as Brush;
            ContentBorderBrush = rd["ContentBorderBrush"] as Brush;
            ContentBorderThickness = (Thickness)rd["ContentBorderThickness"];
            CurrentDateHeaderBackground = rd["CurrentDateHeaderBackground"] as Brush;
            CurrentDateHeaderBorderBrush = rd["CurrentDateHeaderBorderBrush"] as Brush;
            CurrentDateHeaderBorderThickness = (Thickness)rd["CurrentDateHeaderBorderThickness"];
            CurrentDateHeaderForeground = rd["CurrentDateHeaderForeground"] as Brush;
            CurrentDateContentBackground = rd["CurrentDateBackground"] as Brush;
            CurrentDateContentBorderBrush = rd["CurrentDateBorderBrush"] as Brush;
            CurrentDateContentBorderThickness = (Thickness)rd["CurrentDateBorderThickness"];
            LegendForeground = rd["LegendForeground"] as Brush;
            LegendBackground = rd["LegendBackground"] as Brush;
            LegendBorderBrush = rd["LegendBorderBrush"] as Brush;
            LegendBorderThickness = (Thickness)rd["LegendBorderThickness"];
        }
        #endregion
        #endregion
    }
}
