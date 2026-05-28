using System;
using System.ComponentModel;

namespace SageLightApplication.Controls.SchedulerView.ViewModel
{
    public class BaseViewModel : INotifyPropertyChanged
    {
        #region Event Variables
        public event PropertyChangedEventHandler PropertyChanged;
        #endregion

        #region Methods
        #region OnPropertyChanged
        public void RaisePropertyChanged(string PropertyName)
        {
            if (PropertyChanged != null)
                PropertyChanged.Invoke(this, new PropertyChangedEventArgs(PropertyName));
        }
        #endregion
        #endregion
    }
}
