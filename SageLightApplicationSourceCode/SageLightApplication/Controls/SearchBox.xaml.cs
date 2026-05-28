using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SageLightApplication.Assets.Resources;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace SageLightApplication.Controls
{
    public partial class SearchBox : UserControl
    {
        #region 事件

        public delegate void SearchConditionsSelectionChanged(object sender, SearchConditionsEventArgs e);
        public event SearchConditionsSelectionChanged SelectionChanged;

        #endregion

        #region 注册Conditions依赖属性
        public List<SearchConditions> Conditions
        {
            get { return (List<SearchConditions>)GetValue(ConditionsProperty); }
            set { SetValue(ConditionsProperty, value); }
        }

        public static readonly DependencyProperty ConditionsProperty = DependencyProperty.Register(
            "Conditions", typeof(List<SearchConditions>), typeof(SearchBox), new PropertyMetadata(null, new PropertyChangedCallback(ConditionsChanged)));

        private static void ConditionsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            SearchBox fb = (sender as SearchBox);
            if (fb != null)
            {
                fb._scs = (List<SearchConditions>)e.NewValue;
                fb.AddItemToAccordion(fb._scs);
            }
        }
        #endregion

        private List<SearchConditions> _scs = new List<SearchConditions>();
        private Style _checkBoxStyle;
        private int _fontZoomSize = 1;

        public SearchBox()
        {
            InitializeComponent();

            if (Application.Current.Resources.Contains("SearchBoxCheckBoxStyle"))
            {
                _checkBoxStyle = (Style)Application.Current.Resources["SearchBoxCheckBoxStyle"];
            }

            SelectedListBox.Style = ModelListBoxStyle;

            SelectedListBox.FontSize = this.FontSize;

        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {

        }

        /// <summary>
        /// 删除优先级空位
        /// </summary>
        public void DelPriorityEmpty()
        {
            int nscsPriority = 0;
            int nscPriority = 0;
            int lscsPriority = 0;
            int lscPriority = 0;
            List<SearchConditions> tempobscs = _scs.OrderByDescending(c => c.Priority).ToList();
            List<SearchCondition> tempobsc;

            nscsPriority = _scs.Count - 1;
            if (nscsPriority >= 0)
            {
                lscsPriority = tempobscs[0].Priority + 1;
                nscsPriority++;
                foreach (SearchConditions tempscs in tempobscs)
                {
                    if (tempscs.Priority != lscsPriority)
                    {
                        nscsPriority--;
                    }
                    lscsPriority = tempscs.Priority;
                    tempscs.Priority = nscsPriority;
                    //重排条件优先级
                    nscPriority = tempscs.Conditions.Count - 1;
                    lscPriority = tempscs.Conditions[0].Priority + 1;
                    nscPriority++;
                    tempobsc = tempscs.Conditions.OrderByDescending(c => c.Priority).ToList();
                    foreach (SearchCondition tempsc in tempobsc)
                    {
                        if (tempsc.Priority != lscPriority)
                        {
                            nscPriority--;
                        }
                        lscPriority = tempsc.Priority;
                        tempsc.Priority = nscPriority;
                    }
                    //foreach (SearchCondition tempsc in tempobsc)
                    //{
                    //    tempsc.Priority = tempsc.Priority - nscPriority;
                    //}

                }
                //foreach (SearchConditions tempscs in tempobscs)
                //{
                //    tempscs.Priority = tempscs.Priority - nscsPriority;
                //}

            }
        }

        public void RefreshAccordion()
        {
            AddItemToAccordion(_scs);
        }

        private void AddItemToAccordion(List<SearchConditions> conditions)
        {
            StackPanel tempsp;
            ListBox tempListBox;
            TextBlock headerBlock;
            StackPanel headerStackPanel;
            Rectangle headerRectangle;
            //ScrollViewer tempScrollV;
            int conditionsIndex = 0;
            ConditionsStackPanel.Children.Clear();
            SelectedListBox.Items.Clear();

            if (conditions != null)
            {
                DelPriorityEmpty();
                foreach (SearchConditions tempcds in conditions)
                {
                    //根据大分类建立
                    headerBlock = new TextBlock();
                    tempsp = new StackPanel();
                    headerBlock.Text = tempcds.Title;
                    headerBlock.FontSize = this.FontSize + 4;
                    headerBlock.Foreground =(Brush)Application.Current.Resources["TextLightBlueBrush"];
                    headerStackPanel = new StackPanel();
                    headerStackPanel.Margin = new Thickness(0, 6, 0, 0);
                    headerStackPanel.Orientation = Orientation.Vertical;
                    headerStackPanel.Background = new SolidColorBrush(Color.FromArgb(255, 255, 255, 255));
                    headerRectangle = new Rectangle();
                    headerRectangle.Fill = (Brush)Application.Current.Resources["TextLightBlueBrush"];
                    headerRectangle.Height = 1;
                    headerRectangle.Margin = new Thickness(0, 5, 0, 5);
                    headerStackPanel.Children.Add(headerBlock);
                    headerStackPanel.Children.Add(headerRectangle);
                    tempsp.VerticalAlignment = VerticalAlignment.Top;
                    tempsp.Children.Add(headerStackPanel);
                    ConditionsStackPanel.Children.Add(tempsp);

                    ///建立listbox准备存放查询条件
                    tempListBox = new ListBox();
                    tempListBox.Margin = new Thickness(10, 0, 0, 0);
                    tempsp.Children.Add(tempListBox);
  
                    tempListBox.SelectionChanged += new SelectionChangedEventHandler(ConditionSelected);
                    //记录隶属于哪个分类
                    tempListBox.Tag = conditionsIndex;
                    //设置listbox样式
                    tempListBox.Style = ModelListBoxStyle;
                    //逐一添加查询条件
                    if (tempcds.Conditions.Count >= 4)
                    {

                        AddItemToListBox(tempcds, tempListBox, tempcds.Conditions.Count - 4);
                    }
                    else
                    {
                        AddItemToListBox(tempcds, tempListBox, -1);
                    }

                    conditionsIndex++;
                   
                }
            }
        }

        private void AddItemToListBox(SearchConditions conditions, ListBox listBox, int displayPriority)
        {
            SearchItem tempsi;
            SearchCondition tempsc;
            Grid tempGrid;
            bool withHide = false;
            int conditionsIndex = 0;
            bool isMultiple = false;
            List<int> Selected = new List<int>();
            
            if (listBox.Items.Count >= 1)
            {

                foreach (SearchItem temp in listBox.Items)
                {
                    Grid tempgrid = (Grid)temp.FindName("RootGrid");
                    CheckBox tempchk = (CheckBox)tempgrid.FindName("tempchb");
                    if (tempchk.Visibility == Visibility.Visible)
                    {
                        isMultiple = true; 
                    }

                    if (tempchk.IsChecked == true)
                    {
                        Selected.Add((int)tempgrid.Tag);
                    }
                }
            }
            listBox.Items.Clear();
            
            #region //添加“不限”选项
            //将建立好的条件加入listbox
            tempsc = new SearchCondition();
            tempsc.Value = ControlStrings.SearchBox_NoRestrictions;
            tempsi = new SearchItem(tempsc);
            tempGrid = (Grid)tempsi.FindName("RootGrid");
            tempGrid.Tag = -2;
            listBox.Items.Add(tempsi);
            #endregion

            foreach (SearchCondition tempcd in conditions.Conditions)
            {
                if (tempcd.Priority < displayPriority && displayPriority != -1)
                {
                    withHide = true;
                }
                else
                {
                    tempsi = new SearchItem(tempcd);

                    tempGrid = (Grid)tempsi.FindName("RootGrid");
                    tempGrid.Tag = conditionsIndex;

                    tempsi.IsMultiple = isMultiple;
                    if (Selected.Contains(conditionsIndex))
                    {
                        SelectConditionItem((Grid)tempsi.FindName("RootGrid"), true);
                    }
                    //将建立好的条件加入listbox
                    listBox.Items.Add(tempsi);
                    if (tempcd.IsSelected)
                    {
                        listBox.SelectedItem = tempsi;
                    }
                    ((CheckBox)tempGrid.FindName("tempchb")).Tag = listBox.Items.Count - 1;
                    ((TextBlock)tempGrid.FindName("tempTextBlock")).Tag = listBox;
                    tempsi.Tag = this;
                }
                conditionsIndex++;
            }

            #region //添加"更多选项"和"多选"选项
            //如果有被隐藏了的选项则添加“更多选项”
            tempsc = new SearchCondition();
           
            if (withHide == true)
            {
                tempsc.Value = ControlStrings.SearchBox_MoreOptions;
            }
            else
            {
                tempsc.Value = ControlStrings.SearchBox_HideOption;
            }
            //将建立好的条件加入listbox
            if ((!(withHide == false && displayPriority > 0)) && conditions.Conditions.Count >= 5)
            {
                //listBox.Items.Add(tempGrid);
                tempsi = new SearchItem(tempsc);
                tempGrid = (Grid)tempsi.FindName("RootGrid");
                tempGrid.Tag = -1;
                listBox.Items.Add(tempsi);
            }

            //如果分类可多选则添加“多选”
            if (conditions.CanSelectMultipleItems == true && conditions.Conditions.Count > 1)
            {
                tempsc = new SearchCondition();
                if (isMultiple)
                {
                    tempsc.Value = ControlStrings.SearchBox_SelectSingleItems;
                }
                else
                {
                    tempsc.Value = ControlStrings.SearchBox_SelectMultipleItems;
                }
                //将建立好的条件加入listbox
                tempsi = new SearchItem(tempsc);
                tempGrid = (Grid)tempsi.FindName("RootGrid");
                tempGrid.Tag = -1;
                listBox.Items.Add(tempsi);
            }
            #endregion

            //更新视图
            //if (((StackPanel)listBox.Parent).IsSelected == true)
            //{
            //    ((StackPanel)listBox.Parent).SizeChanged += new SizeChangedEventHandler(SearchBox_SizeChanged);
            //    ((StackPanel)listBox.Parent).IsSelected = false;
            //}
        }

        public void ConditionSelected(object sender, SelectionChangedEventArgs e)
        {
            ListBox tempListBox = (ListBox)sender;
            int tempListBoxSelectedIndex = tempListBox.SelectedIndex;
            bool tempbool = false;

            if (tempListBox.SelectedIndex != -1)
            {
                tempbool = true;
            }

            if (e.RemovedItems.Count ==1)
            {
                if (e.RemovedItems[0].GetType() == typeof(int))
                {
                    tempListBoxSelectedIndex = (int)e.RemovedItems[0];
                    tempbool = true;
                }
            }

            if (tempbool)
            {
                SearchItem selectedSearchItem = (SearchItem)e.AddedItems[0];
                Grid SelectedGrid = (Grid)selectedSearchItem.FindName("RootGrid");
                int conditionsIndex = (int)tempListBox.Tag;

                #region  //判断是否点中“更多选项”如果是则显示全部选项，否则进行相应处理
                if ((int)SelectedGrid.Tag == -1)
                {
                    if (((TextBlock)SelectedGrid.FindName("tempTextBlock")).Text == ControlStrings.SearchBox_MoreOptions)
                    {
                        AddItemToListBox(_scs[conditionsIndex], tempListBox, -1);
                    }
                    else if (((TextBlock)SelectedGrid.FindName("tempTextBlock")).Text == ControlStrings.SearchBox_HideOption)
                    {
                        AddItemToListBox(_scs[conditionsIndex], tempListBox,_scs[conditionsIndex].Conditions.Count - 4);
                    }
                    else if(((TextBlock)SelectedGrid.FindName("tempTextBlock")).Text == ControlStrings.SearchBox_SelectMultipleItems)
                    {
                        DisplayMultipleItems(tempListBox, true);
                        ((TextBlock)SelectedGrid.FindName("tempTextBlock")).Text = ControlStrings.SearchBox_SelectSingleItems;
                    }
                    else if (((TextBlock)SelectedGrid.FindName("tempTextBlock")).Text == ControlStrings.SearchBox_SelectSingleItems)
                    {
                        DisplayMultipleItems(tempListBox, false);
                        ((TextBlock)SelectedGrid.FindName("tempTextBlock")).Text = ControlStrings.SearchBox_SelectMultipleItems;
                    }
                }
                #endregion

                else
                {
                    #region 处理选择项
                    int index = 0;
                    //判断是否为多选模式
                    if (((CheckBox)SelectedGrid.FindName("tempchb")).Visibility == Visibility.Visible)
                    {
                        //判断是否选中不限
                        if ((int)SelectedGrid.Tag == -2)
                        {
                            index = 0;
                            foreach (SearchItem temp in tempListBox.Items)
                            {
                                Grid tempGrid = (Grid)temp.FindName("RootGrid");
                                //找到选中的项，标记出来，其他项复位
                                if (index == tempListBoxSelectedIndex)
                                {
                                    SelectConditionItem(tempGrid, true);
                                }
                                else
                                {
                                    SelectConditionItem(tempGrid, false);
                                }
                                index++;
                            }
                        }
                        else
                        {
                            SearchItem tsi = (SearchItem)tempListBox.Items[0];
                            Grid tgrid = (Grid)tsi.FindName("RootGrid");
                            SelectConditionItem(tgrid, false);
                            if (((CheckBox)SelectedGrid.FindName("tempchb")).IsChecked == true)
                            {
                                SelectConditionItem(SelectedGrid, false);
                            }
                            else
                            {
                                SelectConditionItem(SelectedGrid, true);
                            }
                        }
                    }

                    else
                    {
                        index = 0;
                        foreach (SearchItem temp in tempListBox.Items)
                        {
                            Grid tempGrid = (Grid)temp.FindName("RootGrid");
                            //找到选中的项，标记出来，其他项复位
                            if (index == tempListBoxSelectedIndex)
                            {
                                SelectConditionItem(tempGrid, true);
                            }
                            else
                            {
                                SelectConditionItem(tempGrid, false);
                            }
                            index++;
                        }
                    }
                    #endregion

                    //触发选择改变事件
                    SelectedNotify();
                }

            }
            tempListBox.SelectedIndex = -1;
        }

        //处理多选
        private void DisplayMultipleItems(ListBox listBox, bool multiple)
        {
            bool firstSelectedItem = true;
            foreach (SearchItem tempsi in listBox.Items)
            {
                Grid tempGrid = (Grid)tempsi.FindName("RootGrid");
                if ((int)tempGrid.Tag >= 0)
                {
                    if (multiple)
                    {
                        //开启多选
                        ((CheckBox)tempGrid.FindName("tempchb")).Visibility = Visibility.Visible;
                    }
                    else
                    {
                        //关闭多选，保留一个选中项
                        if (((CheckBox)tempGrid.FindName("tempchb")).IsChecked==true)
                        {
                            if (firstSelectedItem)
                            {
                                firstSelectedItem = false;
                            }
                            else
                            {
                                SelectConditionItem(tempGrid, false);
                            }

                        }
                        ((CheckBox)tempGrid.FindName("tempchb")).Visibility = Visibility.Collapsed;
                    }
                }
            }
            listBox.SelectedIndex = -1;
        }

        //处理选中
        private void SelectConditionItem(Grid item, bool isSelected)
        {
            Brush allBrush = null;
            double allFontSize = 0;
            FontWeight allFontWeight = new FontWeight();

            if (isSelected == true)
            {
                allFontWeight = FontWeights.ExtraBlack;
                allBrush = (Brush)Application.Current.Resources["TextLightBlueBrush"];
                allFontSize = this.FontSize * _fontZoomSize;;
            }
            else
            {
                allFontWeight = FontWeights.Normal;
                allBrush = new SolidColorBrush(Color.FromArgb(255, 0, 0, 0));
                allFontSize = this.FontSize;
            }

            TextBlock tempBlock = (TextBlock)item.FindName("tempTextBlock");
            tempBlock.FontWeight = allFontWeight;
            tempBlock.Foreground = allBrush;
            tempBlock.FontSize = allFontSize;
            ((CheckBox)item.FindName("tempchb")).IsChecked = isSelected;

            //如有输入功能特殊处理
            if (item.Children.Count > 2)
            {
                Grid inputGrid = (Grid)item.FindName("inputGrid");
                TextBox inputTextBoxV = (TextBox)inputGrid.FindName("inputTextBoxV");
                TextBox inputTextBoxTV = (TextBox)inputGrid.FindName("inputTextBoxTV");
                TextBlock inputTextBlock = (TextBlock)inputGrid.FindName("inputTextBlock");
                DatePicker inputDateV = (DatePicker)inputGrid.FindName("inputDateV");
                DatePicker inputDateTV = (DatePicker)inputGrid.FindName("inputDateTV");
                TextBlock inputTextBlockFV = (TextBlock)inputGrid.FindName("inputTextBlockFV");
                TextBlock inputTextBlockFTV = (TextBlock)inputGrid.FindName("inputTextBlockFTV");
                TextBlock inputTextBlockRV = (TextBlock)inputGrid.FindName("inputTextBlockRV");
                TextBlock inputTextBlockRTV = (TextBlock)inputGrid.FindName("inputTextBlockRTV");
                inputTextBoxV.FontWeight = allFontWeight;
                inputTextBoxV.Foreground = allBrush;
                inputTextBoxV.FontSize = allFontSize;
                inputTextBlock.FontWeight = allFontWeight;
                inputTextBlock.Foreground = allBrush;
                inputTextBlock.FontSize = allFontSize;
                inputTextBoxTV.FontWeight = allFontWeight;
                inputTextBoxTV.Foreground = allBrush;
                inputTextBoxTV.FontSize = allFontSize;
                inputDateV.FontWeight = allFontWeight;
                inputDateV.Foreground = allBrush;
                inputDateV.FontSize = allFontSize;
                inputDateTV.FontWeight = allFontWeight;
                inputDateTV.Foreground = allBrush;
                inputDateTV.FontSize = allFontSize;
                inputTextBlockFV.FontWeight = allFontWeight;
                inputTextBlockFV.Foreground = allBrush;
                inputTextBlockFV.FontSize = allFontSize;
                inputTextBlockFTV.FontWeight = allFontWeight;
                inputTextBlockFTV.Foreground = allBrush;
                inputTextBlockFTV.FontSize = allFontSize;
                inputTextBlockRV.FontWeight = allFontWeight;
                inputTextBlockRV.Foreground = allBrush;
                inputTextBlockRV.FontSize = allFontSize;
                inputTextBlockRTV.FontWeight = allFontWeight;
                inputTextBlockRTV.Foreground = allBrush;
                inputTextBlockRTV.FontSize = allFontSize;
            }
        }

        /// <summary>
        /// 触发选择改变事件
        /// </summary>
        private void SelectedNotify()
        {
            List<SearchConditions> tempscs;
            tempscs = PutSelectedResult();
            if (SelectionChanged != null)
            {
                SelectionChanged(null, new SearchConditionsEventArgs(tempscs));
            }
        }

        //输出选择结果
        private List<SearchConditions> PutSelectedResult()
        {
            List<SearchConditions> result = new List<SearchConditions>();
            SearchConditions tempConditions;
            List<SearchCondition> conditions ;
            bool firstAdd = false;
            SelectedListBox.Items.Clear();
            //添加分类
            int itemIndex = -1;
            int gridIndex = -1;
            foreach (StackPanel tempItem in ConditionsStackPanel.Children)
            {
                itemIndex++;
                //添加条件
                gridIndex = -1;
                conditions = new List<SearchCondition>();
                firstAdd = true;
                foreach (SearchItem temp in ((ListBox)tempItem.Children[1]).Items)
                {
                    Grid tempGrid = (Grid)temp.FindName("RootGrid");
                    gridIndex++;
                    //条件被选中则添加
                    if (((CheckBox)tempGrid.FindName("tempchb")).IsChecked == true)
                    {
                        //过滤特有标识选项
                        if ((int)tempGrid.Tag >= 0)
                        {
                            conditions.Add(_scs[itemIndex].Conditions[(int)tempGrid.Tag]);
                            //向结果列表添加项
                            if (firstAdd)
                            {
                                firstAdd = false;
                                AddSelectedResult(_scs[itemIndex].Conditions[(int)tempGrid.Tag], _scs[itemIndex].Title, temp);
                            }
                            else 
                            {
                                AddSelectedResult(_scs[itemIndex].Conditions[(int)tempGrid.Tag], null, temp);
                            }
                        }
                        else
                        {
                            //如果选中不限，则不添加任何条件
                            if ((int)tempGrid.Tag == -2)
                            {
                                break;
                            }
                        }
                    }
                }

                //如果有条件被选中则添加分类
                if (conditions.Count >= 1)
                {
                    tempConditions = new SearchConditions();
                    tempConditions.CanSelectMultipleItems = _scs[itemIndex].CanSelectMultipleItems;
                    tempConditions.Name = _scs[itemIndex].Name;
                    tempConditions.Title = _scs[itemIndex].Title;
                    tempConditions.Conditions = conditions;
                    result.Add(tempConditions);
                }
            }

            //决定是否显示SelectedListBox
            if (SelectedListBox.Items.Count == 0)
            {
                SelectedListBox.Visibility = Visibility.Collapsed;
            }
            else
            {
                if (SelectedListBox.Visibility == Visibility.Collapsed)
                {
                    SelectedListBox.Visibility = Visibility.Visible;
                }
            }

            if (result.Count >= 1)
            {
                return result;
            }
            else
            {
                return null;
            }
        }

        private void AddSelectedResult(SearchCondition searchCondition, string ConditionsTitle,SearchItem selectedGrid)
        {
            CheckBox tempchb = new CheckBox();
            tempchb.Style = _checkBoxStyle;
            TextBlock tempTextBlock = new TextBlock();
            Grid tempGrid = new Grid();
            tempchb.FontSize = this.FontSize;
            tempchb.Margin = new Thickness(10, 0, 10, 0);
            tempchb.IsEnabled = false;
            tempchb.Visibility = Visibility.Collapsed;
            //如果有两个设置值则认为*到*模式
            if (searchCondition.ToValue == null)
            {
                tempTextBlock.Text = searchCondition.ValueCaption;
            }
            else
            {
                tempTextBlock.Text = searchCondition.ValueCaption + " " + ControlStrings.SearchBox_WordTo + " " + searchCondition.ToValueCaption;
            }
            if (ConditionsTitle != null)
            {
                if (ConditionsTitle.Equals(tempTextBlock.Text))
                {
                    tempTextBlock.Text = tempTextBlock.Text + " x";
                }
                else
                {
                    tempTextBlock.Text = ConditionsTitle + " : " + tempTextBlock.Text + " x";
                }
            }
            else
            {
                tempTextBlock.Text = tempTextBlock.Text + " x";
            }
            tempTextBlock.FontSize = this.FontSize;
            tempTextBlock.Margin = new Thickness(10, 0, 10, 0);

            tempGrid.Children.Add(tempchb);
            tempGrid.Children.Add(tempTextBlock);
            //将原本选中项记录在tag里以便删除
            tempGrid.Tag = selectedGrid;

            //将建立好的条件加入listbox
            SelectedListBox.Items.Add(tempGrid);

        }

        //结果列表选择改变
        private void SelectedListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ListBox tempListBox = (ListBox)sender;

            if (tempListBox.SelectedIndex != -1)
            {
                Grid SelectedGrid =(Grid)e.AddedItems[0];
                SelectConditionItem((Grid)((SearchItem)SelectedGrid.Tag).FindName("RootGrid"), false);
                SelectedNotify();
            }
        }

    }

    /// <summary>
    /// 搜索BOX选择改变事件
    /// </summary>
    public class SearchConditionsEventArgs : EventArgs
    {
        private List<SearchConditions> _searchConditions;

        public List<SearchConditions> SearchConditions
        {
            get { return _searchConditions; }
            set { _searchConditions = value; }
        }

        public SearchConditionsEventArgs(List<SearchConditions> searchConditions)
        {
            SearchConditions = searchConditions;
        }
    }

    #region 搜索条件分类类型
    /// <summary>
    /// 搜索条件分类类型
    /// </summary>
    public class SearchConditions
    {
        private string _name;
        /// <summary>
        /// 名称
        /// </summary>
        public string Name
        {
            get { return _name; }
            set { _name = value; }
        }

        private string _title;
        /// <summary>
        /// 显示标题
        /// </summary>
        public string Title
        {
            get { return _title; }
            set { _title = value; }
        }

        private int _priority;
        /// <summary>
        /// 优先级
        /// </summary>
        public int Priority
        {
            get { return _priority; }
            set { _priority = value; }
        }

        private bool _canSelectMultipleItems;
        /// <summary>
        /// 是否允许多选
        /// </summary>
        public bool CanSelectMultipleItems
        {
            get { return _canSelectMultipleItems; }
            set { _canSelectMultipleItems = value; }
        }

        private List<SearchCondition> _conditions;
        /// <summary>
        /// 条件集合
        /// </summary>
        public List<SearchCondition> Conditions
        {
            get { return _conditions; }
            set { _conditions = value; }
        }
        public SearchConditions()
        {
            _priority = 0;
            _conditions = new List<SearchCondition>();
            _canSelectMultipleItems = false;
        }
    }

    public class SearchCondition
    {
        //private string _name;

        //public string Name
        //{
        //    get { return _name; }
        //    set { _name = value; }
        //}
        private bool _isSelected = false;
        /// <summary>
        /// 默认是否选中
        /// </summary>
        public bool IsSelected
        {
            get { return _isSelected; }
            set { _isSelected = value; }
        }
        private Type _types;
        /// <summary>
        /// 数据类型
        /// </summary>
        public Type Types
        {
            get { return _types; }
            set { _types = value; }
        }

        private bool _allowsModify;
        /// <summary>
        /// 是否允许修改
        /// </summary>
        public bool AllowsModify
        {
            get { return _allowsModify; }
            set { _allowsModify = value; }
        }

        private bool _includValue;
        /// <summary>
        /// 是否包含此值
        /// </summary>
        public bool IncludValue
        {
            get { return _includValue; }
            set { _includValue = value; }
        }

        private object _value;
        /// <summary>
        /// 值
        /// </summary>
        public object Value
        {
            get { return _value; }
            set 
            { 
                _value = value;
                if (value != null)
                {
                    _types = value.GetType();
                }
            }
        }

        private string _valuePrefixes;
        /// <summary>
        /// 描述前缀
        /// </summary>
        public string ValuePrefixes
        {
            get { return _valuePrefixes; }
            set { _valuePrefixes = value; }
        }

        private string _valueSuffixes;
        /// <summary>
        /// 描述后缀
        /// </summary>
        public string ValueSuffixes
        {
            get { return _valueSuffixes; }
            set { _valueSuffixes = value; }
        }

        private string _valueCaption;
        /// <summary>
        /// 值的显示标签
        /// </summary>
        public string ValueCaption
        {
            get 
            {
                if (_valueCaption == null)
                {
                    if (_value == null)
                    {
                        return "";
                    }
                    else
                    {
                        ValueCaption=_value.ToString();
                        return _valueCaption;
                    }
                }
                else
                {
                    return _valueCaption;
                }
            }
            set 
            {
                if (_valuePrefixes != null)
                {
                    _valueCaption = _valuePrefixes + value; 
                }
                else
                {
                    _valueCaption = value;
                }
                if (_valueSuffixes != null)
                {
                    _valueCaption = _valueCaption + _valueSuffixes;
                }
            }
        }

        private bool _includToValue;
        /// <summary>
        /// 是否包含到此值
        /// </summary>
        public bool IncludToValue
        {
            get { return _includToValue; }
            set { _includToValue = value; }
        }

        private object _toValue;
        /// <summary>
        /// 到此值
        /// </summary>
        public object ToValue
        {
            get { return _toValue; }
            set { _toValue = value; }
        }
        private string _toValuePrefixes;
        /// <summary>
        /// 描述前缀
        /// </summary>
        public string ToValuePrefixes
        {
            get { return _toValuePrefixes; }
            set { _toValuePrefixes = value; }
        }

        private string _toValueSuffixes;
        /// <summary>
        /// 描述后缀
        /// </summary>
        public string ToValueSuffixes
        {
            get { return _toValueSuffixes; }
            set { _toValueSuffixes = value; }
        }

        private string _toValueCaption;
        /// <summary>
        /// 到此值的标签
        /// </summary>
        public string ToValueCaption
        {
            get 
            {
                if (_toValueCaption == null)
                {
                    if (_toValue == null)
                    {
                        return "";
                    }
                    else
                    {
                        ToValueCaption = _toValue.ToString();
                        return _toValueCaption;
                    }
                }
                else
                {
                    return _toValueCaption;
                }
            }
            set 
            {
                if (_toValuePrefixes != null)
                {
                    _toValueCaption = _toValuePrefixes + value;
                }
                else
                {
                    _toValueCaption = value;
                }
                if (_toValueSuffixes != null)
                {
                    _toValueCaption = _toValueCaption + _toValueSuffixes;
                }
            }
        }

        private int _priority;
        /// <summary>
        /// 优先级
        /// </summary>
        public int Priority
        {
            get { return _priority; }
            set { _priority = value; }
        }

        public SearchCondition()
        {
            _value = "";
            _priority = 0;
            _valueCaption = null;
            _toValueCaption = null;
            _includValue = true;
            _includToValue = true;
            _allowsModify = false;
            _valuePrefixes=null;
            _valueSuffixes=null;
            _toValuePrefixes = null;
            _toValueSuffixes = null;
        }
    }
    #endregion
}
