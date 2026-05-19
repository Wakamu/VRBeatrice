using System.Drawing;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using VRBeatrice.Core.Ui;

namespace VRBeatrice.Desktop;

public partial class MainWindow : Window
{
    private readonly AppUiCoordinator _app = new();
    private readonly DispatcherTimer _renderTimer;
    private OverlayUiHostActions _hostActions = null!;
    private bool _renderPending;

    public MainWindow()
    {
        InitializeComponent();

        _hostActions = new OverlayUiHostActions(
            () => _app.RaiseQuit(),
            () => WindowState = WindowState.Minimized);

        _app.QuitRequested += Close;
        _app.FrameInvalidated += ScheduleRender;

        _renderTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _renderTimer.Tick += (_, _) => RenderFrame();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);

        _app.Start(new AppUiStartOptions { DesktopMode = true });
        UpdateWindowSize();
        ScheduleRender();
        _renderTimer.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _renderTimer.Stop();
        _app.Dispose();
        base.OnClosed(e);
    }

    private void ScheduleRender()
    {
        _renderPending = true;
        if (!_renderTimer.IsEnabled)
            RenderFrame();
    }

    private void RenderFrame()
    {
        if (!_renderPending)
            return;

        _renderPending = false;

        using var bitmap = _app.RenderFrame(_hostActions);
        UiImage.Source = BitmapSourceHelper.FromBitmap(bitmap);
        UpdateWindowSize();
    }

    private void UpdateWindowSize()
    {
        var (w, h) = _app.CurrentTextureSize;
        if (Math.Abs(Width - (w + 24)) > 1 || Math.Abs(Height - (h + 64)) > 1)
        {
            Width = w + 24;
            Height = h + 64;
        }
    }

    private void UiImage_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var pos = e.GetPosition(UiImage);
        var (w, h) = _app.CurrentTextureSize;

        var imgW = UiImage.ActualWidth;
        var imgH = UiImage.ActualHeight;
        if (imgW < 1 || imgH < 1)
            return;

        var x = (int)Math.Clamp(Math.Round(pos.X * w / imgW), 0, w - 1);
        var y = (int)Math.Clamp(Math.Round(pos.Y * h / imgH), 0, h - 1);
        _app.HandleClick(new System.Drawing.Point(x, y));
        ScheduleRender();
    }

    private void UiImage_OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        _app.ApplyMouseWheel(e.Delta);
        ScheduleRender();
    }
}
