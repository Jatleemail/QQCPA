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
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView.Panels
{
    public class DayOfWeekItemsPanel : Panel
    {
        #region Methods
        #region ArrangeOverride
        protected override Size ArrangeOverride(Size finalSize)
        {
            if (this.Children != null && this.Children.Count > 0)
            {
                int x = 0;
                double ChildWidth = finalSize.Width / this.Children.Count;
                double PreviousChildWidth = 0;

                for (int i = 0; i < this.Children.Count; i++)
                {
                    if (i == 0)
                        x = 0;
                    else
                        x += (int)PreviousChildWidth;

                    PreviousChildWidth = ChildWidth;

                    if (this.Children[i].GetType().Equals(typeof(ucDayOfWeekItem)))
                        ((this.Children[i] as ucDayOfWeekItem).DataContext as DaysOfWeekVM).CalendarViewModel.DayItemWidth = ChildWidth;

                    this.Children[i].Arrange(new Rect(x, 0, ChildWidth, finalSize.Height));
                }
            }

            return base.ArrangeOverride(finalSize);
        }
        #endregion

        #region MeasureOverride
        protected override Size MeasureOverride(Size availableSize)
        {
            if (this.Children != null && this.Children.Count > 0)
            {
                int NumberOfChildren = this.Children.Count;
                int ChildWidth = (int)availableSize.Width / NumberOfChildren;

                foreach (UIElement child in this.Children)
                {
                    if (child != null)
                        child.Measure(new Size(ChildWidth, availableSize.Height));
                }
            }

            return availableSize;
        }
        #endregion
        #endregion
    }
}
