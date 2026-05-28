using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;


namespace SageLightApplication.Views.ProjectManagement
{
    public partial class ProjectFlowControl : UserControl,IProjectControl
    {

        /// <summary>
        /// 双击操作处理模块
        /// </summary>
        private DoubleClickHelper projectFlowDoubleClickHelper = new DoubleClickHelper();

        //定义一个timer用以在控件大小改变最后完成时刷新页面
        private DispatcherTimer _anDTimer = new DispatcherTimer();
        //记录是否正在改变大小
        private bool _isResizing = false;

        private readonly float _frontSize = 14;

        private FlowDomainContext _fdc = new FlowDomainContext();

        #region 事件

        public delegate void DoubleClickEventHandler(object sender, DoubleClickEventArgs e);
        public event DoubleClickEventHandler DoubleClickEvent;

        private void DoubleClickHelper_OnDoubleClick(object sender, DoubleClickEventArgs e)
        {
            if (DoubleClickEvent != null)
            {
                DoubleClickEvent(sender, e);
            }
        }

        public delegate void SelectionChangedEventHandler(object sender, SelectionChangedEventArgs e);
        public event SelectionChangedEventHandler SelectionChanged;

        #endregion
        #region 注册依赖属性

        private string _transationGUID = string.Empty;
        public string TransationGUID
        {
            get { return _transationGUID; }
            set { SetValue(TransationGUIDProperty, value); }
        }

        public static readonly DependencyProperty TransationGUIDProperty = DependencyProperty.Register(
            "TransationGUID", typeof(string), typeof(ProjectFlowControl), new PropertyMetadata(string.Empty, new PropertyChangedCallback(TransationGUIDChanged)));

        private static void TransationGUIDChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            ProjectFlowControl fb = (sender as ProjectFlowControl);
            if (fb != null && e.NewValue != null)
            {
                fb._transationGUID = (string)e.NewValue;
                fb.GetFlowListByTransationGUID(fb._transationGUID);
            }
        }

