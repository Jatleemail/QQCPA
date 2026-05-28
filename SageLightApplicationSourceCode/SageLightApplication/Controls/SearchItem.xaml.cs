using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Lib.Definitions;
using System.Windows.Media;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Assets.Resources;
using System;
using System.Collections.Generic;

namespace SageLightApplication.Controls
{
    /// <summary>
    /// Description for FileView.
    /// </summary>
    public partial class SearchItem : UserControl
    {
        #region 属性
       
        private Style _checkBoxStyle;
        //记录时间控件是否已初始化
        private bool _inputDateVIsInitialized = false;
        private bool _inputDateTVIsInitialized = false;
        //是否多选
        private bool _isMultiple = false;
        public bool IsMultiple
        {
            get { return _isMultiple; }
            set { _isMultiple = value; }
        }

        #endregion

        /// <summary>
        /// Initializes a new instance of the FileView class.
        /// </summary>
        public SearchItem()
        {
            InitializeComponent();
        }

        public SearchItem(SearchCondition searchCondition)
        {
            this.DataContext = searchCondition;
            InitializeComponent();

            if (Application.Current.Resources.Contains("SearchBoxCheckBoxStyle"))
            {
                _checkBoxStyle = (Style)Application.Current.Resources["SearchBoxCheckBoxStyle"];
                tempchb.Style = _checkBoxStyle;
            }
        }



        #region 事件

        private void inputDateV_LostFocus(object sender, RoutedEventArgs e)
        {
            SetSelected();
        }

        private void inputDateTV_LostFocus(object sender, RoutedEventArgs e)
        {
            SetSelected();
        }

        private void inputTextBoxTV_LostFocus(object sender, RoutedEventArgs e)
        {
            SetSelected();
        }

        private void inputTextBoxV_LostFocus(object sender, RoutedEventArgs e)
        {
            SetSelected();
        }

        private void inputTextBoxV_GotFocus(object sender, RoutedEventArgs e)
        {
            //SetSelected();
        }

        private void inputTextBoxTV_GotFocus(object sender, RoutedEventArgs e)
        {
            //SetSelected();
        }

        private void inputDateV_GotFocus(object sender, RoutedEventArgs e)
        {
            //SetSelected();
        }

        private void inputDateTV_GotFocus(object sender, RoutedEventArgs e)
        {
            //SetSelected();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            SearchCondition tempcd = (SearchCondition)this.DataContext;
            //初始化控件
            tempTextBlock.FontSize = this.FontSize;

            inputTextBoxV.FontSize = this.FontSize;
            inputDateV.FontSize = this.FontSize;

            inputTextBlock.FontSize = this.FontSize;
            inputTextBlockFV.FontSize = this.FontSize;
            inputTextBlockFTV.FontSize = this.FontSize;
            inputTextBlockRV.FontSize = this.FontSize;
            inputTextBlockRTV.FontSize = this.FontSize;
            inputTextBlock.Text = " " + ControlStrings.SearchBox_WordTo + " ";
            //inputTextBlock.Opacity = 0;
            inputTextBoxTV.FontSize = this.FontSize;
            inputDateTV.FontSize = this.FontSize;

            inputDateV.Width = this.FontSize * 8;
            inputDateTV.Width = this.FontSize * 8;

            inputDateV.Tag = this.DataContext;
            inputDateTV.Tag = this.DataContext;

            inputTextBoxV.Tag = this.DataContext;
            inputTextBoxTV.Tag = this.DataContext;

            //处理选择grid
            if (_isMultiple == false)
            {
                tempchb.Visibility = Visibility.Collapsed;
            }
            //如果有两个设置值则认为*到*模式
            if (tempcd.ToValue == null)
            {
                tempTextBlock.Text = tempcd.ValueCaption;
            }
            else
            {
                tempTextBlock.Text = tempcd.ValueCaption + " " + ControlStrings.SearchBox_WordTo + " " + tempcd.ToValueCaption;
            }

            //处理输入grid
            if (tempcd.AllowsModify == true)
            {
                inputGrid.Visibility = Visibility.Visible;
                tempTextBlock.Visibility = Visibility.Collapsed;
                DispalyInputGrid();
            }
            else
            {
                inputGrid.Visibility = Visibility.Collapsed;
                tempTextBlock.Visibility = Visibility.Visible;
            }
        }

        #endregion

        #region 方法

