using System;
using System.Windows;
using System.Windows.Threading;

namespace SageLightApplication.Lib.Helper
{
    public class DoubleClickHelper
    {
        private DispatcherTimer timer;
        private FrameworkElement currentFrameworkElement;
        public event EventHandler<DoubleClickEventArgs> OnDoubleClick;

        public DoubleClickHelper()
        {
            if (timer == null)
            {
                timer = new DispatcherTimer();
                timer.Interval = TimeSpan.FromMilliseconds(300);
                timer.Tick += new EventHandler(timer_Tick);
            }
        }

        public void SendMessage(FrameworkElement fe)
        {
            if (fe == null)
            {
                return;
            }

            if (timer.IsEnabled == false)
            {
                timer.Start();
            }

            if (!fe.Equals(currentFrameworkElement))
            {
                fe.Tag = 1;
            }
            else
            {
                fe.Tag = 2;
            }

            currentFrameworkElement = fe;
        }

        void timer_Tick(object sender, EventArgs e)
        {
            if (timer.IsEnabled == true)
            {
                timer.Stop();
            }

            if ((int)currentFrameworkElement.Tag == 2)
            {
                OnDoubleClick(null, new DoubleClickEventArgs(currentFrameworkElement));
            }

            currentFrameworkElement = null;
        }
    }

    public class DoubleClickEventArgs : EventArgs
    {
        private FrameworkElement currentFrameworkElement;

        public FrameworkElement CurrentFrameworkElement
        {
            get { return currentFrameworkElement; }
            set { currentFrameworkElement = value; }
        }
        
        public DoubleClickEventArgs( FrameworkElement fe )
        {
            currentFrameworkElement = fe;
        }
    }
}
