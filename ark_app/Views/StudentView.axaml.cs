using ark_app.Services;
using ark_app.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace ark_app.Views
{
    public partial class StudentView : UserControl
    {
        public StudentView()
        {
            InitializeComponent();
        }

        private void OnBackClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            var mainWindow = TopLevel.GetTopLevel(this) as MainWindow;
            if (mainWindow == null) return;

            var loginVm = new LoginViewModel(new ApiClient());
            var loginView = new LoginView { DataContext = loginVm };

            // СТРОГО ТОЛЬКО MainContent.Content!
            mainWindow.MainContent.Content = loginView;

            mainWindow.WindowState = WindowState.Normal;
            mainWindow.Width = 900;
            mainWindow.Height = 560;
        }
    }
}