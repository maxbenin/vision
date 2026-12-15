using Avalonia.Controls;

using Vision.App.Services;
using Vision.App.ViewModels;
using Vision.Core.Localization;
using Vision.Core.Settings;

namespace Vision.App.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    /// <summary>Usado pelo app: câmera virtual, webcams e rede de verdade.</summary>
    public MainWindow()
        : this(null)
    {
    }

    /// <param name="services">Nulo para os serviços reais; os testes passam os seus.</param>
    public MainWindow(MainViewModelServices? services)
    {
        InitializeComponent();

        services ??= new MainViewModelServices
        {
            Settings = AppSettings.Load(),
            FilePicker = new AvaloniaFilePickerService(() => this),
        };

        _viewModel = new MainViewModel(services);
        DataContext = _viewModel;
        _viewModel.PreviewUpdated += () => PreviewImage.InvalidateVisual();

        if (_viewModel.StartMinimized || Program.StartMinimizedRequested)
            WindowState = WindowState.Minimized;

        Opened += (_, _) => _viewModel.Start();
        Closed += (_, _) => _viewModel.Dispose();
    }

    internal MainViewModel ViewModel => _viewModel;
}
