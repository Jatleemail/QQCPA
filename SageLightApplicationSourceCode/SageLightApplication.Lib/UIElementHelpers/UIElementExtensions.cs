using System.Windows;
using System.Windows.Media;
using System.Collections.Generic;

namespace SageLightApplication.Lib.Helper
{
    public static class UIElementExtensions
    {
        public static IList<T> ChildrenOfType<T>(this UIElement element) where T : UIElement
        {
            List<T> list = new List<T>();
            if (element != null)
            {
                element.ChildrenOfType<T>(ref list);
            }
            return list;
        }

        private static IList<T> ChildrenOfType<T>(this UIElement element, ref List<T> list) where T : UIElement
        {
            int childrenCount = VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < childrenCount; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(element, i);
                if (child is T)
                {
                    list.Add((T)child);
                }
                if (child is UIElement)
                {
                    ((UIElement)child).ChildrenOfType<T>(ref list);
                }
            }
            return list;
        }

        public static T ParentOfType<T>(this UIElement element) where T : DependencyObject
        {
            if (element == null)
            {
                return default(T);
            }
            DependencyObject parent = VisualTreeHelper.GetParent(element);
            while ((parent != null) && !(parent is T))
            {
                parent = VisualTreeHelper.GetParent(parent);
            }
            return (T)parent;
        }
    }

 

}
