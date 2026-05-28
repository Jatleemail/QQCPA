using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;

namespace SageLightApplication.Controls
{
    /// <summary>
    /// 用法必须属性
    /// <my:SageLightComboBox Type="project"  DisplayMemberPath="Name" SelectedValuePath="ID" IsItemsPager="True" Style="{StaticResource SearchPagerComboBox}"/>
    /// <my:SageLightComboBox Type="customer" DisplayMemberPath="Name" SelectedValuePath="ID" IsItemsPager="True" Style="{StaticResource SearchPagerComboBox}"/>
    /// <my:SageLightComboBox Type="channel" DisplayMemberPath="Name" SelectedValuePath="ID" IsItemsPager="True" Style="{StaticResource SearchPagerComboBox}"/>
    /// <my:SageLightComboBox Type="contract" DisplayMemberPath="Name" SelectedValuePath="ID" IsItemsPager="True" Style="{StaticResource SearchPagerComboBox}"/>
    /// </summary>
    public class SageLightComboBox : ComboBox, INotifyPropertyChanged
    {
        #region 公布属性
        private bool isLoadComplete = false;
        /// <summary>
        /// 是否加载完成
        /// </summary>
        public bool IsLoadComplete
        {
            get { return isLoadComplete; }
            set { isLoadComplete = value; }
        }
        private string _type;
        /// <summary>
        /// 查询的类型
        /// </summary>
        public string Type
        {
            get { return _type; }
            set { _type = value; }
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
        private int _total = 0;
        /// <summary>
        /// 总数
        /// </summary>
        public int Total
        {
            get { return _total; }
            set { _total = value; }
        }
        private PagedCollectionView _pagerSource;

        public PagedCollectionView PagerSource
        {
            get { return _pagerSource; }
            set
            {
                _pagerSource = value;
                OnPropertyChanged("PagerSource");
            }
        }
        
        private string textValue = string.Empty;
        /// <summary>
        /// 文本框内容，可用空格分开关键字
        /// </summary>
        public string TextValue
        {
            get
            {
                if (!string.IsNullOrEmpty(txtSerarch.Text.Trim()))
                {
                    textValue = txtSerarch.Text.Trim();
                }
                return textValue;
            }
            set
            {
                textValue = value;
                OnPropertyChanged("TextValue");
            }
        }
        private List<string> _parentFilters = new List<string>();

        public List<string> ParentFilters
        {
            get { return _parentFilters; }
            set { _parentFilters = value; }
        }
        private bool _isShowFristItem = true;
        /// <summary>
        /// 是否显示不限
        /// </summary>
        public bool IsShowFristItem
        {
            get { return _isShowFristItem; }
            set { _isShowFristItem = value; }
        }
        #endregion
        #region 定义属性
        private double _popupWidth;
        /// <summary>
        /// 显示宽度，当宽度为-1的时候，Popup宽度为150
        /// </summary>
        public double PopupWidth
        {
            get { return _popupWidth; }
            set { _popupWidth = value; }
        }
        private int PevIndex = 0;
        public const string ElementTextCanvas = "SearchCanvas";
        public const string ElementPagerCanvas = "PagerCanvas";
        internal Canvas _TextCanvas;
        internal Canvas _DataPagerCanvas;
        private TextBox txtSerarch = new TextBox();
        public DataPager pager = new DataPager();
        public PagerDisplayMode PagerDisplayMode = PagerDisplayMode.FirstLastPreviousNextNumeric;

        private ProjectDomainContext pdc = new ProjectDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        #endregion
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            Border border = this.GetTemplateChild("PopupBorder") as Border;
            if (this.ActualWidth > 0 && !double.IsNaN(this.PopupWidth))
            {
                border.Width = this.PopupWidth;
            }
            else
            {
                this.PopupWidth = 150;
            }
            _TextCanvas = this.GetTemplateChild(ElementTextCanvas) as Canvas;
            if (_TextCanvas != null)
            {
                _TextCanvas.Height = 23;
                double width1 = this.PopupWidth * (2) / 11;
                double width2 = this.PopupWidth * (7) / 11;
                double width3 = this.PopupWidth * (2) / 11;

                Grid grid = new Grid();
                grid.Margin = new Thickness(2);
                grid.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
                grid.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(width1) });
                grid.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(width2) });
                grid.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(width3) });
                TextBlock tb = new TextBlock() { Text = "名称：" };
                tb.SetValue(Grid.RowProperty, 0);
                tb.SetValue(Grid.ColumnProperty, 0);
                grid.Children.Add(tb);
                txtSerarch.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
                txtSerarch.Width = width2;
                txtSerarch.SetBinding(TextBox.TextProperty, new Binding("TextValue"));
                txtSerarch.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
                txtSerarch.SetValue(Grid.RowProperty, 0);
                txtSerarch.SetValue(Grid.ColumnProperty, 1);
                grid.Children.Add(txtSerarch);
                Button searchBtn = InitButton();
                searchBtn.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
                searchBtn.Margin = new Thickness(5, 0, 0, 0);
                searchBtn.Click += searchBtn_Click;
                searchBtn.SetValue(Grid.RowProperty, 0);
                searchBtn.SetValue(Grid.ColumnProperty, 2);
                grid.Children.Add(searchBtn);
                _TextCanvas.Children.Add(grid);
                _TextCanvas.UpdateLayout();
            }
            _DataPagerCanvas = this.GetTemplateChild(ElementPagerCanvas) as Canvas;
            if (_DataPagerCanvas != null)
            {
                _DataPagerCanvas.Width = 100;
                _DataPagerCanvas.Height = 30;
                pager.DisplayMode = PagerDisplayMode;
                pager.PageSize = PageSize;
                pager.PageIndexChanged += pager_PageIndexChanged;
                _DataPagerCanvas.Children.Add(pager);
                _DataPagerCanvas.UpdateLayout();
            }

            LoadData(false, 0);
        }
        public Button InitButton()
        {
            Button searchBtn = new Button();
            StackPanel panel = new StackPanel();
            panel.Orientation = Orientation.Horizontal;
            Image img = new Image();
            img.Margin = new Thickness(0, 0, 5, 0);
            img.Source = new BitmapImage(new Uri("/Assets/Resources/Icons/ActionIcon/search.png",UriKind.Relative));
            img.Width = 20;
            img.Height = 20;
            panel.Children.Add(img);
            TextBlock tb = new TextBlock();
            tb.VerticalAlignment = System.Windows.VerticalAlignment.Center;
            tb.Text = "查 询";
            panel.Children.Add(tb);
            searchBtn.Content = panel;
            return searchBtn;
        }
        #region 加载
        public void LoadData(bool isPagerChanged,int current)
        {
            if (!string.IsNullOrEmpty(Type))
            {
                switch (Type.ToLower())
                {
                    case "project":
                        if (!isPagerChanged)
                        {
                            LoadPagerTotal(TextValue, "Proj_BaseInfo", "ProjectID");
                        }
                        LoadProject(TextValue, current);
                        break;
                    case "customer":
                        if (!isPagerChanged)
                        {
                            LoadPagerTotal(TextValue, "Cust_Organization", "CustID");
                        }
                        LoadCutomer(TextValue, current);
                        break;
                    case "contract":
                        if (!isPagerChanged)
                        {
                            LoadPagerTotal(TextValue, "Contract_BaseInfo", "ContractID");
                        }
                        LoadContract(TextValue, current);
                        break;
                    case "channel":
                        if (!isPagerChanged)
                        {
                            LoadPagerTotal(TextValue, "Cust_Channel", "ChannelID");
                        }
                        LoadChannel(TextValue, current);
                        break;
                }
            }
        }
        #endregion

        void searchBtn_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(txtSerarch.Text.Trim()))
            {
                TextValue = string.Empty;
            }
            LoadData(false,0);
        }

        void pager_PageIndexChanged(object sender, EventArgs e)
        {
            if (PevIndex > 0)
            {
                LoadData(true,pager.PageIndex);
            }
        }

        private void LoadPagerTotal(string nameValue,string TableName,string KeyName)
        {
            List<string> filter = new List<string>();
            if (!string.IsNullOrEmpty(nameValue.Trim()))
            {
                filter.Add("Name:" + nameValue);
            }
            filter.AddRange(ParentFilters);
            if (IsItemsPager)
            {
                pdc.GetPagerItemsCountByFilter(true, 0, filter, c =>
                {
                    if (c.IsComplete)
                    {
                        List<int> _pageTotalList = new List<int>();
                        for (int i = 0; i < c.Value; i++)
                        {
                            _pageTotalList.Add(i);
                        }
                        pager.Source = null;
                        pager.Source = new PagedCollectionView(_pageTotalList);

                        #region 总数小于页码时，隐藏搜索控件和分页控件
                        Total = _pageTotalList.Count;
                        if (Total <= PageSize)
                        {
                            pager.Visibility = System.Windows.Visibility.Collapsed;
                        }
                        else
                        {
                            pager.Visibility = System.Windows.Visibility.Visible;
                        }
                        #endregion
                    }
                }, null);
            }
        }
        
        private void LoadProject(string nameValue,int CurrentPager)
        {
            if (CurrentPager < 0)
            {
                CurrentPager = 0;
            }
            List<string> filter = new List<string>();
            if(!string.IsNullOrEmpty(nameValue.Trim()))
            {
                filter.Add("Name:"+nameValue);
            }
            filter.AddRange(ParentFilters);
            if (IsItemsPager)
            {
                pdc.GetProjectsByCondition(0, true, true, PageSize, CurrentPager+1, filter, lo =>
                {
                    if (lo.IsComplete)
                    {
                        PevIndex = 1;
                        this.ItemsSource = null;
                        if (IsShowFristItem)
                        {
                            List<object> view = new List<object>();
                            view.Add(new Web.Models.spGetProjectListByCondition_Result() { ProjectID = 0, Name = PageStrings.ComboBoxFirstItem });
                            view.AddRange(lo.Value);
                            this.ItemsSource = view;
                            this.SelectedIndex = 0;
                        }
                        else
                        {
                            this.ItemsSource = lo.Value;
                        }
                        IsLoadComplete = true;
                    }
                }, null);
            }
        }

        private void LoadCutomer(string nameValue, int pageCurrent)
        {
            //查询绑定的数据
            if (pageCurrent < 0)
            {
                pageCurrent = 0;
            } 
            List<string> filter = new List<string>();
            if (!string.IsNullOrEmpty(nameValue.Trim()))
            {
                filter.Add("Name:" + nameValue);
            }
            filter.AddRange(ParentFilters);
            var query = this._cdc.spGetCust_OrganizationByCondition(0, true, PageSize, pageCurrent + 1,true, filter, lo =>
            {
                if (lo.IsComplete)
                {
                    PevIndex = 1;
                    this.ItemsSource = null;
                    if (IsShowFristItem)
                    {
                        List<object> view = new List<object>();
                        view.Add(new Web.Models.spGetCust_OrganizationByCondition_Result() { CustID = 0, Name = PageStrings.ComboBoxFirstItem });
                        view.AddRange(lo.Value);
                        this.ItemsSource = view;
                        this.SelectedIndex = 0;
                    }
                    else
                    {
                        this.ItemsSource = lo.Value;
                    }
                    IsLoadComplete = true;
                }
            }, null);
        }

        private void LoadChannel(string nameValue, int pageCurrent)
        {
            //查询绑定的数据
            if (pageCurrent < 0)
            {
                pageCurrent = 0;
            }
            List<string> filter = new List<string>();
            if (!string.IsNullOrEmpty(nameValue.Trim()))
            {
                filter.Add("Name:" + nameValue);
            }
            filter.AddRange(ParentFilters);
            _cdc.GetChannelByUserID(0, true, PageSize, pageCurrent + 1, true, filter, lo => {
                if (lo.IsComplete)
                {
                    PevIndex = 1;
                    this.ItemsSource = null;
                    if (IsShowFristItem)
                    {
                        List<object> view = new List<object>();
                        view.Add(new Web.Models.spGetCust_ChannelByCondition_Result() { ChannelID = 0, Name = PageStrings.ComboBoxFirstItem });
                        view.AddRange(lo.Value);
                        this.ItemsSource = view;
                        this.SelectedIndex = 0;
                    }
                    else
                    {
                        this.ItemsSource = lo.Value;
                    }
                    IsLoadComplete = true;
                }
            }, null);
        }

        private void LoadContract(string nameValue, int pageCurrent)
        {
            //查询绑定的数据
            if (pageCurrent < 0)
            {
                pageCurrent = 0;
            }
            List<string> filter = new List<string>();
            if (!string.IsNullOrEmpty(nameValue.Trim()))
            {
                filter.Add("Name:" + nameValue);
            }
            filter.AddRange(ParentFilters);
            _cdc.MainGetContractByUserID(0, true, PageSize, pageCurrent + 1, true, filter, lo =>
            {
                if (lo.IsComplete)
                {
                    PevIndex = 1; 
                    this.ItemsSource = null;
                    if (IsShowFristItem)
                    {
                        List<object> view = new List<object>();
                        view.Add(new Web.Models.spGetContract_BaseInfoByCondition_Result() { ContractID = 0, Name = PageStrings.ComboBoxFirstItem });
                        view.AddRange(lo.Value);
                        this.ItemsSource = view;
                        this.SelectedIndex = 0;
                    }
                    else
                    {
                        this.ItemsSource = lo.Value;
                    }
                    IsLoadComplete = true;
                }
            }, null);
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
