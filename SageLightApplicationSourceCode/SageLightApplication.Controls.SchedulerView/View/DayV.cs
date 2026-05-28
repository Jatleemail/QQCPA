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
    public class DayV
    {
        #region Properties
        public Brush ContentBorderBrush { get; set; }
        public Thickness ContentBorderThickness { get; set; }
        public Brush ContentForeground { get; set; }
        public Brush ContentHoverBackground { get; set; }
        public Brush ContentHoverBorderBrush { get; set; }
        public Thickness ContentHoverBorderThickness { get; set; }
        public Brush ContentNonWorkHoursBackground { get; set; }
        public Brush ContentWorkHoursBackground { get; set; }
        #endregion

        #region Constructor
        public DayV()
        {
            LoadView();
        }
        #endregion

        #region Methods
        #region LoadView
        public void LoadView()
        {
            ResourceDictionary rd = FunctionExtensions.LoadResourceDictionary("Day");

            ContentBorderBrush = rd["ContentBorderBrush"] as Brush;
            ContentBorderThickness = (Thickness)rd["ContentBorderThickness"];
            ContentForeground = rd["ContentForeground"] as Brush;
            ContentHoverBackground = rd["ContentHoverBackground"] as Brush;
            ContentHoverBorderBrush = rd["ContentHoverBorderBrush"] as Brush;
            ContentHoverBorderThickness = (Thickness)rd["ContentHoverBorderThickness"];
            ContentNonWorkHoursBackground = rd["ContentNonWorkHoursBackground"] as Brush;
            ContentWorkHoursBackground = rd["ContentWorkHoursBackground"] as Brush;
        }
        #endregion
        #endregion
    }
}
