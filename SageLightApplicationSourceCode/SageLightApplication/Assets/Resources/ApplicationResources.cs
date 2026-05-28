namespace SageLightApplication.Assets.Resources
{
    using System;
    using System.ComponentModel;
    using System.Globalization;
    using System.Windows.Browser;

    /// <summary>
    /// 将访问包装为强类型资源类，以便将控件属性绑定到 XAML 中的资源字符串。
    /// </summary>
    public sealed class ApplicationResources
    {
        private static readonly ApplicationStrings applicationStrings = new ApplicationStrings();
        private static readonly PageStrings pageStrings = new PageStrings();
        private static readonly ControlStrings controlStrings = new ControlStrings();
        private static readonly WindowStrings windowStrings = new WindowStrings();
        private static readonly OtherStrings otherStrings = new OtherStrings();

        /// <summary>
        /// 获取系统级信息
        /// </summary>
        public ApplicationStrings ApplicationStrings
        {
            get { return applicationStrings; }
        }

        /// <summary>
        /// 获取页面级信息
        /// </summary>
        public PageStrings PageStrings
        {
            get { return pageStrings; }
        }

        /// <summary>
        /// 获取控件级信息
        /// </summary>
        public ControlStrings ControlStrings
        {
            get { return controlStrings; }
        }

        /// <summary>
        /// 获取窗口级信息
        /// </summary>
        public WindowStrings WindowStrings
        {
            get { return windowStrings; }
        }

        /// <summary>
        /// 获得其他信息
        /// </summary>
        public OtherStrings OtherStrings
        {
            get { return otherStrings; }
        }
    }
}
