using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Controls.Primitives;
using System.Collections.ObjectModel;

namespace SageLightApplication.Controls.Data
{
    public delegate void SGPagerIndexChanged(object sender, EventArgs e);
    public delegate void SGSearchClicked(object sender, MouseButtonEventArgs e);
    public class SGComboBox : ComboBox, INotifyPropertyChanged
    {
        #region 公布属性
        private Color _theme;
        /// <summary>
        /// 主题颜色
        /// </summary>
        public Color Theme
        {
            get
            {
                return _theme;
            }
            set
            {
                if (value != null)
                {
                    ColorStr = value.ToString();
                }
                _theme = value;
            }
        }
        private string ColorStr = "#FF1285C3";
        private bool _isItemsPager = true;
        /// <summary>
        /// 选项是否分页
        /// </summary>
        public bool IsItemsPager
        {
            get { return _isItemsPager; }
            set { _isItemsPager = value; }
        }
        private int _pageSize = 10;
        /// <summary>
        /// 分页大小
        /// </summary>
        public int PageSize
        {
            get { return _pageSize; }
            set { _pageSize = value; }
        }
        private DataPager _comboBoxPager = new DataPager();
        /// <summary>
        /// 分页控件
        /// </summary>
        public DataPager ComboBoxPager
        {
            get { return _comboBoxPager; }
            set { _comboBoxPager = value; }
        }
        private TextBox _comboBoxTextBox = new TextBox();
        /// <summary>
        /// 搜索框
        /// </summary>
        public TextBox ComboBoxTextBox
        {
            get { return _comboBoxTextBox; }
            set { _comboBoxTextBox = value; }
        }
        private ListBox _comboBoxListBox = new ListBox();
        /// <summary>
        /// 内容ListBox
        /// </summary>
        public ListBox ComboBoxListBox
        {
            get { return _comboBoxListBox; }
            set { _comboBoxListBox = value; }
        }
        private Popup _comboBoxPopup;
        /// <summary>
        /// 设置宽度
        /// </summary>
        public Popup ComboBoxPopup
        {
            get { return _comboBoxPopup; }
            set { _comboBoxPopup = value; }
        }
        private double _popupWidth;
        /// <summary>
        /// 显示宽度，当宽度为-1的时候，Popup宽度为150
        /// </summary>
        public double PopupWidth
        {
            get { return _popupWidth; }
            set { _popupWidth = value; }
        }
        private string textValue = string.Empty;
        private double _textCavasHeight = 23;
        /// <summary>
        /// 文本行高度
        /// </summary>
        public double TextCavasHeight
        {
            get
            {
                if (this.ComboBoxTextBox.Visibility == System.Windows.Visibility.Collapsed)
                {
                    return 0;
                }
                return _textCavasHeight;
            }
            set { _textCavasHeight = value; }
        }
        private double _pagerCavasHeight = 30;
        /// <summary>
        /// 分页行高度
        /// </summary>
        public double PagerCavasHeight
        {
            get
            {
                if (this.ComboBoxPager.Visibility == System.Windows.Visibility.Collapsed)
                {
                    return 0;
                }
                return _pagerCavasHeight;
            }
            set { _pagerCavasHeight = value; }
        }
        /// <summary>
        /// 是否显示文本行
        /// </summary>
        public System.Windows.Visibility TextCanvasVisibility
        {
            set
            {
                if (value == System.Windows.Visibility.Collapsed)
                {
                    _TextCanvas.Height = 0;
                }
                else
                {
                    _TextCanvas.Height = TextCavasHeight;
                }
                ComboBoxTextBox.Visibility = value;
            }
        }
        /// <summary>
        /// 是否显示文本行
        /// </summary>
        public System.Windows.Visibility PagerCanvasVisibility
        {
            set
            {
                if (value == System.Windows.Visibility.Collapsed)
                {
                    _DataPagerCanvas.Height = 0;
                }
                else
                {
                    _pagerCavasHeight = PagerCavasHeight;
                }
                ComboBoxPager.Visibility = value;
            }
        }
        private ObservableCollection<object> _SGItemsSource = new ObservableCollection<object>();
        /// <summary>
        /// 选项集合
        /// </summary>
        public ObservableCollection<object> SGItemsSource
        {
            get { return _SGItemsSource; }
            set
            {
                _SGItemsSource = value;
                OnPropertyChanged("SGItemsSource");
            }
        }
        #endregion
        #region 定义属性
        private int PevIndex = 0;
        public const string ElementTextCanvas = "SearchCanvas";
        public const string ElementPagerCanvas = "PagerCanvas";
        internal Canvas _TextCanvas;
        internal Canvas _DataPagerCanvas;
        public PagerDisplayMode PagerDisplayMode = PagerDisplayMode.FirstLastPreviousNextNumeric;
        /// <summary>
        /// 执行的分页委托
        /// </summary>
        public SGPagerIndexChanged SGPagerIndexChanged
        {
            get;
            set;
        }
        /// <summary>
        /// 执行的搜索委托
        /// </summary>
        public SGSearchClicked SGSearchClicked
        {
            get;
            set;
        }
        //public event EventHandler<System.EventArgs> PageIndexChanged;
        //public event MouseButtonEventHandler ImgButtonClicked;
        #endregion
        #region 子控件属性
        private bool isShowLabel = true;
        /// <summary>
        /// 是否显示搜索名称
        /// </summary>
        public bool IsShowLabel
        {
            get { return isShowLabel; }
            set { isShowLabel = value; }
        }
        private string labelNameText = "名称";
        /// <summary>
        /// 搜索名称
        /// </summary>
        public string LabelNameText
        {
            get { return labelNameText; }
            set { labelNameText = value; }
        }
        private string _ButtonContent = "Search";
        /// <summary>
        /// 按钮名称
        /// </summary>
        public string ButtonContent
        {
            get { return _ButtonContent; }
            set { _ButtonContent = value; }
        }

