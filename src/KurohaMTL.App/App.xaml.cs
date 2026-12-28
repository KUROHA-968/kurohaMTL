using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace KurohaMTL.App;

/// <summary>Wires the hotkeys, the overlay and the background worker together.</summary>
public partial class App : Application
{
    private static readonly string Folder = AppContext.BaseDirectory;
    private static readonly string StatePath = Path.Combine(Folder, "region.json");
    private static readonly string ConfigPath = Path.Combine(Folder, "config.json");

    private Worker? _worker;
    private OverlayWindow? _overlay; // F8 text box
    private OverlayWindow? _choices; // F7 choice menu, shown only when needed
    private ScreenRegion _choicesRegion;
    private string _lastLine = "";
    private bool _restoreChoices;
    private bool _selecting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try { AppConfig.CreateIfMissing(ConfigPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // read-only folder: use the defaults

        AppConfig cfg;
        (string Name, HotkeyGesture Gesture, Action Action)[] keys;
        try
        {
            cfg = AppConfig.Load(ConfigPath);
            keys =
            [
                (cfg.HotkeyChoices, HotkeyGesture.Parse(cfg.HotkeyChoices), () => PickBox(TranslateChoices)),
                (cfg.HotkeySelectRegion, HotkeyGesture.Parse(cfg.HotkeySelectRegion), () => PickBox(SetTextBox)),
                (cfg.HotkeyTranslate, HotkeyGesture.Parse(cfg.HotkeyTranslate), () => _worker!.TranslateNow()),
                (cfg.HotkeyToggleAuto, HotkeyGesture.Parse(cfg.HotkeyToggleAuto), ToggleAuto),
                (cfg.HotkeyToggleOverlay, HotkeyGesture.Parse(cfg.HotkeyToggleOverlay), ToggleOverlays),
                (cfg.HotkeyQuit, HotkeyGesture.Parse(cfg.HotkeyQuit), Shutdown),
            ];
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or IOException)
        {
            MessageBox.Show(ex.Message, "kurohaMTL: problem in config.json", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        _overlay = new OverlayWindow(cfg);
        MainWindow = _overlay;
        _overlay.SettingsRequested += OpenSettings;
        _choices = new OverlayWindow(cfg, choices: true);
        _choices.SettingsRequested += OpenSettings;
        _overlay.Show();
        _overlay.ShowResult("", $"{cfg.HotkeySelectRegion}: select text box    {cfg.HotkeyTranslate}: translate    " +
                                $"{cfg.HotkeyToggleAuto}: auto mode    {cfg.HotkeyChoices}: choice menu    {cfg.HotkeyQuit}: quit");

        _worker = new Worker(cfg);
        _worker.Status += (s, choices) => Dispatcher.BeginInvoke(() =>
        {
            if (choices)
                _choices.SetStatus("Choices: " + s, false);
            else
                _overlay.SetStatus(s, _worker.Auto);
        });
        _worker.Result += (r, choices) => Dispatcher.BeginInvoke(() => ShowResult(r, choices));

        var taken = keys.Where(k => !_overlay.AddHotkey(k.Gesture, k.Action)).Select(k => k.Name).ToList();
        _overlay.SetStatus(taken.Count > 0
            ? $"⚠ Already used by another program: {string.Join(", ", taken)} (change it in config.json)"
            : "Ready", false);

        if (LoadRegion() is { } saved)
        {
            _worker.SetRegion(saved);
            _overlay.PlaceNear(saved);
        }
        _worker.Start();
    }

    private void OpenSettings()
    {
        try
        {
            AppConfig.CreateIfMissing(ConfigPath);
            Process.Start(new ProcessStartInfo("notepad.exe") { ArgumentList = { ConfigPath } })?.Dispose();
            _overlay!.SetStatus("Save config.json, then restart kurohaMTL", _worker!.Auto);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            _overlay!.SetStatus("⚠ Can't open config.json: " + e.Message, _worker!.Auto);
        }
    }

    private void TranslateChoices(ScreenRegion r)
    {
        _choicesRegion = r;
        _restoreChoices = false;
        _choices!.ShowResult("", "");
        _choices.SetStatus("Choices: Translating…", false);
        _choices.Show();
        _choices.PlaceNear(r);
        _worker!.TranslateChoices(r);
    }

    private void ShowResult(Translation r, bool choices)
    {
        if (choices)
        {
            _choices!.ShowResult(r.Source, r.Display);
            if (_choices.IsVisible && !_choices.Dragged)
                _choices.PlaceNear(_choicesRegion); // it has grown to fit the text
            return;
        }
        _overlay!.ShowResult(r.Source, r.Display);
        if (r.Source != _lastLine) // the story has moved on, so the player has chosen
        {
            _choices!.Hide();
            _restoreChoices = false;
        }
        _lastLine = r.Source;
    }

    private void ToggleOverlays()
    {
        if (_overlay!.IsVisible)
        {
            _restoreChoices = _choices!.IsVisible;
            _overlay.Hide();
            _choices.Hide();
        }
        else
        {
            _overlay.Show();
            if (_restoreChoices)
                _choices!.Show();
        }
    }

    private void ToggleAuto()
    {
        _worker!.Auto = !_worker.Auto;
        _overlay!.SetStatus(_worker.HasRegion ? (_worker.Auto ? "Watching for new text" : "Auto mode off")
                                              : "Select the text box first", _worker.Auto);
    }

    private void SetTextBox(ScreenRegion r)
    {
        _worker!.SetRegion(r);
        _overlay!.PlaceNear(r);
        _overlay.SetStatus("Text box set", _worker.Auto);
        SaveRegion(r);
    }

    private void PickBox(Action<ScreenRegion> onPicked)
    {
        if (_selecting)
            return;
        _selecting = true;
        _worker!.Paused = true; // the dimmed screen must not be read as new text
        var selector = new RegionSelectorWindow();
        selector.Closed += (_, _) =>
        {
            _selecting = false;
            _worker.Paused = false;
            if (selector.Selected is { } r)
                onPicked(r);
        };
        selector.Show();
        selector.Activate();
    }

    private void SaveRegion(ScreenRegion r)
    {
        try { File.WriteAllText(StatePath, JsonSerializer.Serialize(r)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _overlay!.SetStatus("Text box set, but it can't be remembered (folder is read-only)", _worker!.Auto);
        }
    }

    private static ScreenRegion? LoadRegion()
    {
        try
        {
            var r = JsonSerializer.Deserialize<ScreenRegion>(File.ReadAllText(StatePath));
            return r.Width > 0 && r.Height > 0 ? r : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
