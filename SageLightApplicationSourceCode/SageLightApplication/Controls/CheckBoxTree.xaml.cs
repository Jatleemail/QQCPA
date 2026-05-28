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

using System.Windows.Data;

using System.Collections;
using System.Reflection;

namespace SageLightApplication.Controls
{
    public partial class CheckBoxTree : UserControl
    {

        /// <summary>
        /// 选择树形项后触发选择事件
        /// </summary>
        /// <param name="sender">CheckBoxTree对象，可以直接获得数据字典</param>
        /// <param name="e">目前没有实际参数</param>
        public delegate void SelectedItemChangedEventHandler(object sender, EventArgs e);
        public event SelectedItemChangedEventHandler SelectItemEvent;

        // 字典数据类型，保存选择数据信息
        public Dictionary<string, string> SelectedDict = new Dictionary<string, string>();

        public CheckBoxTree()
        {
            InitializeComponent();
            this.LayoutUpdated += new EventHandler(CheckBoxTree_LayoutUpdated);
            TreeList.ItemContainerStyle = this.Resources["RedItemStyle"] as Style;
        }

        void CheckBoxTree_LayoutUpdated(object sender, EventArgs e)
        {
            if (this.IsExpandAll)
            {
                //展开所有节点
                TreeList.ExpandAll();
            }
        }

        #region ItemSource 设置或获得绑定的数据源（属性）
        public static readonly DependencyProperty ItemsSourceProperty =
            DependencyProperty.Register("ItemsSource", typeof(IEnumerable), typeof(CheckBoxTree), new PropertyMetadata(new PropertyChangedCallback(ItemsSourcePropertyChangedCallBack)));
        /// <summary>  
        /// 数据源  
        /// </summary>  
        public IEnumerable ItemsSource
        {
            get
            {
                return (IEnumerable)this.GetValue(ItemsSourceProperty);
            }
            set
            {
                this.SetValue(ItemsSourceProperty, value);
            }
        }
        //--属性更改的回调事件  
        public static void ItemsSourcePropertyChangedCallBack(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            if (sender != null)
            {
                CheckBoxTree boxTree = sender as CheckBoxTree;

                if (boxTree.IsRecursionEnabled == false)
                {
                    // 以列表的方式加载数据  
                    boxTree.LoadTreeViewDataWithList();
                }
                else
                {
                    //以递归的方式加载数据  
                    boxTree.LoadTreeViewDataWithRecursion();
                }
            }
        }

        /// <summary>
        /// 加载数据
        /// </summary>
        public  void SetCheckBoxTreeData(IEnumerable treeData)
        {
            this.ItemsSource = treeData;
            if (this.IsRecursionEnabled == false)
            {
                // 以列表的方式加载数据  
                LoadTreeViewDataWithList();
            }
            else
            {
                //以递归的方式加载数据  
                LoadTreeViewDataWithRecursion();
            }
        }



        #endregion

        #region SelectedValuePath  选中的值的属性

        public static readonly DependencyProperty SelectedValuePathProperty =
            DependencyProperty.Register("SelectedValuePath", typeof(string), typeof(CheckBoxTree), null);
        /// <summary>  
        /// 获取或设置每个属性项要绑定的属性的名称  
        /// </summary>  
        public string SelectedValuePath
        {
            get
            {
                return (string)this.GetValue(SelectedValuePathProperty);
            }
            set
            {
                this.SetValue(SelectedValuePathProperty, value);
            }
        }
        #endregion

        #region DisplayMemberPath  获取或设置为每个数据项要显示的属性的名称

        public static readonly DependencyProperty DisplayMemberPathProperty =
           DependencyProperty.Register("DisplayMemberPath", typeof(string), typeof(CheckBoxTree), null);
        /// <summary>  
        /// 获取或设置为每个数据项要显示的属性的名称  
        /// </summary>  
        public string DisplayMemberPath
        {
            get
            {
                return (string)this.GetValue(DisplayMemberPathProperty);
            }
            set
            {
                this.SetValue(DisplayMemberPathProperty, value);
            }
        }

