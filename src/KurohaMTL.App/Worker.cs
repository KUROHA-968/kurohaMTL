using System.Diagnostics;

namespace KurohaMTL.App;

/// <summary>Captures, reads and translates in the background. Events fire off the UI thread.</summary>
internal sealed class Worker(AppConfig cfg)
{
    private sealed record Target(ScreenRegion Region);

    private readonly SemaphoreSlim _wake = new(0);
    private readonly ChangeDetector _detector = new(cfg.ChangeThreshold, cfg.StableFrames);
    private volatile Target? _target;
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

    public void Start() => Task.Run(LoopAsync);

    private async Task LoopAsync()
    {
        Translator? translator = null;
        WindowsOcr? ocr = null;
        while (true)
        {
            await _wake.WaitAsync(_auto ? cfg.PollIntervalMs : Timeout.Infinite);
            bool manual = Interlocked.Exchange(ref _manual, 0) == 1;
            if (_paused || !(manual || _auto))
                continue;
            if (_target is not { } target)
            {
                if (manual)
                    Status?.Invoke("Select the text box first");
                continue;
            }

            try
            {
                if (_reset)
                {
                    _reset = false;
                    _detector.Reset();
                }
                using var frame = ScreenCapture.Grab(target.Region);
                var thumb = ScreenCapture.Thumb(frame);
                if (manual)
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
                    result = await translator.TranslateTextAsync(await ocr.ReadAsync(png));
                }
                else
                {
                    result = await translator.TranslateImageAsync(png);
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
