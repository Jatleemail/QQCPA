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

namespace SageLightApplication.Controls.Data
{
    public delegate void SGTextButtonClicked(object sender, RoutedEventArgs e);
    public class SGTextBoxWithButton:TextBox
    {
        private TextBox _sGText;
        /// <summary>
        /// 文本框
        /// </summary>
        public TextBox SGText
        {
            get { return _sGText; }
            set { _sGText = value; }
        }
        private string ColorStr = "#FF1285C3";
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
        /// <summary>
        /// 执行的文本框中按钮的委托
        /// </summary>
        public SGTextButtonClicked SGTextButtonClicked
        {
            get;
            set;
        }
        private bool? _sG_IsEnabled;
        /// <summary>
        /// 自定义是否启用
        /// </summary>
        public bool? SG_IsEnabled
        {
            get { return _sG_IsEnabled; }
            set { _sG_IsEnabled = value; }
        }
        private bool? _sG_IsReadOnly;
        /// <summary>
        /// 自定义是否启用
        /// </summary>
        public bool? SG_IsReadOnly
        {
            get { return _sG_IsReadOnly; }
            set { _sG_IsReadOnly = value; }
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
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            Border pevBorder = this.GetTemplateChild("ReadOnlyVisualElement") as Border;
            Grid parentGrid = pevBorder.Parent as Grid;
            Border border = new Border();
            string gridXmal = "<Grid xmlns=\"http://schemas.microsoft.com/client/2007\" >"
                            + "<Grid.ColumnDefinitions>"
                            + "<ColumnDefinition Width=\"*\"/>"
                            + "<ColumnDefinition Width=\"30\"/>"
                            + "</Grid.ColumnDefinitions>"
                            + "</Grid>";
            Grid childGrid = (Grid)XamlReader.Load(gridXmal);
            childGrid.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
            SGText = new TextBox();
            SGText.Text = this.Text;
            SGText.Tag = this.Tag;
            SGText.Background = new SolidColorBrush(Colors.Transparent);
            SGText.BorderThickness = new Thickness(0);
            SGText.BorderBrush = null;
            SGText.Margin = new Thickness(2, 2, 2, 2);
            SGText.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
            SGText.VerticalAlignment = System.Windows.VerticalAlignment.Stretch;
            SGText.IsEnabled = this.SG_IsEnabled??true;
            SGText.IsReadOnly = this.SG_IsReadOnly ?? false;
            SGText.SetValue(Grid.RowProperty, 0);
            SGText.SetValue(Grid.ColumnProperty, 0);
            childGrid.Children.Add(SGText);
            //string xaml = "<ScrollViewer xmlns=\"http://schemas.microsoft.com/client/2007\" Name=\"ContentElement\" BorderThickness=\"0\" IsTabStop=\"False\"/>";
            //ScrollViewer viewer = (ScrollViewer)XamlReader.Load(xaml);
            //viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            //viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            //viewer.SetValue(Grid.RowProperty,0);
            //viewer.SetValue(Grid.ColumnProperty, 0);
            //childGrid.Children.Add(viewer);
            string btnXaml = "<Button xmlns=\"http://schemas.microsoft.com/client/2007\" Style=\"{StaticResource TextButton}\" Width=\"18\" Height=\"18\" Foreground=\"White\" HorizontalAlignment=\"Right\" VerticalAlignment=\"Center\" FontSize=\"14\"/>";
            Button btn = (Button)XamlReader.Load(btnXaml);
            btn.Cursor = Cursors.Hand;
            btn.Margin = new Thickness(0, 0, 2, 0);
            string contentXaml = "<Path xmlns=\"http://schemas.microsoft.com/client/2007\" Data=\"M10,50 L90,50 M49.917,10 L49.667,90\" Fill=\"White\" Height=\"14\"  Stretch=\"Fill\" Stroke=\"White\" StrokeThickness=\"3.5\" UseLayoutRounding=\"False\" Width=\"14\"/>";
            Path path = (Path)XamlReader.Load(contentXaml);
            path.Margin = new Thickness(-1, -1, 0, 0);
            btn.Content = path;
            btn.Background = new SolidColorBrush(Theme);
            btn.Click+=btn_Click;
            btn.SetValue(Grid.RowProperty,0);
            btn.SetValue(Grid.ColumnProperty,1);
            childGrid.Children.Add(btn);
            border.Child=childGrid;
            parentGrid.Children.Add(border);
            this.TextChanged += SGTextBoxWithButton_TextChanged;
            this.IsEnabledChanged += SGTextBoxWithButton_IsEnabledChanged;
        }

        void SGTextBoxWithButton_IsEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            SGText.IsEnabled = false;
            SGText.Text = this.Text;
            SGText.Tag = this.Tag;
        }

        void SGTextBoxWithButton_TextChanged(object sender, TextChangedEventArgs e)
        {
            SGText.Text = this.Text;
            SGText.Tag = this.Tag;
        }

        void btn_Click(object sender, RoutedEventArgs e)
        {
            if (SGTextButtonClicked != null)
            {
                this.SGTextButtonClicked.Invoke(sender, e);
            }
        }
    }
}
