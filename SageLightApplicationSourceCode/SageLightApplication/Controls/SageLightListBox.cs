using System;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Models;

namespace SageLightApplication.Controls
{
    public class SageLightListBox : ListBox
    {
        private bool _isMultiSelect = false;
        /// <summary>
        /// 是否允许多选，默认false
        /// </summary>
        public bool IsMultiSelect
        {
            get { return _isMultiSelect; }
            set { _isMultiSelect = value; }
        }
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            string xaml = "";
            if (IsMultiSelect)
            {
                xaml = "<DataTemplate xmlns=\"http://schemas.microsoft.com/client/2007\"><Grid><Grid.ColumnDefinitions>"
                    + "<ColumnDefinition width=\"25\"/>"
                    + "<ColumnDefinition/>"
                    + "</Grid.ColumnDefinitions>"
                    + "<CheckBox IsChecked=\"{Binding Path=Selected,Mode=TwoWay}\" Width=\"20\"/>"
                    + "<TextBlock Tag=\"{Binding Path=ID}\" Text=\"{Binding Path=Name}\" Grid.Column=\"1\"/>"
                    + "</Grid>"
                    + "</DataTemplate>";
            }
            else
            {
                xaml = "<DataTemplate xmlns=\"http://schemas.microsoft.com/client/2007\"><Grid>"
                    + "<TextBlock Tag=\"{Binding Path=ID}\" Text=\"{Binding Path=Name}\"/>"
                    + "</Grid>"
                    + "</DataTemplate>";
            }
            DataTemplate temp = (DataTemplate)XamlReader.Load(xaml);
            temp.LoadContent();
            this.ItemTemplate =temp;
        }
    }
}
