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

namespace SageLightApplication.Controls.SchedulerView
{
    public class ucMonthItem : Control
    {
        #region Variables
        Border brdHeader = null;
        #endregion

        #region Event Variables
        public event EventHandler Day_Clicked;
        #endregion

        #region Constructor
        public ucMonthItem()
        {
            DefaultStyleKey = typeof(ucMonthItem);
        }
        #endregion

        #region Methods
        #region OnApplyTemplate
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            brdHeader = (Border)base.GetTemplateChild("brdHeader");

            brdHeader.MouseLeftButtonUp += new MouseButtonEventHandler(brdHeader_MouseLeftButtonUp);
        }
        #endregion        
        #endregion        

        #region Events
        #region brdHeader_MouseLeftButtonUp
        private void brdHeader_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (Day_Clicked != null)
                Day_Clicked(this.DataContext, null);
        }
        #endregion
        #endregion
    }
}
