using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AzrngTools.Views
{
    public partial class OverviewPageView : ViewControlBase
    {
        public OverviewPageView()
        {
            InitializeComponent();
        }

        private void OnSearchButtonClick(object? sender, RoutedEventArgs e)
        {
            if (TopLevel.GetTopLevel(this) is MainWindow window)
            {
                window.FocusSidebarSearch();
            }
        }
    }
}