        private void SetSelected()
        {
            SearchBox tempsb = (SearchBox)this.Tag;
            List<SearchItem> tempsis = new List<SearchItem>();
            List<int> temprsis = new List<int>();
            tempsis.Add(this);
            temprsis.Add((int)tempchb.Tag);
            ListBox templb = (ListBox)tempTextBlock.Tag;
            tempsb.ConditionSelected(templb, new SelectionChangedEventArgs(temprsis, tempsis));
        }

        private void DispalyInputGrid()
        {
            SearchCondition tempcd = (SearchCondition)this.DataContext;

            //显示前缀后缀
            inputTextBlockFV.Visibility = Visibility.Collapsed;
            inputTextBlockFTV.Visibility = Visibility.Collapsed;
            inputTextBlockRV.Visibility = Visibility.Collapsed;
            inputTextBlockRTV.Visibility = Visibility.Collapsed;
            if (tempcd.ValuePrefixes != null)
            {
                inputTextBlockFV.Text = tempcd.ValuePrefixes;
                inputTextBlockFV.Visibility = Visibility.Visible;
            }
            else
            {
                tempcd.ValuePrefixes = "";
            }
            if (tempcd.ValueSuffixes != null)
            {
                inputTextBlockRV.Text = tempcd.ValueSuffixes;
                inputTextBlockRV.Visibility = Visibility.Visible;
            }
            else
            {
                tempcd.ValueSuffixes = "";
            }
            if (tempcd.ToValuePrefixes != null)
            {
                inputTextBlockFTV.Text = tempcd.ToValuePrefixes;
                inputTextBlockFTV.Visibility = Visibility.Visible;
            }
            else
            {
                tempcd.ToValuePrefixes = "";
            }
            if (tempcd.ToValueSuffixes != null)
            {
                inputTextBlockRTV.Text = tempcd.ToValueSuffixes;
                inputTextBlockRTV.Visibility = Visibility.Visible;
            }
            else
            {
                tempcd.ToValueSuffixes = "";
            }

            if (tempcd.Types == typeof(DateTime))
            {
                inputTextBoxV.Visibility = Visibility.Collapsed;
                inputTextBoxTV.Visibility = Visibility.Collapsed;
                //判断有没有第2值
                if (tempcd.ToValue == null)
                {
                    inputDateTV.Visibility = Visibility.Collapsed;
                    //输入时改变相应条件和显示项目的值
                    inputDateV.SelectedDateChanged += (s, e) =>
                    {
                        SearchCondition tsc = (SearchCondition)((DatePicker)s).Tag;
                        Grid tg = (Grid)(((DatePicker)s).Parent);
                        tg = (Grid)tg.Parent;
                        tsc.Value = ((DatePicker)s).SelectedDate;
                        tsc.ValueCaption = ((DatePicker)s).Text;
                        ((TextBlock)tg.FindName("tempTextBlock")).Text = tsc.ValueCaption;
                        if (_inputDateVIsInitialized)
                        {
                            SetSelected();
                        }
                        _inputDateVIsInitialized = true;
                    };

                }
                else
                {
                    //输入时改变相应条件和显示项目的值
                    inputDateV.SelectedDateChanged += (s, e) =>
                    {
                        SearchCondition tsc = (SearchCondition)((DatePicker)s).Tag;
                        Grid tg = (Grid)(((DatePicker)s).Parent);
                        tg = (Grid)tg.Parent;
                        tsc.Value = ((DatePicker)s).SelectedDate;
                        tsc.ValueCaption = ((DatePicker)s).Text;
                        ((TextBlock)tg.FindName("tempTextBlock")).Text = tsc.ValueCaption + " " + ControlStrings.SearchBox_WordTo + " " + tsc.ToValueCaption;
                        if (_inputDateVIsInitialized)
                        {
                            SetSelected();
                        }
                        _inputDateVIsInitialized = true;
                    };

                    //输入时改变相应条件和显示项目的值
                    inputDateTV.SelectedDateChanged += (s, e) =>
                    {
                        SearchCondition tsc = (SearchCondition)((DatePicker)s).Tag;
                        Grid tg = (Grid)(((DatePicker)s).Parent);
                        tg = (Grid)tg.Parent;
                        tsc.ToValue = ((DatePicker)s).SelectedDate;
                        tsc.ToValueCaption = ((DatePicker)s).Text;
                        ((TextBlock)tg.FindName("tempTextBlock")).Text = tsc.ValueCaption + " " + ControlStrings.SearchBox_WordTo + " " + tsc.ToValueCaption;
                        if (_inputDateTVIsInitialized)
                        {
                            SetSelected();
                        }
                        _inputDateTVIsInitialized = true;
                    };

                }

                inputTextBoxV.Text = ((DateTime)tempcd.Value).ToShortDateString();
                inputDateV.Text = ((DateTime)tempcd.Value).ToShortDateString();
                if (tempcd.ToValue != null)
                {
                    inputTextBoxTV.Text = ((DateTime)tempcd.ToValue).ToShortDateString();
                }
                if (tempcd.ToValue != null)
                {
                    inputDateTV.Text = ((DateTime)tempcd.ToValue).ToShortDateString();
                }
            }
            else
            {
                inputDateV.Visibility = Visibility.Collapsed;
                inputDateTV.Visibility = Visibility.Collapsed;
                //判断有没有第2值
                if (tempcd.ToValue == null)
                {
                    inputTextBlock.Visibility = Visibility.Collapsed;
                    inputTextBoxTV.Visibility = Visibility.Collapsed;
                    inputDateTV.Visibility = Visibility.Collapsed;
                    //输入时改变相应条件和显示项目的值
                    inputTextBoxV.TextChanged += (s, e) =>
                    {
                        SearchCondition tsc = (SearchCondition)((TextBox)s).Tag;
                        Grid tg = (Grid)(((TextBox)s).Parent);
                        tg = (Grid)tg.Parent;
                        if (tempcd.Types == typeof(string))
                        {
                            tsc.Value = ((TextBox)s).Text;
                            tsc.ValueCaption = ((TextBox)s).Text;
                        }
                        else
                        {
                            double tempdub = 0;
                            if (double.TryParse(((TextBox)s).Text, out tempdub))
                            {
                                tsc.Value = tempdub;
                            }
                            tsc.ValueCaption = ((TextBox)s).Text;
                        }
                        ((TextBlock)tg.FindName("tempTextBlock")).Text = tsc.ValueCaption;
                    };

                }
                else
                {
                    //输入时改变相应条件和显示项目的值
                    inputTextBoxV.TextChanged += (s, e) =>
                    {
                        SearchCondition tsc = (SearchCondition)((TextBox)s).Tag;
                        Grid tg = (Grid)(((TextBox)s).Parent);
                        tg = (Grid)tg.Parent;
                        if (tempcd.Types == typeof(string))
                        {
                            tsc.Value = ((TextBox)s).Text;
                            tsc.ValueCaption = ((TextBox)s).Text;
                        }
                        else
                        {
                            double tempdub = 0;
                            if (double.TryParse(((TextBox)s).Text, out tempdub))
                            {
                                tsc.Value = tempdub;
                            }
                            tsc.ValueCaption = ((TextBox)s).Text;
                        }
                        ((TextBlock)tg.FindName("tempTextBlock")).Text = tsc.ValueCaption + " " + ControlStrings.SearchBox_WordTo + " " + tsc.ToValueCaption;
                    };

                    //输入时改变相应条件和显示项目的值
                    inputTextBoxTV.TextChanged += (s, e) =>
                    {
                        SearchCondition tsc = (SearchCondition)((TextBox)s).Tag;
                        Grid tg = (Grid)(((TextBox)s).Parent);
                        tg = (Grid)tg.Parent;
                        if (tempcd.Types == typeof(string))
                        {
                            tsc.ToValue = ((TextBox)s).Text;
                            tsc.ToValueCaption = ((TextBox)s).Text;
                        }
                        else
                        {
                            double tempdub = 0;
                            if (double.TryParse(((TextBox)s).Text, out tempdub))
                            {
                                tsc.ToValue = tempdub;
                            }
                            tsc.ToValueCaption = ((TextBox)s).Text;
                        }
                        ((TextBlock)tg.FindName("tempTextBlock")).Text = tsc.ValueCaption + " " + ControlStrings.SearchBox_WordTo + " " + tsc.ToValueCaption;
                    };

                }
                inputTextBoxV.Text = tempcd.Value.ToString();
                inputDateV.Text = tempcd.Value.ToString();
                if (tempcd.ToValue != null)
                {
                    inputTextBoxTV.Text = tempcd.ToValue.ToString();
                }
                if (tempcd.ToValue != null)
                {
                    inputDateTV.Text = tempcd.ToValue.ToString();
                }
            }

        }



        #endregion

    }
}