        private string searchPath = "M50,25 C50,38.8071 38.8071,50 25,50 C11.1929,"
            + "50 0,38.8071 0,25 C0,11.1929 11.1929,0 25,0 C38.8071,0 50,11.1929 50,"
            + "25 z M40,25 C40,33.2843 33.2843,40 25,40 C16.7157,40 10,33.2843 10,"
            + "25 C10,16.7157 16.7157,10 25,10 C33.2843,10 40,16.7157 40,25 z M36.6735,"
            + "40.4106 L42.6487,33.6803 L67.3265,55.5894 L61.3512,62.3197 z";
        /// <summary>
        /// 按钮圆形
        /// </summary>
        public string SearchPath
        {
            get { return searchPath; }
            set { searchPath = value; }
        }

        #endregion
        #region 代码实现样式
        //System.Windows.Style btnStyle = new System.Windows.Style();
        //btnStyle.TargetType = typeof(System.Windows.Controls.Control);
        //Setter setterRed = new Setter(System.Windows.Controls.Control.BackgroundProperty, new SolidColorBrush(Colors.Red));
        //btnStyle.Setters.Add(setterRed);this.btnClick.Style = btnStyle;
        #endregion
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            ComboBoxPopup = this.GetTemplateChild("Popup") as Popup;
            if (this.PopupWidth > 0 && !double.IsNaN(this.PopupWidth))
            {
                ComboBoxListBox.Width = this.PopupWidth;
            }
            else
            {
                this.PopupWidth = 150;
            }
            Canvas _TextCanvas = new Canvas();
            _TextCanvas.Height = TextCavasHeight;
            double width1 = this.PopupWidth * (2) / 10;
            double width2 = this.PopupWidth * (6) / 10;
            double width3 = this.PopupWidth * (2) / 10;

