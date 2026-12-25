using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

namespace KurohaMTL.App;

/// <summary>Dims every monitor and lets the player drag a box around the game's text.</summary>
public partial class RegionSelectorWindow : Window
{
    private Point _startLocal;          // for drawing, in WPF units
    private Native.Point _startScreen;  // for the result, in physical pixels
    private bool _dragging;

    public ScreenRegion? Selected { get; private set; }

    public RegionSelectorWindow()
    {
        InitializeComponent();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        MouseRightButtonDown += (_, _) => Close();
        MouseLeftButtonDown += OnDown;
        MouseMove += OnDrag;
        MouseLeftButtonUp += OnUp;
        Loaded += (_, _) => Native.SetBounds(new WindowInteropHelper(this).Handle, Native.VirtualScreen());
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        _startLocal = e.GetPosition(Area);
        Native.GetCursorPos(out _startScreen);
        _dragging = true;
        CaptureMouse();
        Box.Visibility = Visibility.Visible;
        OnDrag(sender, e);
    }

    private void OnDrag(object sender, MouseEventArgs e)
    {
        if (!_dragging)
            return;
        var rect = new Rect(_startLocal, e.GetPosition(Area));
        Canvas.SetLeft(Box, rect.Left);
        Canvas.SetTop(Box, rect.Top);
        Box.Width = rect.Width;
        Box.Height = rect.Height;
    }

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
            return;
        _dragging = false;
        ReleaseMouseCapture();
        Native.GetCursorPos(out var end);
        int w = Math.Abs(end.X - _startScreen.X), h = Math.Abs(end.Y - _startScreen.Y);
        if (w >= 10 && h >= 10)
            Selected = new ScreenRegion(Math.Min(end.X, _startScreen.X), Math.Min(end.Y, _startScreen.Y), w, h);
        Close();
    }
}
