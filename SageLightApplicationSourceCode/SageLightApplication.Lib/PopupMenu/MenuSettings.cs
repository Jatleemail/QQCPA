using System;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SageLightApplication.Lib.PopupMenu
{
    public static class MenuSettings
    {
        public static void AddItemToMenus(SageLightPopupMenu menu,int itemIndex, string itemTag, string itemTitle, bool isLine, System.Windows.Input.MouseButtonEventHandler handler,string imgPath)
        {
            menu.InsertItem(itemIndex, imgPath, new TextBlock { Tag = itemTag, Text = itemTitle }, null, handler);
            if (isLine)
            {
                menu.InsertItem(1, SageLightPopupMenu.CreateSeperator(itemTag));
            }
        }
    }
}
