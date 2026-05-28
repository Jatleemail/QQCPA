using System.Collections.ObjectModel;
using System.ComponentModel;

namespace SageLightApplication.Views.SystemManagement
{
    public class WorkFlowModel : INotifyPropertyChanged
    {
        private object _value;
        public object Value
        {
            get
            {
                return _value;
            }
            set
            {
                _value = value;
                NotifyPropertyChanged("Value");
            }
        }

        private string _caption;
        public string Caption
        {
            get
            {
                return _caption;
            }
            set
            {
                _caption = value;
                NotifyPropertyChanged("Value");
            }
        }

        public int Style { get; set; }

        private ObservableCollection<WorkFlowModel> _subWorkflow;
        public ObservableCollection<WorkFlowModel> SubWorkflow 
        {
            get
            {
                return _subWorkflow;
            }
            set
            {
                _subWorkflow = value;
                NotifyPropertyChanged("SubWorkflow");
            }
        }

        public WorkFlowModel()
        {
            this.Style = 0;
        }

        #region INotifyPropertyChanged Members
        protected void NotifyPropertyChanged(string prop)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(prop));
            }
        }
        public event PropertyChangedEventHandler PropertyChanged;
        #endregion
    }
}
