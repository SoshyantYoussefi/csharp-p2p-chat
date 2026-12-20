using ChatApp.ViewModel;
using System.Windows;

namespace ChatApp.View
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();

            var viewModel = new MainViewModel();
            DataContext = viewModel;

            // ViewModel signalerar en Buzz. Fönstret väljer och spelar upp ljudet.
            viewModel.BuzzReceived += (_, _) => System.Media.SystemSounds.Exclamation.Play();

            Loaded += async (_, _) => await viewModel.LoadHistoryAsync();
        }
    }
}
