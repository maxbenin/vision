using Avalonia.Controls;
using Avalonia;
using Avalonia.LogicalTree;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;

using Vision.App.ViewModels;
using Vision.App.Views;
using Vision.Core.Effects.Teleport;
using Vision.Core.Engine;
using Vision.Core.Localization;
using Vision.Core.Settings;
using Vision.Core.VirtualCam;
using Vision.Linux.Desktop;
using Vision.Linux.Sources;
using Vision.Linux.VirtualCam;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Vision.App.Tests;

public sealed class MainWindowTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("vision-app-").FullName;

    public void Dispose()
    {
        Loc.SetLanguage("en");
        Directory.Delete(_dir, recursive: true);
    }

    private MainViewModelServices Services(Func<IVirtualCamera>? virtualCamera = null) => new()
    {
        Settings = new AppSettings { Language = "en", UseGpu = false },
        FilePicker = new FakeFilePicker(null),
        Urls = new FakeUrlLauncher(),
        Autostart = new AutostartEntry(Path.Combine(_dir, "config"), "/opt/vision/vision"),
        CreateVirtualCamera = virtualCamera ?? (() => new FakeVirtualCamera()),
        FindCameras = () => [],
        EngineOptions = new VisionEngineOptions { FramesPort = 0, EnableDiscovery = false },
    };

    private static MainWindow Open(MainViewModelServices services)
    {
        var window = new MainWindow(services);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        window.FindControl<T>(name) ?? throw new InvalidOperationException($"{name} não encontrado");

    private static async Task Until(Func<bool> condition, int timeoutMs = 20_000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > deadline)
                throw new TimeoutException("A condição não foi atingida a tempo.");
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();
        }
    }

    [AvaloniaFact]
    public void Opens_WithoutVirtualCamera_ShowsHowToLoadTheModule()
    {
        var window = Open(Services(() => throw new VirtualCameraException("/dev/video10 não existe")));
        try
        {
            Assert.Equal("Vision", window.Title);
            var pill = Find<TextBlock>(window, "VirtualCameraText");
            var expected = File.Exists(V4l2LoopbackCamera.DefaultDevice)
                ? Loc.T("VirtualCam.Error", "/dev/video10 não existe")
                : Loc.T("VirtualCam.Missing");
            Assert.Equal(expected, pill.Text);
            Assert.DoesNotContain("active", Find<Border>(window, "VirtualCameraPill").Classes);
            Assert.False(window.ViewModel.IsVirtualCameraActive);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Opens_WithVirtualCamera_AndPhoneAsSource()
    {
        var window = Open(Services());
        try
        {
            Assert.Equal(Loc.T("VirtualCam.Active"), Find<TextBlock>(window, "VirtualCameraText").Text);
            Assert.Contains("active", Find<Border>(window, "VirtualCameraPill").Classes);
            var combo = Find<ComboBox>(window, "SourceCombo");
            Assert.Equal(Loc.T("Source.Phone"), ((Vision.Core.Sources.VideoSourceItem)combo.SelectedItem!).Name);
            Assert.False(Find<Border>(window, "SidePanel").IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RailButtons_OpenOneSidePanelAtATime()
    {
        var window = Open(Services());
        try
        {
            // Clique de verdade com o mouse (sem tela), no meio do botão.
            void Click(string name)
            {
                var button = Find<Button>(window, name);
                var center = button.TranslatePoint(new Avalonia.Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
                window.MouseDown(center, Avalonia.Input.MouseButton.Left);
                window.MouseUp(center, Avalonia.Input.MouseButton.Left);
            }

            Click("HelpButton");
            Dispatcher.UIThread.RunJobs();
            Assert.True(Find<Border>(window, "SidePanel").IsVisible);
            Assert.True(Find<ScrollViewer>(window, "HelpPanel").IsVisible);
            Assert.False(Find<DockPanel>(window, "SettingsPanel").IsVisible);
            Assert.Contains("checked", Find<Button>(window, "HelpButton").Classes);

            Click("TeleportPanelButton");
            Dispatcher.UIThread.RunJobs();
            Assert.False(Find<ScrollViewer>(window, "HelpPanel").IsVisible);
            Assert.True(Find<DockPanel>(window, "TeleportPanel").IsVisible);
            Assert.DoesNotContain("checked", Find<Button>(window, "HelpButton").Classes);
            Assert.Equal(13, Find<ListBox>(window, "StyleList").ItemCount);

            Click("TeleportPanelButton");
            Dispatcher.UIThread.RunJobs();
            Assert.False(Find<Border>(window, "SidePanel").IsVisible);
            Assert.DoesNotContain("checked", Find<Button>(window, "TeleportPanelButton").Classes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void ChangingLanguage_TranslatesTheWindowAtOnce()
    {
        var window = Open(Services());
        try
        {
            window.ViewModel.ActivePanel = "Settings";
            Dispatcher.UIThread.RunJobs();
            var title = window.GetLogicalDescendants().OfType<TextBlock>().First(t => t.Text == "Settings");

            var combo = Find<ComboBox>(window, "LanguageCombo");
            combo.SelectedIndex = 1 + Loc.Languages.ToList().FindIndex(l => l.Code == "pt");
            Dispatcher.UIThread.RunJobs();

            Assert.Equal("pt", window.ViewModel.LanguageIndex > 0 ? Loc.Languages[window.ViewModel.LanguageIndex - 1].Code : null);
            Assert.Equal("Configurações", title.Text);
            Assert.Equal("Câmera virtual pronta", Find<TextBlock>(window, "VirtualCameraText").Text);
            Assert.Equal(Loc.T("Source.Phone"), ((Vision.Core.Sources.VideoSourceItem)Find<ComboBox>(window, "SourceCombo").SelectedItem!).Name);
        }
        finally
        {
            window.Close();
            Loc.SetLanguage("en");
        }
    }

    [AvaloniaFact]
    public async Task Teleport_IsOnlyEnabledWithABackground()
    {
        var window = Open(Services());
        try
        {
            var vm = window.ViewModel;
            var button = Find<Button>(window, "TeleportButton");
            Assert.False(button.IsEffectivelyEnabled);
            Assert.Equal(Loc.T("Teleport.HintNeedsBackground"), ToolTip.GetTip(button));

            var tile = vm.Backgrounds.Items.First(t => !t.IsNone && !t.IsVideo);
            vm.Backgrounds.SelectedItem = tile;
            await vm.Backgrounds.Pending;
            await Until(() => vm.Backgrounds.IsActive);
            Dispatcher.UIThread.RunJobs();

            Assert.True(button.IsEffectivelyEnabled, vm.Status);
            Assert.Equal(Loc.T("Teleport.HintReady"), ToolTip.GetTip(button));

            // A tecla T faz sumir, como no app do Windows.
            window.KeyPressQwerty(Avalonia.Input.PhysicalKey.T, Avalonia.Input.RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(TeleportEffect.State.Vanishing, vm.TeleportState);

            vm.Backgrounds.SelectedItem = vm.Backgrounds.Items.First(t => t.IsNone);
            await vm.Backgrounds.Pending;
            await Until(() => !vm.Backgrounds.IsActive);
            Dispatcher.UIThread.RunJobs();
            Assert.False(button.IsEffectivelyEnabled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void StartWithSystem_WritesAndRemovesTheAutostartEntry()
    {
        var services = Services();
        var window = Open(services);
        try
        {
            window.ViewModel.ActivePanel = "Settings";
            Dispatcher.UIThread.RunJobs();
            var box = Find<CheckBox>(window, "StartWithSystemBox");
            Assert.False(box.IsChecked);

            box.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            var file = services.Autostart.FilePath;
            Assert.True(File.Exists(file));
            Assert.Contains("Exec=/opt/vision/vision --minimized", File.ReadAllText(file));
            Assert.True(services.Autostart.IsEnabled);

            box.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Assert.False(File.Exists(file));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void CheckNow_OpensTheReleasesPage()
    {
        var services = Services();
        var window = Open(services);
        try
        {
            window.ViewModel.ActivePanel = "Settings";
            Dispatcher.UIThread.RunJobs();
            var button = Find<Button>(window, "CheckUpdatesButton");
            Assert.True(button.IsVisible);
            button.Command!.Execute(button.CommandParameter);
            Assert.Equal(["https://github.com/maxbenin/vision/releases"], ((FakeUrlLauncher)services.Urls).Opened);
            Assert.StartsWith("Version ", window.ViewModel.UpdatesInfo.Name);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task AddBackground_ImportsTheChosenFile()
    {
        var image = Path.Combine(_dir, "praia.png");
        using (var mat = new OpenCvSharp.Mat(360, 640, OpenCvSharp.MatType.CV_8UC3, new OpenCvSharp.Scalar(200, 120, 30)))
            OpenCvSharp.Cv2.ImWrite(image, mat);

        var services = Services() with { FilePicker = new FakeFilePicker(image) };
        var window = Open(services);
        try
        {
            var vm = window.ViewModel;
            int before = vm.Backgrounds.Items.Count;
            await vm.Backgrounds.AddCommand.ExecuteAsync(null);
            await vm.Backgrounds.Pending;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(before + 1, vm.Backgrounds.Items.Count);
            Assert.Equal("praia", vm.Backgrounds.SelectedItem!.Name);
            Assert.NotNull(vm.Backgrounds.SelectedItem.Thumbnail);
            var patterns = ((FakeFilePicker)services.FilePicker).LastPatterns!;
            Assert.Contains("*.png", patterns);
            Assert.Contains("*.mp4", patterns);
            Assert.True(vm.Backgrounds.IsActive, vm.Status);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task Webcam_IsDrawnInThePreview()
    {
        var services = Services() with
        {
            Settings = new AppSettings { Language = "en", UseGpu = false, LastSource = "/dev/fake0", MirrorCameras = false },
            FindCameras = () => [new V4l2CameraInfo("/dev/fake0", "/dev/fake0", "Webcam de teste", "fake")],
            CreateCamera = _ => new FakeWebcam(),
        };
        var window = Open(services);
        try
        {
            var vm = window.ViewModel;
            int updates = 0;
            vm.PreviewUpdated += () => updates++;
            await Until(() => updates >= 3);

            Assert.True(vm.IsSourceConnected);
            Assert.Equal("Webcam de teste", ((Vision.Core.Sources.VideoSourceItem)Find<ComboBox>(window, "SourceCombo").SelectedItem!).Name);

            using (var fb = vm.Preview.Lock())
            {
                // Centro da prévia: o círculo laranja da webcam de mentira (B=60, G=200, R=255), não preto.
                int offset = (fb.Size.Height / 2) * fb.RowBytes + (fb.Size.Width / 2) * 4;
                var pixel = new byte[4];
                System.Runtime.InteropServices.Marshal.Copy(fb.Address + offset, pixel, 0, 4);
                Assert.InRange(pixel[2], 200, 255);
                Assert.InRange(pixel[1], 150, 240);
            }

            // Captura de tela para a documentação, quando pedida.
            if (Environment.GetEnvironmentVariable("VISION_SCREENSHOT") is { Length: > 0 } path)
            {
                vm.ActivePanel = "Teleport";
                Dispatcher.UIThread.RunJobs();
                await Task.Delay(200);
                Dispatcher.UIThread.RunJobs();
                window.CaptureRenderedFrame()?.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }

            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            Assert.Equal(1100, frame!.PixelSize.Width);
        }
        finally
        {
            window.Close();
        }
    }
}
