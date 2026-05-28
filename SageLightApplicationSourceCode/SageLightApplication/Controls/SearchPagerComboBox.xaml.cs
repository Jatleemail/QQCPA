using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Collections.ObjectModel;
using System.Windows.Data;
using System.ComponentModel;

namespace SageLightApplication.Controls
{
    [TemplatePart(Name = SearchPagerComboBox.ElementText, Type = typeof(TextBox))]
    [TemplatePart(Name = SearchPagerComboBox.ElementPager, Type = typeof(DataPager))]
    public partial class SearchPagerComboBox : UserControl, INotifyPropertyChanged
    {
        #region 公布属性
        private string _displayName;
        /// <summary>
        /// 显示字段
        /// </summary>
        public string DisplayName
        {
            get { return _displayName; }
            set { _displayName = value; }
        }
        private string _selectedValuePath;
        /// <summary>
        /// 值字段
        /// </summary>
        public string SelectedValuePath
        {
            get { return _selectedValuePath; }
            set { _selectedValuePath = value; }
        }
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
        private int _total=0;
        /// <summary>
        /// 总数
        /// </summary>
        public int Total
        {
            get { return _total; }
            set { _total = value; }
        }
        private object _selectItem=null;
        /// <summary>
        /// 选中项
        /// </summary>
        public object SelectItem
        {
            get { return SearchPager_ComboBox.SelectedItem; }
        }
        private ObservableCollection<object> _currentPagerItems = new ObservableCollection<object>();
        /// <summary>
        /// 当前页
        /// </summary>
        public ObservableCollection<object> CurrentPagerItems
        {
            get { 
                return _currentPagerItems; }
            set {
                _currentPagerItems = value; 
                OnPropertyChanged("CurrentPagerItems");
            }
        }
        /// <summary>
        /// 页码改变事件
        /// </summary>
        public event EventHandler<EventArgs> Cmb_PageIndexChanged;
        
        /// <summary>
        /// 搜索框文本改变事件
        /// </summary>
        public event TextChangedEventHandler SearchText_TextChanged;

        public PagedCollectionView PagerSource;

        public Visibility SearchText_Visibility = Visibility.Visible;
        public Visibility DataPager_Visibility = Visibility.Visible;
        #endregion
        #region 定义属性
        #region
        public const string ElementText = "SearchText";
        public const string ElementPager = "SearchPager_ComboBox_DataPager";

        internal TextBox _TextBox;
        internal DataPager _DataPager;

        #endregion

        #endregion
        public SearchPagerComboBox()
        {
            InitializeComponent();
            CurrentPagerItems.CollectionChanged += new System.Collections.Specialized.NotifyCollectionChangedEventHandler(CurrentPagerItems_CollectionChanged);
        }

        void CurrentPagerItems_CollectionChanged(object sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add)
            {
                SearchPager_ComboBox.ItemsSource = CurrentPagerItems;
                SearchPager_ComboBox.DisplayMemberPath = DisplayName;
                SearchPager_ComboBox.SelectedValuePath = SelectedValuePath;
            }
        }
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            _TextBox = this.GetTemplateChild(ElementText) as TextBox;
            if (_TextBox != null)
            {
                _TextBox.TextChanged += SearchText_TextChanged;
            }
            _DataPager = this.GetTemplateChild(ElementPager) as DataPager;
            if (_DataPager != null)
            {
                _DataPager.PageIndexChanged += Cmb_PageIndexChanged;
            }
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
