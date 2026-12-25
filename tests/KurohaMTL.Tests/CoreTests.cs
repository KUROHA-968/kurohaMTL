using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Anthropic;
using KurohaMTL;

namespace KurohaMTL.Tests;

public class ChangeDetectorTests
{
    private static Thumbnail Frame(int filled) =>
        new(10, 10, Enumerable.Range(0, 100).Select(i => i < filled ? (byte)255 : (byte)0).ToArray());

    [Fact]
    public void WaitsForTextToSettleAndFiresOnce()
    {
        var d = new ChangeDetector(3, 2);
        foreach (int w in new[] { 10, 20, 30, 40 })
            Assert.False(d.Feed(Frame(w))); // typewriter text still growing
        Assert.Equal(new[] { false, false, true, false, false },
            Enumerable.Range(0, 5).Select(_ => d.Feed(Frame(60))).ToArray());
        Assert.Equal(new[] { false, false, true },
            Enumerable.Range(0, 3).Select(_ => d.Feed(Frame(15))).ToArray());
    }

    [Fact]
    public void NoticesShortLineWithDefaultSettings()
    {
        // 1% of the box changes: far too little to move an average, but real text.
        var d = new ChangeDetector();
        for (int i = 0; i < 5; i++) d.Feed(Frame(0));
        Assert.Contains(true, Enumerable.Range(0, 4).Select(_ => d.Feed(Frame(1))).ToArray());
    }

    [Fact]
    public void SkipsFrameTranslatedByHand()
    {
        var d = new ChangeDetector(3, 1);
        d.MarkDone(Frame(50));
        Assert.All(Enumerable.Range(0, 3), _ => Assert.False(d.Feed(Frame(50))));
    }
}

public class HotkeyTests
{
    [Theory]
    [InlineData("F9", 0x4000u, 0x78u)]
    [InlineData("ctrl + shift + q", 0x4006u, 0x51u)]
    [InlineData("Alt+1", 0x4001u, 0x31u)]
    public void Parses(string s, uint mods, uint vk) => Assert.Equal(new HotkeyGesture(mods, vk), HotkeyGesture.Parse(s));

    [Theory]
    [InlineData("")]
    [InlineData("Ctrl+")]
    [InlineData("F99")]
    [InlineData("A+B")]
    public void RejectsBadInput(string s) => Assert.Throws<FormatException>(() => HotkeyGesture.Parse(s));
}

public class ConfigTests
{
    private static string Write(string json)
    {
        string p = Path.GetTempFileName();
        File.WriteAllText(p, json);
        return p;
    }

    [Fact]
    public void ExampleConfigLoads()
    {
        var cfg = AppConfig.Load(Path.Combine(AppContext.BaseDirectory, "config.example.json"));
        Assert.Equal("Japanese", cfg.SourceLanguage);
        Assert.Equal("English", cfg.TargetLanguage);
        Assert.Equal("Aoi", cfg.Glossary["葵"]);
        foreach (var h in new[] { cfg.HotkeySelectRegion, cfg.HotkeyTranslate, cfg.HotkeyToggleAuto, cfg.HotkeyToggleOverlay, cfg.HotkeyQuit })
            HotkeyGesture.Parse(h);
    }

    [Theory]
    [InlineData("{\"modle\": \"x\"}")]
    [InlineData("{\"effort\": \"fast\"}")]
    [InlineData("{\"ocr_engine\": \"magic\"}")]
    [InlineData("{\"translator\": \"magic\"}")]
    [InlineData("{\"ocr_engine\": \"claude\"}")]
    [InlineData("{\"ollama_url\": \"localhost\"}")]
    [InlineData("{ nope")]
    public void BadConfigIsRejected(string json) => Assert.Throws<InvalidDataException>(() => AppConfig.Load(Write(json)));

    [Fact]
    public void MissingFileGivesDefaults() => Assert.Equal("claude-opus-5-6", AppConfig.Load("/no/such/file").Model);
}

/// <summary>Minimal stand-in for the Claude API: returns queued replies, records request bodies.</summary>
public sealed class StubApi : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Queue<(int Status, string Stop, object? Payload)> _replies;
    public List<JsonElement> Requests { get; } = [];
    public AnthropicClient Client { get; }
    public string Url { get; }
    private readonly bool _ollama;

    public StubApi(params (int, string, object?)[] replies) : this(false, replies) { }

    public StubApi(bool ollama, params (int, string, object?)[] replies)
    {
        _ollama = ollama;
        _replies = new(replies);
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        string url = Url = $"http://localhost:{port}";
        _listener.Prefixes.Add(url + "/");
        _listener.Start();
        Client = new AnthropicClient { ApiKey = "test", BaseUrl = url, MaxRetries = 0 };
        _ = Task.Run(Serve);
    }

    private async Task Serve()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { return; }
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
                Requests.Add(JsonDocument.Parse(await reader.ReadToEndAsync()).RootElement);
            var (status, stop, payload) = _replies.Dequeue();
            object body = _ollama ? new { message = new { role = "assistant", content = payload as string ?? JsonSerializer.Serialize(payload) } } : status == 200
                ? new
                {
                    id = "msg_1", type = "message", role = "assistant", model = "claude-opus-5-6",
                    content = payload is null ? Array.Empty<object>() :
                    [
                        new { type = "thinking", thinking = "", signature = "s" },
                        new { type = "text", text = JsonSerializer.Serialize(payload) },
                    ],
                    stop_reason = stop, stop_sequence = (string?)null,
                    usage = new { input_tokens = 1, output_tokens = 1 },
                }
                : new { type = "error", error = new { type = stop, message = "nope" } };
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(body);
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json";
            await ctx.Response.OutputStream.WriteAsync(bytes);
            ctx.Response.Close();
        }
    }

    public void Dispose() => _listener.Close();
}

