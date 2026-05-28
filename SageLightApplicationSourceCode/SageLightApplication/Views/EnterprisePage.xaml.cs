using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Models;
using System.Windows.Media;

namespace SageLightApplication.Views
{
    public partial class EnterprisePage : Page
    {
        public EnterprisePage()
        {
            InitializeComponent();
            this.Title = PageStrings.EnterprisePage_Title;
        }

        // 当用户导航到此页面时执行。
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
          
        }

    }
}
