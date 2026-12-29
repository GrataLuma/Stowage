using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Stowage.App.Views;

/// <summary>
/// The buttons at the top right of a window that draws its own frame. Also takes care of what such a window would lose:
/// the snap layouts of Windows 11 above the maximize button, and the correct edges of a maximized window.
/// </summary>
public partial class CaptionButtons : UserControl
{
    public static readonly DependencyProperty IsCloseOnlyProperty =
        DependencyProperty.Register(nameof(IsCloseOnly), typeof(bool), typeof(CaptionButtons));

    private const int WM_NCHITTEST = 0x84;
    private const int WM_NCMOUSEMOVE = 0xA0;
    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int WM_NCLBUTTONUP = 0xA2;
    private const int WM_NCMOUSELEAVE = 0x2A2;
    private const int HTMAXBUTTON = 9;
    private const int SM_CXFRAME = 32;
    private const int SM_CXPADDEDBORDER = 92;
    private const int TME_LEAVE = 0x2;
    private const int TME_NONCLIENT = 0x10;

    private Window? _window;
    private bool _isPressed;

    public CaptionButtons()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    public bool IsCloseOnly
    {
        get => (bool)GetValue(IsCloseOnlyProperty);
        set => SetValue(IsCloseOnlyProperty, value);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_window is null && Window.GetWindow(this) is { } window)
        {
            _window = window;
            ((HwndSource)PresentationSource.FromVisual(window)).AddHook(OnMessage);
            window.StateChanged += (_, _) => UpdateMargin();
            window.DpiChanged += (_, _) => UpdateMargin();
            UpdateMargin();
        }
    }

    /// <summary>The frame of a maximized window lies outside the screen, so keep the content away from it.</summary>
    private void UpdateMargin()
    {
        double margin = 0;
        if (_window!.WindowState == WindowState.Maximized)
        {
            uint dpi = GetDpiForWindow(new WindowInteropHelper(_window).Handle);
            margin = (GetSystemMetricsForDpi(SM_CXFRAME, dpi) + GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi)) * 96.0 / dpi;
        }

        ((FrameworkElement)_window.Content).Margin = new Thickness(margin);
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(_window);

    private void OnMaximize(object sender, RoutedEventArgs e)
    {
        if (_window!.WindowState == WindowState.Maximized)
        {
            SystemCommands.RestoreWindow(_window);
        }
        else
        {
            SystemCommands.MaximizeWindow(_window);
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => SystemCommands.CloseWindow(_window);

    /// <summary>Windows shows the snap layouts only if it knows where the maximize button is. Then the button gets no mouse events.</summary>
    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        switch (message)
        {
            case WM_NCHITTEST when IsOverMaximize(lParam):
                handled = true;
                return HTMAXBUTTON;

            case WM_NCMOUSEMOVE when wParam == HTMAXBUTTON:
                MaximizeButton.Tag = "Hot";
                var tracking = new TRACKMOUSEEVENT { cbSize = Marshal.SizeOf<TRACKMOUSEEVENT>(), dwFlags = TME_LEAVE | TME_NONCLIENT, hwndTrack = window };
                TrackMouseEvent(ref tracking);
                break;

            case WM_NCMOUSEMOVE or WM_NCMOUSELEAVE:
                MaximizeButton.Tag = null;
                _isPressed = false;
                break;

            case WM_NCLBUTTONDOWN when wParam == HTMAXBUTTON:
                _isPressed = true;
                handled = true;
                break;

            case WM_NCLBUTTONUP when wParam == HTMAXBUTTON:
                if (_isPressed)
                {
                    _isPressed = false;
                    OnMaximize(this, new RoutedEventArgs());
                }

                handled = true;
                break;
        }

        return 0;
    }

    private bool IsOverMaximize(nint lParam)
    {
        if (!MaximizeButton.IsVisible)
        {
            return false;
        }

        // Coordinates are negative on a screen to the left of the main one.
        Point position = MaximizeButton.PointFromScreen(new Point((short)(lParam & 0xFFFF), (short)((lParam >> 16) & 0xFFFF)));
        return new Rect(MaximizeButton.RenderSize).Contains(position);
    }

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);

    [DllImport("user32.dll")]
    private static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT tracking);

    [StructLayout(LayoutKind.Sequential)]
    private struct TRACKMOUSEEVENT
    {
        public int cbSize;
        public int dwFlags;
        public nint hwndTrack;
        public int dwHoverTime;
    }
}
