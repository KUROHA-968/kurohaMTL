using System.Diagnostics;

namespace KurohaMTL.App;

/// <summary>Captures, reads and translates in the background. Events fire off the UI thread.</summary>
internal sealed class Worker(AppConfig cfg)
{
    private sealed record Target(ScreenRegion Region);

    private readonly SemaphoreSlim _wake = new(0);
    private readonly ChangeDetector _detector = new(cfg.ChangeThreshold, cfg.StableFrames);
    private volatile Target? _target;
    private Target? _choices;
    private volatile bool _auto, _paused, _reset, _newLanguage;
    private int _manual;

    /// <summary>The flag is true when the event is about a choice menu, not the text box.</summary>
    public event Action<string, bool>? Status;
    public event Action<Translation, bool>? Result;

    public bool HasRegion => _target is not null;
    public bool Paused { get => _paused; set => _paused = value; }

    public bool Auto
    {
        get => _auto;
        set { _reset = true; _auto = value; _wake.Release(); }
    }

    public void SetRegion(ScreenRegion r)
    {
        _target = new Target(r);
        _reset = true;
    }

    public void TranslateNow()
    {
        // Repeated presses while a request is running collapse into one.
        if (Interlocked.Exchange(ref _manual, 1) == 0)
            _wake.Release();
    }

    /// <summary>Translates a choice menu once; the saved text box stays as it is.</summary>
    public void TranslateChoices(ScreenRegion r)
    {
        Interlocked.Exchange(ref _choices, new Target(r));
        _wake.Release();
    }

    /// <summary>Call after changing a language in the settings.</summary>
    public void LanguageChanged() => _newLanguage = true;

    public void Start() => Task.Run(LoopAsync);

    private async Task LoopAsync()
    {
        Translator? translator = null;
        WindowsOcr? ocr = null;
        while (true)
        {
            await _wake.WaitAsync(_auto ? cfg.PollIntervalMs : Timeout.Infinite);
            bool manual = Interlocked.Exchange(ref _manual, 0) == 1;
            if (_paused || !(manual || _auto || _choices is not null))
                continue;
            var choices = Interlocked.Exchange(ref _choices, null);
            if ((choices ?? _target) is not { } target)
            {
                if (manual)
                    Status?.Invoke("Select the text box first", false);
                continue;
            }

            try
            {
                if (_newLanguage)
                {
                    _newLanguage = false;
                    translator = null;
                    ocr = null;
                }
                if (choices is not null)
                    await Task.Delay(200); // let the dimmed selection screen disappear first
                if (_reset)
                {
                    _reset = false;
                    _detector.Reset();
                }
                using var frame = ScreenCapture.Grab(target.Region);
                var thumb = ScreenCapture.Thumb(frame);
                if (choices is not null) { }
                else if (manual)
                    _detector.MarkDone(thumb);
                else if (!_detector.Feed(thumb))
                    continue;

                Status?.Invoke("Translating…", choices is not null);
                var clock = Stopwatch.StartNew();
                byte[] png = ScreenCapture.ToPng(frame);
                translator ??= Translator.Create(cfg);
                ocr ??= new WindowsOcr(cfg.SourceLanguage);
                string text = await ocr.ReadAsync(png);
                var result = choices is not null
                    ? await translator.TranslateChoicesAsync(text)
                    : await translator.TranslateTextAsync(text);

                if (result.Text.Length == 0)
                {
                    Status?.Invoke("No text found", choices is not null);
                    continue;
                }
                Result?.Invoke(result, choices is not null);
                Status?.Invoke($"{clock.Elapsed.TotalSeconds:0.0}s", choices is not null);
            }
            catch (Exception e) // one failed line must not stop the translator
            {
                Status?.Invoke("⚠ " + e.Message, choices is not null);
            }
        }
    }
}