        #endregion

        #region SelectedItem  当前选择的项

        public static readonly DependencyProperty SelectedItemProperty =
          DependencyProperty.Register("SelectedItem", typeof(object), typeof(CheckBoxTree), null);
        /// <summary>  
        /// 当前选择的项  
        /// </summary>  
        public object SelectedItem
        {
            get
            {
                return this.GetValue(SelectedItemProperty);
            }
            set
            {
                this.SetValue(SelectedItemProperty, value);
            }
        }

        #endregion

        #region SelectedValue  当前选择的值

        public static readonly DependencyProperty SelectedValueProperty =
          DependencyProperty.Register("SelectedValue", typeof(object), typeof(CheckBoxTree), new PropertyMetadata(new PropertyChangedCallback(SelectedValuePathPropertyChangedCallBack)));
        /// <summary>  
        /// 当前选择的值  
        /// </summary>  
        public object SelectedValue
        {
            get
            {
                return this.GetValue(SelectedValueProperty);
            }
            set
            {
                this.SetValue(SelectedValueProperty, value);
            }
        }

        /// <summary>
        /// 设置默认值的回调事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="args"></param>
        public static void SelectedValuePathPropertyChangedCallBack(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            if (sender != null)
            {
                CheckBoxTree checkBoxTree = sender as CheckBoxTree;
                checkBoxTree.SetDefaultValue(args.NewValue);
            }
        }
        #endregion

        #region IsRecursionEnabled 设置是否启用递归加载数据源中的项 。需要设置ChildName和ParentName两个属性

        public static readonly DependencyProperty IsRecursionEnabledProperty =
          DependencyProperty.Register("IsRecursionEnabled", typeof(bool), typeof(CheckBoxTree), new PropertyMetadata(new PropertyChangedCallback(IsRecursionEnabledCallBack)));

        /// <summary>  
        /// 设置是否启用递归加载数据源中的项。  
        /// 需要设置ChildMemberPath和ParentMemberPath两个属性，如果这两个属性没有设置，则不启用递归加载。  
        /// </summary>  
        public bool IsRecursionEnabled
        {
            get
            {
                return (bool)this.GetValue(IsRecursionEnabledProperty);
            }
            set
            {
                this.SetValue(IsRecursionEnabledProperty, value);
            }
        }

        public static void IsRecursionEnabledCallBack(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            if (sender != null)
            {
                CheckBoxTree comboBoxTree = sender as CheckBoxTree;

                comboBoxTree.IsRecursionEnabled = (bool)args.NewValue;
            }
        }

        #endregion

        #region ChildMemberPath 递归加载数据源时，实体中的子级属性项

        public static readonly DependencyProperty ChildMemberPathProperty =
          DependencyProperty.Register("ChildMemberPath", typeof(string), typeof(CheckBoxTree), null);
        /// <summary>  
        /// 递归加载数据源时，实体中的子级属性项  
        /// </summary>  
        public string ChildMemberPath
        {
            get
            {
                return (string)this.GetValue(ChildMemberPathProperty);
            }
            set
            {
                this.SetValue(ChildMemberPathProperty, value);
            }
        }

        #endregion

        #region ParentMemberPath 递归加载数据源时，实体中的父级属性项

        public static readonly DependencyProperty ParentMemberPathProperty =
          DependencyProperty.Register("ParentMemberPath", typeof(string), typeof(CheckBoxTree), null);
        /// <summary>  
        /// 递归加载数据源时，实体中的父级属性项  
        /// </summary>  
        public string ParentMemberPath
        {
            get
            {
                return (string)this.GetValue(ParentMemberPathProperty);
            }
            set
            {
                this.SetValue(ParentMemberPathProperty, value);
            }
        }

        #endregion

