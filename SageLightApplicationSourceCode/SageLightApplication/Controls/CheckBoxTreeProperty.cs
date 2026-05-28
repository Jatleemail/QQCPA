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
using System.ComponentModel;

namespace SageLightApplication.Controls
{
    public class CheckBoxTreeProperty : INotifyPropertyChanged
    {

        public CheckBoxTreeProperty(string displayStr, string selectV, string child, string parent, bool selected)
        {
            this.displayText = displayStr;
            this.selectedValue = selectV;
            this.childValue = child;
            this.parentValue = parent;
            this.isSelected = selected;
        }

        //--当前要显示的文本  
        private string displayText;

        public string DisplayText
        {
            get { return displayText; }
            set 
            {
                if ((this.displayText.Equals(value) != true))
                {
                    this.displayText = value;
                    this.RaisePropertyChanged("DisplayText");
                }
            
            }
        }

        //--当前选择的值  
        private string selectedValue;

        public string SelectedValue
        {
            get { return selectedValue; }
            set 
            {
                if ((this.selectedValue.Equals(value) != true))
                {
                    this.selectedValue = value;
                    this.RaisePropertyChanged("SelectedValue");
                }
            }
        }

        //---子级绑定的值  
        private string childValue;

        public string ChildValue
        {
            get { return childValue; }
            set 
            {
                if ((this.childValue.Equals(value) != true))
                {
                    this.childValue = value;
                    this.RaisePropertyChanged("ChildValue");
                } 
            }
        }

        //--父级绑定的值  
        private string parentValue;

        public string ParentValue
        {
            get { return parentValue; }
            set 
            {
                if ((this.parentValue.Equals(value) != true))
                {
                    this.parentValue = value;
                    this.RaisePropertyChanged("ParentValue");
                } 
            }
        }

        /// <summary>
        /// 是否被选中.
        /// </summary>
        private bool? isSelected;

        /// <summary>
        /// 是否被选中.
        /// </summary>
        public bool? IsSelected
        {
            get
            {
                return isSelected;
            }
            set
            {
                if (value != isSelected)
                {
                    isSelected = value;
                    RaisePropertyChanged("IsSelected");
                }
            }
        }


        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;

        protected void RaisePropertyChanged(string propertyName)
        {
            System.ComponentModel.PropertyChangedEventHandler propertyChanged = this.PropertyChanged;
            if ((propertyChanged != null))
            {
                propertyChanged(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
            }
        }
       

    }
}