        private ObservableCollection<spGetNodeInfoByTransationGUID_Result> _itemsSource = new ObservableCollection<spGetNodeInfoByTransationGUID_Result>();
        public ObservableCollection<spGetNodeInfoByTransationGUID_Result> ItemsSource
        {
            get
            {
                return (ObservableCollection<spGetNodeInfoByTransationGUID_Result>)GetValue(ItemsSourceProperty);
            }
            set
            {
                SetValue(ItemsSourceProperty, value);
            }
        }
        public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
            "ItemsSource", typeof(ObservableCollection<spGetNodeInfoByTransationGUID_Result>), typeof(ProjectFlowControl), new PropertyMetadata(null, new PropertyChangedCallback(ItemsSourceChanged)));
        private static void ItemsSourceChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            ProjectFlowControl fb = (sender as ProjectFlowControl);
            if (fb != null)
            {

                if (fb._itemsSource != null)
                {
                    fb._itemsSource.CollectionChanged -= new NotifyCollectionChangedEventHandler(fb.WorkFlowItems_CollectionChanged);
                }

                if (e.NewValue != null)
                {
                    fb._itemsSource = (ObservableCollection<spGetNodeInfoByTransationGUID_Result>)e.NewValue;
                    //fb.UpdateLayout();
                    fb._itemsSource.CollectionChanged += new NotifyCollectionChangedEventHandler(fb.WorkFlowItems_CollectionChanged);
                    fb.UpdateLayout();
                }
                else
                {
                    fb._itemsSource = null;
                }
            }
        }

        public ScrollBarVisibility VerticalScrollBarVisibility
        {
            get { return rootScrollViewer.VerticalScrollBarVisibility; }
            set { SetValue(VerticalScrollBarVisibilityProperty, value); }
        }
        public static readonly DependencyProperty VerticalScrollBarVisibilityProperty = DependencyProperty.Register(
            "VerticalScrollBarVisibility", typeof(ScrollBarVisibility), typeof(ProjectFlowControl), new PropertyMetadata(ScrollBarVisibility.Disabled, new PropertyChangedCallback(VerticalScrollBarVisibilityChanged)));
        private static void VerticalScrollBarVisibilityChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            ProjectFlowControl fb = (sender as ProjectFlowControl);
            if (fb != null && e.NewValue != null)
            {
                fb.rootScrollViewer.VerticalScrollBarVisibility = (ScrollBarVisibility)e.NewValue;
            }
        }

        public ScrollBarVisibility HorizontalScrollBarVisibility
        {
            get { return rootScrollViewer.HorizontalScrollBarVisibility; }
            set { SetValue(HorizontalScrollBarVisibilityProperty, value); }
        }
        public static readonly DependencyProperty HorizontalScrollBarVisibilityProperty = DependencyProperty.Register(
            "HorizontalScrollBarVisibility", typeof(ScrollBarVisibility), typeof(ProjectFlowControl), new PropertyMetadata(ScrollBarVisibility.Auto, new PropertyChangedCallback(HorizontalScrollBarVisibilityChanged)));
        private static void HorizontalScrollBarVisibilityChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            ProjectFlowControl fb = (sender as ProjectFlowControl);
            if (fb != null && e.NewValue != null)
            {
                fb.rootScrollViewer.HorizontalScrollBarVisibility = (ScrollBarVisibility)e.NewValue;
            }
        }

        private Constants.WorkFlowOrientationType _orientation = Constants.WorkFlowOrientationType.Horizontal;
        public Constants.WorkFlowOrientationType Orientation
        {
            get { return _orientation; }
            set { SetValue(OrientationProperty, value); }
        }

        public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
            "Orientation", typeof(Constants.WorkFlowOrientationType), typeof(ProjectFlowControl), new PropertyMetadata(Constants.WorkFlowOrientationType.Horizontal, new PropertyChangedCallback(OrientationChanged)));

        private static void OrientationChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            ProjectFlowControl fb = (sender as ProjectFlowControl);
            if (fb != null && e.NewValue != null)
            {
                fb._orientation = (Constants.WorkFlowOrientationType)e.NewValue;
                if (fb._orientation == Constants.WorkFlowOrientationType.Horizontal)
                {
                    fb.FlowList.Style = fb.WrapPanelListBoxStyle;
                }
                else
                {
                    fb.FlowList.Style = fb.GridListBoxStyle;
                }
            }
        }

        #endregion  
        #region 属性

        public int SelectedIndex { get; set; }

        #endregion

        #region 方法

        public void GetFlowListByTransationGUID(string transationGUID)
        {
            if (_fdc.IsLoading == false)
            {
                var query = _fdc.Load(_fdc.GetNodeHistoryInfoByTransationGUIDQuery(transationGUID), LoadBehavior.RefreshCurrent, false);
                query.Completed += new EventHandler(FlowListQuery_Completed);
            }
        }

        /// <summary>
        /// 对FlowList信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void FlowListQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<spGetNodeInfoByTransationGUID_Result> result = (LoadOperation<spGetNodeInfoByTransationGUID_Result>)sender;
                if (result.IsComplete)
                {
                    if (result.HasError)
                    {
                        ErrorWindow.CreateNew(result.Error);
                    }
                    if (result.TotalEntityCount >= 1)
                    {
                        List<spGetNodeInfoByTransationGUID_Result> tempfds = result.Entities.ToList<spGetNodeInfoByTransationGUID_Result>();
                        ObservableCollection<spGetNodeInfoByTransationGUID_Result> tempOCFDS = new ObservableCollection<spGetNodeInfoByTransationGUID_Result>();
                        foreach (spGetNodeInfoByTransationGUID_Result parent in tempfds)
                        {
                            tempOCFDS.Add(parent);
                        }
                        ItemsSource = tempOCFDS;
                    }
                }
                else if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error);
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex);
            }
        }

        #region 定义item并处理
        private ObservableCollection<WorkFlowItemModel> _workFlowItems = new ObservableCollection<WorkFlowItemModel>();

        private void WorkFlowItems_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (_orientation == Constants.WorkFlowOrientationType.Horizontal)
            {
                SetLayoutIteminWrapPanel();
            }
            else
            {
                SetLayoutIteminGrid();
            }
        }

        private void SetLayoutIteminGrid()
        {
            int index = 0;
            int maxCol = 1;
            int nowCol = 0;
            int nowRow = 0;
            int colStep = 1;
            double doubletemp;
            //获取item宽高
            WorkFlowItemModel wfihw = new WorkFlowItemModel();
            double wfiMinWidth = wfihw.MinWidth;
            double wfiMinHeight = wfihw.MinHeight;
            double wfiWHP = wfihw.MinWidth / wfihw.MinHeight;

            _workFlowItems.Clear();
            //计算每行能容纳的列数
            doubletemp = FlowList.ActualWidth / (wfiMinWidth * 1.25 + 20 * 2) + (wfiMinWidth * 0.25 + 20) / (wfiMinWidth * 1.25 + 20 * 2);
            maxCol = (int)doubletemp;
            if (maxCol <= 0)
            {
                maxCol = 1;
            }
            //判断是否为竖状排列
            if (_orientation == Constants.WorkFlowOrientationType.Vertical)
            {
                maxCol = 1;
            }

            foreach (spGetNodeInfoByTransationGUID_Result temppfi in _itemsSource)
            {
                WorkFlowItemModel tempwfi = new WorkFlowItemModel();
                int rowitemno = 0;
                ListBoxItem templbi;
                SetFlowItem(tempwfi, temppfi, index);
                //进行蛇状排列
                if (NeedToNextRow(nowCol, colStep, maxCol))
                {
                    if (colStep == 1)
                    {
                        colStep = -1;
                        if (maxCol > 1)
                        {
                            nowCol = (maxCol - 1) * 2;
                        }
                        else
                        {
                            nowCol = 0;
                        }
                    }
                    else
                    {
                        colStep = 1;
                        nowCol = 0;
                    }
                    nowRow++;
                    AddArrowToList(nowCol, nowRow, 3, tempwfi.MinHeight);
                    nowRow++;
                }
                //添加元素
                _workFlowItems.Add(tempwfi);
                FlowList.UpdateLayout();
                //设置位置
                templbi = FlowList.ItemContainerGenerator.ContainerFromIndex(FlowList.Items.Count - 1) as ListBoxItem;
                templbi.Margin = new Thickness(10);
                Grid.SetRow(templbi, nowRow);
                Grid.SetColumn(templbi,nowCol);
                nowCol = nowCol + colStep;

                //如果不是最后一项且不是每行最后一项则画箭头
                rowitemno = GetItemNumber(nowCol, colStep, maxCol);
                if (index + 1 != _itemsSource.Count && rowitemno < maxCol)
                {
                    if (colStep == 1)
                    {
                        AddArrowToList(nowCol, nowRow, 1, tempwfi.MinHeight);
                    }
                    else
                    {
                        AddArrowToList(nowCol, nowRow, 2, tempwfi.MinHeight);
                    }
                    nowCol = nowCol + colStep;
                }

                index++;
            }
        }

        private void SetFlowItem(WorkFlowItemModel workFlowItemModel, spGetNodeInfoByTransationGUID_Result projectFlowItemModel, int index)
        {
            workFlowItemModel.Item = projectFlowItemModel;
            workFlowItemModel.Index = index;
            workFlowItemModel.ItemStyle = 0;
            workFlowItemModel.FontSize = (double)_frontSize;
        }

        private void AddArrowToList(int col, int row, int arrowStye, double itemMinHeight)
        {
            ListBoxItem templbi;
            double temph = itemMinHeight * 0.25;
            WorkFlowItemModel tempwfi = new WorkFlowItemModel();
            tempwfi.ItemStyle = arrowStye;
            tempwfi.MinHeight = 0;
            tempwfi.MinWidth = 0;
            tempwfi.Height = temph;
            tempwfi.Width = temph;
            _workFlowItems.Add(tempwfi);
            FlowList.UpdateLayout();
            //设置位置
            templbi = FlowList.ItemContainerGenerator.ContainerFromIndex(FlowList.Items.Count - 1) as ListBoxItem;
            templbi.HorizontalAlignment = HorizontalAlignment.Center;
            templbi.Margin = new Thickness(10);
            templbi.IsEnabled = false;
            Grid.SetRow(templbi, row);
            Grid.SetColumn(templbi, col);
        }

        //根据列数计算Item数
        private int GetItemNumber(int col, int colstep, int maxcol)
        {
            int result = 0;
            int tempcol = col;
            if (colstep == -1)
            {
                if (maxcol > 1)
                {
                    tempcol = (maxcol - 1) * 2 - col;
                }
                else
                {
                    tempcol = 1;
                }
            }
            if (tempcol >= 1)
            {
                if (tempcol % 2 == 0)
                {
                    result = tempcol / 2;
                }
                else
                {
                    result = (tempcol + 1) / 2;
                }
            }
            else
            {
                result = 0;
            }
            return result;
        }
        
        //判断是否该换行
        private bool NeedToNextRow(int col, int colstep, int maxcol)
        {
            int result = 0;
            result=GetItemNumber(col, colstep, maxcol);
            
            if (result >= maxcol)
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        private void SetLayoutIteminWrapPanel()
        {
            int index = 0;
            //获取item宽高
            WorkFlowItemModel wfihw = new WorkFlowItemModel();
            double wfiMinWidth = wfihw.MinWidth;
            double wfiMinHeight = wfihw.MinHeight;
            double wfiWHP = wfihw.MinWidth / wfihw.MinHeight;

            _workFlowItems.Clear();

            foreach (spGetNodeInfoByTransationGUID_Result temppfi in _itemsSource)
            {
                WorkFlowItemModel tempwfi = new WorkFlowItemModel();
                SetFlowItem(tempwfi, temppfi, index);
                if (_orientation == Constants.WorkFlowOrientationType.Vertical)
                {
                    //if (_workFlowItems.Count == 0)
                    //{
                        if (FlowList.ActualHeight * 0.8 < wfiMinHeight)
                        {
                            tempwfi.MinHeight = FlowList.ActualHeight * 0.8;
                            tempwfi.MinWidth = tempwfi.MinHeight * wfiWHP;
                        }
                    //}
                    //else
                    //{
                    //    tempwfi.MinHeight = _workFlowItems[0].MinHeight;
                    //    tempwfi.MinWidth = _workFlowItems[0].MinWidth;
                    //}
                }
                _workFlowItems.Add(tempwfi);
                FlowList.UpdateLayout();

                if (_itemsSource.Count > 1 && index != _itemsSource.Count - 1)
                {
                    double temph = tempwfi.MinHeight * 0.25;
                    tempwfi = new WorkFlowItemModel();
                    tempwfi.ItemStyle = 1;
                    tempwfi.MinHeight = 0;
                    tempwfi.MinWidth = 0;
                    tempwfi.Height = temph;
                    tempwfi.Width = temph;
                    _workFlowItems.Add(tempwfi);
                    FlowList.UpdateLayout();
                    ListBoxItem templbi = FlowList.ItemContainerGenerator.ContainerFromIndex(FlowList.Items.Count - 1) as ListBoxItem;
                    if (templbi != null)
                    {
                        templbi.IsEnabled = false;
                    }
                }

                index++;
            }

            if (_workFlowItems.Count != 0)
            {
                //如果中途出现横向滚动条则重新调整高度
                if (_workFlowItems[0].MinHeight != _workFlowItems[_workFlowItems.Count - 1].MinHeight)
                {
                    for(int i=0;i<_workFlowItems.Count;i++)
                    {
                        if (_workFlowItems[i].Index != -1)
                        {
                            _workFlowItems[i].MinHeight = _workFlowItems[_workFlowItems.Count - 1].MinHeight;
                            _workFlowItems[i].MinWidth = _workFlowItems[i].MinHeight * wfiWHP;
                        }
                    }
                }
            }
        }
        #endregion
        #endregion

        public ProjectFlowControl()
        {
            InitializeComponent();

            this.FontSize = _frontSize;

            FlowList.Style = WrapPanelListBoxStyle;
            FlowList.ItemsSource = _workFlowItems;

            projectFlowDoubleClickHelper.OnDoubleClick += new EventHandler<DoubleClickEventArgs>(DoubleClickHelper_OnDoubleClick);
        }

        #region 实现接口IProjectControl        
        private string _moduleSubID = "004";
        public string ModuleSubID
        {
            get { return _moduleSubID; }
        }

        int _projectID;
        public int ProjectID
        {
            get { return _projectID; }
            set { _projectID = value; }
        }

        public void CreateData()
        {
            throw new NotImplementedException();
        }

        public void ModifyData()
        {
            throw new NotImplementedException();
        }

        public void SaveData()
        {
            throw new NotImplementedException();
        }

        public bool DeleteData()
        {
            throw new NotImplementedException();
        }

        public void RefreshData()
        {
            throw new NotImplementedException();
        }

        public void Release()
        {
            throw new NotImplementedException();
        }

        public void StartProject()
        {
            throw new NotImplementedException();
        }

        public void SetFlowProject()
        {

        }

        public void CancelEdit()
        {

        }
        #endregion
        #region 页面事件处理
        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            _anDTimer.Interval = new TimeSpan(0, 0, 0, 0, 500);
            _anDTimer.Tick += new EventHandler(this.UpdateLayoutFlowList);
        }

        private void UpdateLayoutFlowList(object s, EventArgs args)
        {
            if (_isResizing == false)
            {
                _anDTimer.Stop();
                if (FlowList.Style != WrapPanelListBoxStyle)
                {
                    if (_itemsSource != null)
                    {
                        SetLayoutIteminGrid();
                    }
                }
                
            }
            else
            {
                _isResizing = false;
            }
        }

        private void FlowList_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            FrameworkElement fe = e.OriginalSource as FrameworkElement;
            projectFlowDoubleClickHelper.SendMessage(fe.ParentOfType<ListBox>());
        }

        private void FlowList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SelectionChanged != null)
            {
                List<spGetNodeInfoByTransationGUID_Result> tempadd = new List<spGetNodeInfoByTransationGUID_Result>();
                List<spGetNodeInfoByTransationGUID_Result> temprm = new List<spGetNodeInfoByTransationGUID_Result>();
                if (e.AddedItems != null)
                {
                    List<int> templint = new List<int>();
                    int index = 0;
                    foreach (spGetNodeInfoByTransationGUID_Result temppfi in _itemsSource)
                    {
                        bool iss;
                        iss = false;
                        foreach (WorkFlowItemModel tempwfi in e.AddedItems)
                        {
                            if (tempwfi.Index == index)
                            {
                                iss = true;
                                templint.Add(tempwfi.Index);
                            }
                        }
                        if (iss)
                        {
                            tempadd.Add(temppfi);
                        }
                        else
                        {
                            temprm.Add(temppfi);
                        }
                        index++;
                    }

                    if (templint.Count > 0)
                    {
                        SelectedIndex = templint[0];
                    }
                    else
                    {
                        SelectedIndex = -1;
                    }
                }
                SelectionChangedEventArgs tempscea = new SelectionChangedEventArgs(temprm,tempadd);
                SelectionChanged(this, tempscea);
            }
        }

        public new void UpdateLayout()
        {
            base.UpdateLayout();
            if (_itemsSource != null)
            {
                if (FlowList.Style == WrapPanelListBoxStyle)
                {
                    SetLayoutIteminWrapPanel();
                }
                else
                {
                    SetLayoutIteminGrid();
                }
            }
        }

        private void LayoutRoot_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (FlowList.Style != WrapPanelListBoxStyle)
            {
                _isResizing = true;
                if (_anDTimer.IsEnabled == false)
                {
                    _anDTimer.Start();
                }
            }
        }
        #endregion
    }

    public class WorkFlowItemModel : INotifyPropertyChanged
    {
        #region 属性

        private double _fontSize;
        public double FontSize
        {
            get { return _fontSize; }
            set 
            { 
                _fontSize = value;
                NotifyPropertyChanged("FontSize");
            }
        }

        private int _index;
        public int Index
        {
            get { return _index; }
            set { _index = value; }
        }

        private double _width;
        public double Width
        {
            get { return _width; }
            set
            {
                _width = value;
                NotifyPropertyChanged("Width");
            }
        }

        private double _height;
        public double Height
        {
            get { return _height; }
            set 
            {
                _height = value;
                NotifyPropertyChanged("Height");
            }
        }

        private double _minWidth = 138;
        public double MinWidth
        {
            get { return _minWidth; }
            set 
            {
                _minWidth = value;
                NotifyPropertyChanged("MinWidth");
            }
        }

        private double _minHeight = 50;
        public double MinHeight
        {
            get { return _minHeight; }
            set 
            {
                _minHeight = value;
                NotifyPropertyChanged("MinHeight");
            }
        }

        private int _itemStyle;
        public int ItemStyle
        {
            get { return _itemStyle; }
            set 
            { 
                _itemStyle = value;
                NotifyPropertyChanged("ItemStyle");
                switch (_itemStyle)
                {
                    case 0:
                        if (_item != null)
                        {
                            switch (_item.isCurrentDeal)
                            {
                                case false:
                                    _backgroundImage = "/Assets/Images/Internal/ProjectFlowControl/ItemBackgroundPast.png";
                                    break;
                                case true:
                                    _backgroundImage = "/Assets/Images/Internal/ProjectFlowControl/ItemBackgroundNow.png";
                                    break;
                                //case Constants.WorkFlowItemStatus.NotStart:
                                //    _backgroundImage = "/Assets/Images/Internal/ProjectFlowControl/ItemBackgroundWill.png";
                                //    break;
                                default:
                                    _backgroundImage = "/Assets/Images/Internal/ProjectFlowControl/ItemBackgroundWill.png";
                                    break;
                            }
                        }
                        break;
                    case 1:
                        _backgroundImage = "/Assets/Images/Internal/ProjectFlowControl/RightArrow.png";
                        break;
                    case 2:
                        _backgroundImage = "/Assets/Images/Internal/ProjectFlowControl/LeftArrow.png";
                        break;
                    case 3:
                        _backgroundImage = "/Assets/Images/Internal/ProjectFlowControl/DownArrow.png";
                        break;
                    default:
                        _backgroundImage = "/Assets/Images/Internal/ProjectFlowControl/ItemBackgroundWill.png";
                        break;

                }

                NotifyPropertyChanged("BackgroundImage");
            }
        }

        private Visibility _numberVisibility;
        public Visibility NumberVisibility
        {
            get { return _numberVisibility; }
            set 
            {
                _numberVisibility = value;
                NotifyPropertyChanged("NumberVisibility");
            }
        }

        private string _backgroundImage;
        public string BackgroundImage
        {
            get
            {
                return _backgroundImage;
            }
        }

        private spGetNodeInfoByTransationGUID_Result _item;
        public spGetNodeInfoByTransationGUID_Result Item
        {
            get { return _item; }
            set 
            {
                if (_item != null)
                {
                    _item.PropertyChanged-=new PropertyChangedEventHandler(Item_PropertyChanged);
                }
                _item = value;
                NotifyPropertyChanged("Item");
                if (_item != null)
                {
                    _item.PropertyChanged += new PropertyChangedEventHandler(Item_PropertyChanged);

                    _numberVisibility = Visibility.Collapsed;
                    //if (_item.Number != null)
                    //{
                    //    if (_item.Number > 0)
                    //    {
                    //        _numberVisibility = Visibility.Visible;
                    //    }
                    //}
                    NotifyPropertyChanged("NumberVisibility");
                }
            }
        }

        #endregion

        private void Item_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            switch (e.PropertyName)
            {
                case "isCurrentDeal":
                    ItemStyle = _itemStyle;
                    break;
                    //加入红色提醒标记
                //case "Number":
                //    _numberVisibility = Visibility.Collapsed;
                //    if (_item != null)
                //    {
                //        if (_item.Number != null)
                //        {
                //            if (_item.Number > 0)
                //            {
                //                _numberVisibility = Visibility.Visible;
                //            }
                //        }
                //    }
                //    NotifyPropertyChanged("NumberVisibility");
                //    break;
            }
           
        }

        public WorkFlowItemModel()
        {
            ItemStyle = 0;
            _index = -1;
            _fontSize = 12;
            _numberVisibility = Visibility.Collapsed;
        }
        

        #region INotifyPropertyChanged Members
        private void NotifyPropertyChanged(string prop)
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
