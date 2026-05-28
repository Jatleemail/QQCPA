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

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucImageButton : Button
    {
        #region Dependency Variables
        public static DependencyProperty ButtonFillProperty = DependencyProperty.Register("ButtonFill", typeof(SolidColorBrush), typeof(ucImageButton), new PropertyMetadata(new SolidColorBrush(Colors.Black)));
        public static DependencyProperty ButtonContentProperty = DependencyProperty.Register("ButtonContent", typeof(DependencyObject), typeof(ucImageButton), new PropertyMetadata(null));
        public static DependencyProperty ButtonContentHeightProperty = DependencyProperty.Register("ButtonContentHeight", typeof(double), typeof(ucImageButton), new PropertyMetadata(10D));
        public static DependencyProperty ButtonContentWidthProperty = DependencyProperty.Register("ButtonContentWidth", typeof(double), typeof(ucImageButton), new PropertyMetadata(10D));
        #endregion

        #region Dependency Properties
        public SolidColorBrush ButtonFill
        {
            get { return (SolidColorBrush)this.GetValue(ButtonFillProperty); }
            set { this.SetValue(ButtonFillProperty, value); }
        }
        public DependencyObject ButtonContent
        {
            get { return (DependencyObject)this.GetValue(ButtonContentProperty); }
            set { this.SetValue(ButtonContentProperty, value); }
        }
        public double ButtonContentHeight
        {
            get { return (double)this.GetValue(ButtonContentHeightProperty); }
            set { this.SetValue(ButtonContentHeightProperty, value); }
        }
        public double ButtonContentWidth
        {
            get { return (double)this.GetValue(ButtonContentWidthProperty); }
            set { this.SetValue(ButtonContentWidthProperty, value); }
        }
        #endregion

        #region Constructor
        public ucImageButton()
        {
            DefaultStyleKey = typeof(ucImageButton);
        }
        #endregion
    }
}