        #region IsExpandAll 设置TreeView打开时是全部打开状态还是收缩状态 默认为True打开状态
        /// <summary>  
        /// 设置TreeView打开时是全部打开状态还是收缩状态 默认为True打开状态  
        /// </summary>  
        public static readonly DependencyProperty IsExpandAllProperty =
          DependencyProperty.Register("IsExpandAll", typeof(bool), typeof(CheckBoxTree), new PropertyMetadata(true));
        /// <summary>  
        /// 设置TreeView打开时是全部打开状态还是收缩状态 默认为True打开状态  
        /// </summary>  
        public bool IsExpandAll
        {
            get
            {
                return (bool)this.GetValue(IsExpandAllProperty);
            }
            set
            {
                this.SetValue(IsExpandAllProperty, value);
            }
        }

        #endregion

        #region 加载数据源方法

        /// <summary>  
        /// 用列表的方式加载数据源  
        /// </summary>  
        private void LoadTreeViewDataWithList()
        {
            TreeList.Items.Clear();//先清空所有的数据  

            foreach (var item in ItemsSource)
            {
                Type objType = item.GetType();

                //--用反射的方式 获得属性对应的值  
                PropertyInfo displayMemberInfo = objType.GetProperty(this.DisplayMemberPath);
                PropertyInfo selectedValueInfo = objType.GetProperty(this.SelectedValuePath);

                //--当前要显示的文本  
                string displayText = displayMemberInfo.GetValue(item, null).ToString();
                //--当前选择的值  
                string selectedValue = selectedValueInfo.GetValue(item, null).ToString();

                TreeViewItem myitem = new TreeViewItem();       
                myitem.Header = displayText;
                myitem.Tag = selectedValue;
                myitem.ItemContainerStyle = this.Resources["RedItemStyle"] as Style;
                TreeList.Items.Add(myitem);
            }

        }

        /// <summary>  
        /// 用递归加载数据源  
        /// </summary>  
        private void LoadTreeViewDataWithRecursion()
        {
            TreeList.Items.Clear();//先清空所有的数据  

            if (ItemsSource != null)
            {
                //---如果子级和父级属性设置不为空 则开始递归加载数据  
                if (string.IsNullOrEmpty(this.ChildMemberPath) || string.IsNullOrEmpty(this.ParentMemberPath))
                {
                    MessageBox.Show("在【ComboBoxTree】控件中，如果启用了递归方式加载数据，必须设置【ChildMemberPath】和【ParentMemberPath】属性的值。");
                }
                foreach (var item in ItemsSource)
                {
                    Type objType = item.GetType();

                    //--用反射的方式 获得属性对应的值  
                    PropertyInfo displayMemberInfo = objType.GetProperty(this.DisplayMemberPath);
                    PropertyInfo selectedValueInfo = objType.GetProperty(this.SelectedValuePath);
                    PropertyInfo childValueInfo = objType.GetProperty(this.ChildMemberPath);
                    PropertyInfo parentValueInfo = objType.GetProperty(this.ParentMemberPath);

                    //--当前要显示的文本
                    string displayText = displayMemberInfo.GetValue(item, null).ToString();
                    //--当前选择的值  
                    string selectedValue = selectedValueInfo.GetValue(item, null).ToString();
                    //---子级绑定的值  
                    string childValue = childValueInfo.GetValue(item, null).ToString();
                    //--父级绑定的值  
                    string parentValue = parentValueInfo.GetValue(item, null).ToString();

                    if (string.IsNullOrEmpty(childValue) || string.IsNullOrEmpty(parentValue))
                    {
                        return;
                    }
                    if (parentValue == "0")//--所有的父级的值为【0】的数据默认为添加到根节点。  
                    {
                        CheckBoxTreeProperty boxData = new CheckBoxTreeProperty(displayText, selectedValue, childValue, parentValue, true);

                        TreeViewItem myitem = new TreeViewItem();
                        myitem.DataContext = boxData;
                        myitem.Header = displayText;
                        myitem.Tag = selectedValue;
                        myitem.ItemContainerStyle = this.Resources["RedItemStyle"] as Style;
                        this.LoadItems(myitem, ItemsSource);

                        TreeList.Items.Add(myitem);
                    }
                }
            }
        }
        /// <summary>  
        /// 递归加载数据源  
        /// </summary>  
        /// <param name="treeviewitem"></param>  
        /// <param name="mylist"></param>  
        private void LoadItems(TreeViewItem treeviewitem, IEnumerable mylist)
        {
            if (mylist != null)
            {
                foreach (var item in ItemsSource)
                {
                    Type objType = item.GetType();

                    //--用反射的方式 获得属性对应的值  
                    PropertyInfo displayMemberInfo = objType.GetProperty(this.DisplayMemberPath);
                    PropertyInfo selectedValueInfo = objType.GetProperty(this.SelectedValuePath);
                    PropertyInfo childValueInfo = objType.GetProperty(this.ChildMemberPath);
                    PropertyInfo parentValueInfo = objType.GetProperty(this.ParentMemberPath);

                    //--当前要显示的文本  
                    string displayText = displayMemberInfo.GetValue(item, null).ToString();
                    //--当前选择的值  
                    string selectedValue = selectedValueInfo.GetValue(item, null).ToString();
                    //---子级绑定的值  
                    string childValue = childValueInfo.GetValue(item, null).ToString();
                    //--父级绑定的值  
                    string parentValue = parentValueInfo.GetValue(item, null).ToString();

                    if (string.IsNullOrEmpty(childValue) || string.IsNullOrEmpty(parentValue))
                    {
                        return;
                    }
                    if (treeviewitem.Tag.ToString() == parentValue)
                    {
                        CheckBoxTreeProperty boxData = new CheckBoxTreeProperty(displayText, selectedValue, childValue, parentValue, false);

                        TreeViewItem myitem = new TreeViewItem();
                        myitem.Header = displayText;
                        myitem.Tag = selectedValue;
                        myitem.DataContext = boxData;
                        myitem.ItemContainerStyle = this.Resources["RedItemStyle"] as Style;
                        treeviewitem.Items.Add(myitem);
                        //MessageBox.Show(string.Format("{0}:" + tvList.Items.Count.ToString(), "LoadItems"));
                        this.LoadItems(myitem, ItemsSource);
                    }
                }

            }
        }

