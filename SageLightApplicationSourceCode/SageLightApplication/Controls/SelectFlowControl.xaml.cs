using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;

namespace SageLightApplication.Windows
{
    public partial class SelectFlowControl : UserControl
    {
        private FlowDomainContext _flowContext = new FlowDomainContext();
        private List<Flow_BaseInfo> _baseInfoList = new List<Flow_BaseInfo>();
        public string ModuleID { get; set; }
        public int ServiceTypeID { get; set; }
        public int FlowID { get; set; }

        public List<Flow_BaseInfo> BaseInfoList
        {
            get { return _baseInfoList; }
            set { _baseInfoList = value; }
        }
        private int _serviceType;
        public int ServiceType
        {
            get { return _serviceType; }
            set { _serviceType = value; }
        }
        public SelectFlowControl()
        {
            InitializeComponent();
        }

        public void InitializeData(int serviceType)
        {
            LoadOperation<Flow_BaseInfo> lo = this._flowContext.Load(this._flowContext.GetFlowByConditionQuery("003002001", 5));
            lo.Completed += (s, e) =>
            {
                IEnumerator<Flow_BaseInfo> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    _baseInfoList.Add(ie.Current);
                }
                ContentListBox.ItemsSource = _baseInfoList;
            };
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            if (ContentListBox.SelectedItem != null)
            {

            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {

        }

        private void FlowRadioButton_Click(object sender, RoutedEventArgs e)
        {

        }

        private void ChildWindow_Loaded(object sender, RoutedEventArgs e)
        {
            InitializeData(ServiceType);
        }

        private void ContentListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            FlowID = (ContentListBox.SelectedItem as Flow_BaseInfo).FlowID;
        }
    }

    public class BaseInfo : INotifyPropertyChanged
    {
        public DateTime CreateTime { get; set; }
        public string Description { get; set; }
        public string FlowName { get; set; }
        public int FlowID { get; set; }
        private bool isSelected;

        public bool IsSelected
        {
            get { return isSelected; }
            set
            {
                isSelected = value;
                NotifyPropertyChanged("IsSelected");
            }
        }

        #region INotifyPropertyChanged Members
        public event PropertyChangedEventHandler PropertyChanged;
        public void NotifyPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }
        #endregion
    }
}

