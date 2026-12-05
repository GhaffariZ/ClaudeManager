using Avalonia.Controls;
using ClaudeManager.ViewModels;

namespace ClaudeManager.Views;

public partial class MainWindow : Window
{
    public MainWindow() : this(new MainViewModel())
    {
    }

    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
