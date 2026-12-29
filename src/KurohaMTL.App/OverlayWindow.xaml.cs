using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace KurohaMTL.App;

/// <summary>Always-on-top translation box. The main one also receives the global hotkeys.</summary>
public partial class OverlayWindow : Window
{
    private readonly bool _showOriginal, _isChoices;
    private readonly Dictionary<int, Action> _hotkeys = new();
    private IntPtr _hwnd;

    public event Action? SettingsRequested;
    public event Action<string>? SourcePicked, TargetPicked;
    /// <summary>True when the right-click menu opens, false when it closes.</summary>
    public event Action<bool>? MenuToggled;

    /// <summary>True if the user has moved the window since it was last placed.</summary>
    public bool Dragged { get; private set; }

    public OverlayWindow(AppConfig cfg, bool choices = false)
    {
        InitializeComponent();
        _isChoices = choices;
        HideItem.Visibility = choices ? Visibility.Visible : Visibility.Collapsed;
        _showOriginal = cfg.ShowOriginal;
        Width = cfg.OverlayWidth;
        Backdrop.Opacity = Math.Clamp(cfg.OverlayOpacity, 0.05, 1);
        FontFamily = new FontFamily(cfg.FontFamily);
        TranslationText.FontSize = cfg.FontSize;
        OriginalText.FontSize = Math.Max(10, cfg.FontSize - 4);
        ContextMenu!.Opened += (_, _) =>
        {
            FillLanguages(SourceMenu, LanguageCodes.Sources, cfg.SourceLanguage, l => SourcePicked?.Invoke(l));
            FillLanguages(TargetMenu, LanguageCodes.Targets, cfg.TargetLanguage, l => TargetPicked?.Invoke(l));
            MenuToggled?.Invoke(true);
        };
        ContextMenu.Closed += (_, _) => MenuToggled?.Invoke(false);
        MouseLeftButtonDown += (_, e) => 
        {
            if (e.ButtonState != MouseButtonState.Pressed)
                return;
            double left = Left, top = Top;
            DragMove();
            Dragged |= Left != left || Top != top;
        };
    }

    private static void FillLanguages(MenuItem menu, string[] languages, string current, Action<string> picked)
    {
        string? code = LanguageCodes.Find(current);
        if (!languages.Any(l => LanguageCodes.Find(l) == code))
            languages = [current, .. languages]; // set by hand in config.json
        menu.Items.Clear();
        foreach (string language in languages)
        {
            var item = new MenuItem { Header = language, IsChecked = LanguageCodes.Find(language) == code };
            item.Click += (_, _) => picked(language);
            menu.Items.Add(item);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        // Clicking the overlay must not take keyboard focus away from the game.
        Native.SetWindowLong(_hwnd, Native.GwlExStyle,
            Native.GetWindowLong(_hwnd, Native.GwlExStyle) | Native.WsExNoActivate | Native.WsExToolWindow);
        // Leave the overlay out of screen captures so it can't translate itself (Windows 10 2004+).
        Native.SetWindowDisplayAffinity(_hwnd, Native.WdaExcludeFromCapture);
        HwndSource.FromHwnd(_hwnd)!.AddHook(WndProc);
    }

    /// <summary>Returns false if another program already owns the hotkey.</summary>
    public bool AddHotkey(HotkeyGesture g, Action action)
    {
        int id = _hotkeys.Count + 1;
        if (!Native.RegisterHotKey(_hwnd, id, g.Modifiers, g.VirtualKey))
            return false;
        _hotkeys[id] = action;
        return true;
    }

    public void SetStatus(string text, bool auto) => StatusText.Text = auto ? "[AUTO] " + text : text;

    public void ShowResult(string original, string translation)
    {
        OriginalText.Text = original;
        OriginalText.Visibility = _showOriginal && original.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        TranslationText.Text = translation;
    }

    /// <summary>Just below the text box, or above it when there is no room below.</summary>
    public void PlaceNear(ScreenRegion r)
    {
        const int gap = 8;
        UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(this);
        int width = (int)(ActualWidth * dpi.DpiScaleX), height = (int)(ActualHeight * dpi.DpiScaleY);
        var screen = Native.VirtualScreen();
        int y = r.Top + r.Height + gap;
        if (y + height > screen.Top + screen.Height)
            y = Math.Max(screen.Top, r.Top - height - gap);
        int x = Math.Max(screen.Left, Math.Min(r.Left, screen.Left + screen.Width - width));
        Native.Move(_hwnd, x, y);
        Dragged = false;
    }

    private void OnSettings(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();

    private void OnHide(object sender, RoutedEventArgs e) => Hide();

    private void OnQuit(object sender, RoutedEventArgs e) => Application.Current.Shutdown();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_isChoices) // a closed window can't be shown again; quitting ignores this
        {
            e.Cancel = true;
            Hide();
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        foreach (int id in _hotkeys.Keys)
            Native.UnregisterHotKey(_hwnd, id);
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WmHotkey && _hotkeys.TryGetValue((int)wParam, out var action))
        {
            handled = true;
            action();
        }
        return IntPtr.Zero;
    }
}
