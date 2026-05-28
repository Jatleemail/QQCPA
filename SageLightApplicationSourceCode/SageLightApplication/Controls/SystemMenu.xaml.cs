using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.ComponentModel;
using SageLightApplication.Views;
using System.Windows.Media;
using SageLightApplication.Models;
using System.Collections.ObjectModel;
using System.Collections;

namespace SageLightApplication.Controls
{
    public partial class SystemMenu : UserControl
    {
        private SystemDomainContext _sdc = new SystemDomainContext();
        public delegate void SelectedMenuChanged(object sender, RoutedPropertyChangedEventArgs<object> e);
        public event SelectedMenuChanged SelectedMenuChangedEvent;
        //储存所有模块信息
        static List<Sys_Module> _allSystemModule;
        public static List<Sys_Module> AllSystemModule
        {
            get
            {
                return _allSystemModule;
            }
        }

        public SystemMenu()
        {
            InitializeComponent();
        }

        public void RefreshSystemMenu()
        {
            if (DesignerProperties.IsInDesignTool) return;
            if (WebContext.Current.User.IsAuthenticated)
            {
                var query = _sdc.Load(_sdc.GetSystemMenuQuery(WebContext.Current.User.UserRoles));
                query.Completed += new EventHandler(Query_Completed);
            }
            else
            {
                MenuTree.ItemsSource = null;
            }
        }

        /// <summary>
        /// 获取系统菜单的数据
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void MenuTree_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshSystemMenu();
        }

        /// <summary>
        /// 处理系统菜单的数据
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Sys_Module> result = (LoadOperation<Sys_Module>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    _allSystemModule = new List<Sys_Module>(result.Entities);
                    MenuTree.SelectedValuePath = "ModuleID";
                    MenuTree.ItemsSource = Models.SystemMenuModel.InitSystemMenuData(_allSystemModule);
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        

        //查找树状图里所有textblock
        private void getTextBlocks(UIElement parent, List<TextBlock> items)
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            if (count > 0)
            {
                for (int i = 0; i < count; i++)
                {
                    UIElement child = VisualTreeHelper.GetChild(parent, i) as UIElement;
                    if (child.GetType() == typeof(TextBlock))
                    {
                        items.Add(child as TextBlock);
                    }
                    getTextBlocks(child, items);
                }
            }
        }

        //找到树形目录里对应item的path
        private List<object> treeViewFindPath(object item, ICollection parentData)
        {
            List<object> tempitem = new List<object>();

            foreach (object result in parentData)
            {

                if (result.Equals(item))
                {
                    tempitem.Add(result);
                    break;
                }
                SystemMenuModel tempresult = (SystemMenuModel)result;
                if (tempresult.SubMenus != null)
                {
                    if (tempresult.SubMenus.Count >= 1)
                    {
                        tempitem = treeViewFindPath(item, tempresult.SubMenus);
                        if (tempitem.Count >= 1)
                        {
                            tempitem.Add(result);
                            break;
                        }
                    }
                }

            }

            return tempitem;

        }

        #region 事件处理
        /// <summary>
        /// 触发更改菜单事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void MenuTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            TreeView tempTV = (TreeView)sender;
            if (tempTV != null)
            {
                List<TextBlock> temptbs = new List<TextBlock>();
                getTextBlocks(tempTV, temptbs);
                SystemMenuModel tempsmm = (SystemMenuModel)tempTV.SelectedItem;
                //if (tempTV.SelectedItem != null)
                //{
                //    List<object> tempep = treeViewFindPath(tempsmm, tempTV.Items);
                //    tempep.Reverse();
                //    tempTV.ExpandPath(tempep);
                //}
                foreach (TextBlock tempTB in temptbs)
                {
                    if (tempTB.Tag.Equals(tempsmm.ModuleID))
                    {
                        tempTB.Foreground = (Brush)Application.Current.Resources["WhiteBrush"];
                    }
                    else
                    {
                        tempTB.Foreground = (Brush)Application.Current.Resources["TextBrush"];
                    }
                }

            }

            if (SelectedMenuChangedEvent != null)
            {
                SelectedMenuChangedEvent(sender, e);
            }

        }
       //单击(展示/收回)Treeview菜单事件
        private void MenuTree_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            Collection<SystemMenuModel> tempsmw = (Collection<SystemMenuModel>)MenuTree.ItemsSource;
            int currentIndex = -1;
            int selectIndex = -1;
            TreeView tempTV = (TreeView)sender;
            if (tempTV != null)
            {
                SystemMenuModel tempsmm = (SystemMenuModel)tempTV.SelectedItem;
                if (tempTV.SelectedItem != null)
                {
                    foreach (SystemMenuModel temp in tempsmw)
                    {
                        selectIndex++;
                        if (tempTV.SelectedItem.Equals(temp))
                        {
                            currentIndex = selectIndex;
                            break;
                        }
                    }
                }
                if (currentIndex != -1)
                {
                    if (this.MenuTree.ItemContainerGenerator.ContainerFromIndex(currentIndex) != null)
                    {

                        TreeViewItem item = (TreeViewItem)MenuTree.ItemContainerGenerator.ContainerFromIndex(currentIndex);

                        if (item.IsExpanded == false)
                        {
                            item.IsExpanded = true;
                        }
                        else
                        {
                            item.IsExpanded = false;
                        }
                    }
                }
            }
        }
        #endregion
       
    }
}