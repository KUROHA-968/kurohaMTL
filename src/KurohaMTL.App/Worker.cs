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
    private volatile bool _auto, _paused, _reset;
    private int _manual;

    public event Action<string>? Status;
    public event Action<Translation>? Result;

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
                    Status?.Invoke("Select the text box first");
                continue;
            }

            try
            {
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

                Status?.Invoke("Translating…");
                var clock = Stopwatch.StartNew();
                byte[] png = ScreenCapture.ToPng(frame);
                translator ??= Translator.Create(cfg);
                Translation result;
                if (cfg.OcrEngine == "windows")
                {
                    ocr ??= new WindowsOcr(cfg.SourceLanguage);
                    string text = await ocr.ReadAsync(png);
                    result = choices is not null
                        ? await translator.TranslateChoicesAsync(text, null)
                        : await translator.TranslateTextAsync(text);
                }
                else
                {
                    result = choices is not null
                        ? await translator.TranslateChoicesAsync(null, png)
                        : await translator.TranslateImageAsync(png);
                }

                if (result.Text.Length == 0)
                {
                    Status?.Invoke("No text found");
                    continue;
                }
                Result?.Invoke(result);
                Status?.Invoke($"{clock.Elapsed.TotalSeconds:0.0}s");
            }
            catch (Exception e) // one failed line must not stop the translator
            {
                Status?.Invoke("⚠ " + e.Message);
            }
        }
    }
}
