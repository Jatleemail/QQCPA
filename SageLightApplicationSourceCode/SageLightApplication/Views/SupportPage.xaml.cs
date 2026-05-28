using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;

namespace SageLightApplication.Views
{
    public partial class SupportPage : Page
    {
        public SupportPage()
        {
            InitializeComponent();
            this.Title = PageStrings.SupportPage_Title;
        }

        // 当用户导航到此页面时执行。
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
        }

    }
}