            Grid grid = new Grid();
            grid.Margin = new Thickness(2);
            grid.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
            grid.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(width1) });
            grid.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(width2) });
            grid.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(width3) });
            TextBlock tb = new TextBlock() { Text = LabelNameText + "：" };
            tb.SetValue(Grid.RowProperty, 0);
            tb.SetValue(Grid.ColumnProperty, 0);
            grid.Children.Add(tb);
            ComboBoxTextBox.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
            ComboBoxTextBox.Width = width2;
            ComboBoxTextBox.SetBinding(TextBox.TextProperty, new Binding("TextValue"));
            ComboBoxTextBox.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            ComboBoxTextBox.SetValue(Grid.RowProperty, 0);
            ComboBoxTextBox.SetValue(Grid.ColumnProperty, 1);
            grid.Children.Add(ComboBoxTextBox);
            Border Btn = InitButton();
            Btn.SetValue(Grid.RowProperty, 0);
            Btn.SetValue(Grid.ColumnProperty, 2);
            grid.Children.Add(Btn);
            _TextCanvas.Children.Add(grid);
            _TextCanvas.UpdateLayout();
            if (_isItemsPager)
            {
                _DataPagerCanvas = new Canvas();
                _DataPagerCanvas.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
                _DataPagerCanvas.Height = PagerCavasHeight;
                ComboBoxPager.DisplayMode = PagerDisplayMode;
                ComboBoxPager.PageSize = PageSize;
                ComboBoxPager.Margin = new Thickness(2, 0, 0, 0);
                ComboBoxPager.PageIndexChanged += ComboBoxPager_PageIndexChanged;
                _DataPagerCanvas.Children.Add(ComboBoxPager);
            }
            Border topLine = new Border();
            topLine.HorizontalAlignment= System.Windows.HorizontalAlignment.Stretch;
            topLine.BorderThickness = new Thickness(0,0,0,1);
            topLine.Height = 5;
            if (Theme != ToColor("#000000") && Theme != null)
            {
                topLine.BorderBrush = new SolidColorBrush(Theme);
            }
            else
            {
                topLine.BorderBrush = new SolidColorBrush(ToColor(ColorStr));
            }

            StackPanel panel = new StackPanel();
            panel.Orientation = Orientation.Vertical;
            panel.Children.Add(_TextCanvas);
            panel.Children.Add(topLine);
            //ScrollViewer scrollViewer = SetItemsPanel();
            //panel.Children.Add(scrollViewer);
            ComboBoxListBox.SelectionChanged += ComboBoxListBox_SelectionChanged;
            ComboBoxListBox.DisplayMemberPath = this.DisplayMemberPath;
            ComboBoxListBox.SelectedValuePath = this.SelectedValuePath;
            ComboBoxListBox.SelectedValue = this.SelectedValue;
            ComboBoxListBox.BorderThickness = new Thickness(0);
            panel.Children.Add(ComboBoxListBox);
            if (IsItemsPager)
            {
                panel.Children.Add(_DataPagerCanvas);
            }
            Border border = this.GetTemplateChild("PopupBorder") as Border;
            border.Child = panel;
            SGItemsSource.CollectionChanged += SGItemsSource_CollectionChanged;
        }
        void SGItemsSource_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (SGItemsSource.Count > 0)
            {
                ComboBoxListBox.ItemsSource = SGItemsSource;
                this.ItemsSource = SGItemsSource;
            }
        }
        
        void ComboBoxListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if(sender!=null)
            {
                ListBox listbox = sender as ListBox;
                if (listbox.SelectedIndex>-1)
                {
                    this.SelectedIndex = listbox.SelectedIndex;
                    if (this.IsDropDownOpen)
                    {
                        this.IsDropDownOpen = false;
                    }
                }
            }
        }
        void ComboBoxPager_PageIndexChanged(object sender, EventArgs e)
        {
            if (SGPagerIndexChanged != null)
            {
                this.SGPagerIndexChanged.Invoke(sender, e);
            }
        }
        
        public ScrollViewer SetItemsPanel()
        {
            ScrollViewer sv = new ScrollViewer();
            sv.Name = "ScrollViewer";
            sv.BorderThickness = new Thickness(0);
            sv.Padding = new Thickness(2);
            sv.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            ItemsPresenter p = new ItemsPresenter();
            sv.Content = p;
            return sv;
        }
        public Border InitButton()
        {
            Border border = new Border();
            border.BorderThickness = new Thickness(0);
            border.MouseLeftButtonUp += border_MouseLeftButtonUp;
            border.Width = 20; border.Height = 20;
            border.Cursor = Cursors.Hand;
            border.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
            border.Margin = new Thickness(2, 0, 2, 0);
            string xaml = "<Path xmlns=\"http://schemas.microsoft.com/client/2007\" Data=\"" + searchPath + "\" Fill=\"" + ColorStr + "\" HorizontalAlignment=\"Center\" Height=\"18\" Margin=\"0,-1,0,0\" Opacity=\"0.7\" Stretch=\"Fill\" VerticalAlignment=\"Center\" Width=\"18\">"
                          + " <Path.Stroke>"
                           + "     <LinearGradientBrush EndPoint=\"0.5,1\" StartPoint=\"0.5,0\">"
                             + "       <GradientStop Color=\"#FF313131\" Offset=\"1\"/>"
                               + "     <GradientStop Color=\"#FF8E9092\" Offset=\"0\"/>"
                                + "</LinearGradientBrush>"
                            + "</Path.Stroke>"
                        + "</Path>";
            System.Windows.Shapes.Path path = (System.Windows.Shapes.Path)XamlReader.Load(xaml);
            border.Child = path;
            return border;
        }

        void border_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (this.SGSearchClicked != null)
            {
                this.SGSearchClicked.Invoke(sender, e);
            }
        }
        public Color ToColor(string colorName)
        {
            if (colorName.StartsWith("#"))
                colorName = colorName.Replace("#", string.Empty);
            int v = int.Parse(colorName, System.Globalization.NumberStyles.HexNumber);
            return new Color()
            {
                A = Convert.ToByte((v >> 24) & 255),
                R = Convert.ToByte((v >> 16) & 255),
                G = Convert.ToByte((v >> 8) & 255),
                B = Convert.ToByte((v >> 0) & 255)
            };
        }
        public int ToArgb(Color color)
        {
            int argb = color.A << 24;
            argb += color.R << 16;
            argb += color.G << 8;
            argb += color.B;
            return argb;
        }
        public event PropertyChangedEventHandler PropertyChanged;
        public void OnPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }
}