public class TranslatorTests
{
    private static object Reply(string speaker, string source, string translation) => new { speaker, source, translation };

    [Fact]
    public async Task SendsExpectedRequestThenCachesAndAddsContext()
    {
        using var api = new StubApi((200, "end_turn", Reply("Aoi", "おはよう！", "Morning!")),
                                    (200, "end_turn", Reply("", "行こう", "Let's go.")));
        var t = new ClaudeTranslator(new AppConfig { Glossary = new() { ["勇者"] = "Hero" } }, api.Client);

        var first = await t.TranslateTextAsync("おはよう！");
        Assert.Equal("Aoi: Morning!", first.Display);
        var req = api.Requests[0];
        Assert.Equal("claude-opus-5-6", req.GetProperty("model").GetString());
        Assert.Equal("default", req.GetProperty("fallbacks").GetString());
        Assert.Equal("low", req.GetProperty("output_config").GetProperty("effort").GetString());
        Assert.Equal("json_schema", req.GetProperty("output_config").GetProperty("format").GetProperty("type").GetString());
        Assert.Contains("勇者 = Hero", req.GetProperty("system")[0].GetProperty("text").GetString());

        Assert.Same(first, await t.TranslateTextAsync("おはよう！"));
        Assert.Single(api.Requests);

        await t.TranslateTextAsync("行こう");
        string text = api.Requests[1].GetProperty("messages")[0].GetProperty("content")[0].GetProperty("text").GetString()!;
        Assert.Contains("Aoi: Morning!", text);
    }

    [Fact]
    public async Task SendsImageAsPng()
    {
        using var api = new StubApi((200, "end_turn", Reply("", "はい", "Yes.")));
        var r = await new ClaudeTranslator(new AppConfig(), api.Client).TranslateImageAsync([1, 2, 3]);
        Assert.Equal("Yes.", r.Text);
        var block = api.Requests[0].GetProperty("messages")[0].GetProperty("content")[0];
        Assert.Equal("image", block.GetProperty("type").GetString());
        Assert.Equal("image/png", block.GetProperty("source").GetProperty("media_type").GetString());
        Assert.Equal("AQID", block.GetProperty("source").GetProperty("data").GetString());
    }

    [Fact]
    public async Task RetriesOnceOnSchemaFailure()
    {
        using var api = new StubApi((200, "schema_enforcement_failed", null), (200, "end_turn", Reply("", "a", "b")));
        Assert.Equal("b", (await new ClaudeTranslator(new AppConfig(), api.Client).TranslateTextAsync("a")).Text);
        Assert.Equal(2, api.Requests.Count);
    }

    [Theory]
    [InlineData(200, "refusal", "declined")]
    [InlineData(200, "max_tokens", "max_tokens")]
    [InlineData(401, "authentication_error", "Not signed in")]
    [InlineData(404, "not_found_error", "not found")]
    [InlineData(429, "rate_limit_error", "Rate limited")]
    [InlineData(500, "api_error", "500")]
    public async Task FailuresBecomeReadableErrors(int status, string kind, string expected)
    {
        using var api = new StubApi((status, kind, null));
        var e = await Assert.ThrowsAsync<TranslationException>(
            () => new ClaudeTranslator(new AppConfig(), api.Client).TranslateTextAsync("x"));
        Assert.Contains(expected, e.Message);
    }
}

public class OllamaTests
{
    private static OllamaTranslator Make(string url) => new(new AppConfig { OllamaUrl = url });

    [Fact]
    public async Task TranslatesWithLocalModelAndRetriesBadJson()
    {
        using var api = new StubApi(true, (200, "", "not json"),
            (200, "", new { speaker = "Aoi", source = "おはよう", translation = "Morning!" }));
        Assert.Equal("Aoi: Morning!", (await Make(api.Url).TranslateTextAsync("おはよう")).Display);
        Assert.Equal(2, api.Requests.Count);
        var req = api.Requests[1];
        Assert.Equal("gemma3:4b", req.GetProperty("model").GetString());
        Assert.False(req.GetProperty("stream").GetBoolean());
        Assert.Equal("object", req.GetProperty("format").GetProperty("type").GetString());
        Assert.Contains("おはよう", req.GetProperty("messages")[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task ChoicesKeepEveryLineAndStayOutOfContext()
    {
        using var api = new StubApi(true,
            (200, "", new { speaker = "", source = "行く\n行かない", translation = "1. Go\n2. Don't go" }),
            (200, "", new { speaker = "", source = "はい", translation = "Yes" }));
        var t = Make(api.Url);
        Assert.Equal("1. Go\n2. Don't go", (await t.TranslateChoicesAsync("行く\n行かない", null)).Display);
        await t.TranslateTextAsync("はい");
        string Prompt(int i) => api.Requests[i].GetProperty("messages")[1].GetProperty("content").GetString()!;
        Assert.Contains("行く\n行かない", Prompt(0));
        Assert.DoesNotContain("Don't go", Prompt(1));
    }

    [Fact]
    public async Task MissingModelSaysHowToGetIt()
    {
        using var api = new StubApi(true, (404, "", null));
        var e = await Assert.ThrowsAsync<TranslationException>(() => Make(api.Url).TranslateTextAsync("x"));
        Assert.Contains("ollama pull gemma3:4b", e.Message);
    }

    [Fact]
    public async Task NotRunningIsExplained()
    {
        var e = await Assert.ThrowsAsync<TranslationException>(() => Make("http://localhost:1").TranslateTextAsync("x"));
        Assert.Contains("Can't reach Ollama", e.Message);
    }

    [Fact]
    public void FreeTranslatorIsTheDefault() => Assert.IsType<OllamaTranslator>(Translator.Create(new AppConfig()));
}