        private void SetDefaultValue(object defaultValue)
        {
            if (defaultValue != null)
            {
                if (TreeList.Items.Count == 1)
                {
                    MessageBox.Show(string.Format("{0}" + TreeList.Items.Count.ToString(), "SetItem"));
                }
            }
        }
        #endregion

        #region 点击CheckBox后事件处理
        /// <summary>  
        /// TreeView的选择事件  
        /// </summary>  
        /// <param name="sender"></param>  
        /// <param name="e"></param>  
        private void TreeList_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
        }

        ///<summary>
        /// Handle the ItemCheckbox.Click event.
        ///</summary>
        ///<param name="sender">The CheckBox.</param>
        ///<param name="e">Event arguments.</param>
    
        private void ItemCheckbox_Click(object sender, RoutedEventArgs e)
        {
            TreeViewItem item = GetParentTreeViewItem((DependencyObject)sender);
            
            if (item != null)
            {
                CheckBoxTreeProperty itemData = item.DataContext as CheckBoxTreeProperty;
                if (!SelectedDict.ContainsKey(itemData.SelectedValue))
                {
                    SelectedDict.Add(itemData.SelectedValue, itemData.DisplayText);
                }
            }
            if (this.SelectItemEvent != null)
            {
                this.SelectItemEvent(this, new EventArgs());
            }
        }
        #endregion 

        ///<summary>
        /// Gets the parent TreeViewItem of the passed in dependancy object.
        ///</summary>
        ///<param name="item">Item whose parent to wish to find.</param>
        ///<returns>
        /// If item is a TreeViewItem then returns its parent TreeViewItem,
        /// else returns the TreeViewItem containing the item.
        ///</returns>
        private static TreeViewItem GetParentTreeViewItem(DependencyObject item)
        {
            if (item != null)
            {
                DependencyObject parent = VisualTreeHelper.GetParent(item);
                TreeViewItem parentTreeViewItem = parent as TreeViewItem;
                return (parentTreeViewItem != null) ? parentTreeViewItem : GetParentTreeViewItem(parent);
            }
            return null;
        }
    }
}
