using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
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
        Assert.Empty(cfg.Glossary); // the examples must not affect real translations
        foreach (var h in new[] { cfg.HotkeySelectRegion, cfg.HotkeyTranslate, cfg.HotkeyToggleAuto, cfg.HotkeyToggleOverlay, cfg.HotkeyQuit })
            HotkeyGesture.Parse(h);
    }

    [Theory]
    [InlineData("{ // note: \"target_language\": \"no\"\n  \"target_language\" : \"English\", // keep\n  \"glossary\": {\"target_language\": \"葵\"},\n}",
                "{ // note: \"target_language\": \"no\"\n  \"target_language\" : \"Thai\", // keep\n  \"glossary\": {\"target_language\": \"葵\"},\n}")]
    [InlineData("{\"font_size\": 20}", "{\n  \"target_language\": \"Thai\",\"font_size\": 20}")]
    [InlineData("{}", "{\n  \"target_language\": \"Thai\",}")]
    public void SavesOneValueAndKeepsTheRest(string before, string after)
    {
        string path = Write(before);
        AppConfig.SaveValue(path, "target_language", "Thai");
        Assert.Equal(after, File.ReadAllText(path));
        Assert.Equal("Thai", AppConfig.Load(path).TargetLanguage);
    }

    [Fact]
    public void SavingLeavesABrokenFileAlone()
    {
        string path = Write("{ nope");
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => AppConfig.SaveValue(path, "target_language", "Thai"));
        Assert.Equal("{ nope", File.ReadAllText(path));
    }

    [Fact]
    public void CreatesDefaultConfigOnceAndKeepsEdits()
    {
        string path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "config.json");
        AppConfig.CreateIfMissing(path);
        Assert.Equal("Japanese", AppConfig.Load(path).SourceLanguage);

        File.WriteAllText(path, "{\"google_api_key\": \"mine\"}");
        AppConfig.CreateIfMissing(path);
        Assert.Equal("mine", AppConfig.Load(path).GoogleApiKey);
    }

    [Theory]
    [InlineData("{\"modle\": \"x\"}")]
    [InlineData("{\"translator\": \"ollama\"}")]
    [InlineData("{\"target_language\": \"Klingonese\"}")]
    [InlineData("{\"poll_interval_ms\": 1}")]
    [InlineData("{ nope")]
    public void BadConfigIsRejected(string json) => Assert.Throws<InvalidDataException>(() => AppConfig.Load(Write(json)));

    [Fact]
    public void MissingFileGivesDefaults() => Assert.Equal("Japanese", AppConfig.Load("/no/such/file").SourceLanguage);
}

public class LanguageTests
{
    [Fact]
    public void EveryMenuLanguageIsKnown() =>
        Assert.All(LanguageCodes.Sources.Concat(LanguageCodes.Targets), l => Assert.Matches("^[a-z]{2}(-[A-Z]{2})?$", LanguageCodes.Find(l)));

    [Theory]
    [InlineData("Japanese", "ja")]
    [InlineData("english", "en")]
    [InlineData("Thai", "th")]
    [InlineData("Traditional Chinese", "zh-TW")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("Klingonese", null)]
    public void FindsCodes(string language, string? code) => Assert.Equal(code, LanguageCodes.Find(language));
}

/// <summary>Minimal stand-in for Google Translate: returns queued replies, records requests.</summary>
public sealed class StubApi : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Queue<(int Status, string Body)> _replies;
    public List<(JsonElement Body, string? Key)> Requests { get; } = [];
    public string Url { get; }

    public StubApi(params (int, string)[] replies)
    {
        _replies = new(replies);
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Url = $"http://localhost:{port}/";
        _listener.Prefixes.Add(Url);
        _listener.Start();
        _ = Task.Run(Serve);
    }

    public static (int, string) Ok(params string[] texts) => (200, JsonSerializer.Serialize(
        new { data = new { translations = texts.Select(t => new { translatedText = t }) } }));

    private async Task Serve()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext ctx;
            try { ctx = await _listener.GetContextAsync(); } catch { return; }
            using (var reader = new StreamReader(ctx.Request.InputStream, Encoding.UTF8))
            {
                string sent = await reader.ReadToEndAsync();
                if (sent.StartsWith("f.req=")) // the free service takes a form field
                    sent = WebUtility.UrlDecode(sent["f.req=".Length..]);
                Requests.Add((JsonDocument.Parse(sent).RootElement, ctx.Request.Headers["X-Goog-Api-Key"]));
            }
            var (status, body) = _replies.Dequeue();
            ctx.Response.StatusCode = status;
            await ctx.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(body));
            ctx.Response.Close();
        }
    }

    public string[] Lines(int request) =>
        Requests[request].Body.GetProperty("q").EnumerateArray().Select(q => q.GetString()!).ToArray();

    public void Dispose() => _listener.Close();
}

public class GoogleApiTests
{
    private static GoogleApiTranslator Make(string url, Dictionary<string, string>? glossary = null) =>
        new(new AppConfig { GoogleApiKey = "test-key", Glossary = glossary ?? new() }, url);

    [Fact]
    public async Task JoinsWrappedLinesDecodesAndCaches()
    {
        using var api = new StubApi(StubApi.Ok("Let&#39;s go &amp; see."));
        var t = Make(api.Url);
        var first = await t.TranslateTextAsync("行って\r\nみよう");
        Assert.Equal("Let's go & see.", first.Display);
        Assert.Equal("行って\nみよう", first.Source);
        Assert.Equal(first, await t.TranslateTextAsync("行って\nみよう"));

        var (body, key) = Assert.Single(api.Requests);
        Assert.Equal(new[] { "行ってみよう" }, api.Lines(0));
        Assert.Equal("ja", body.GetProperty("source").GetString());
        Assert.Equal("en", body.GetProperty("target").GetString());
        Assert.Equal("test-key", key);
    }

    [Fact]
    public async Task NameBoxBecomesSpeaker()
    {
        using var api = new StubApi(StubApi.Ok("Aoi", "\"Morning!\""));
        Assert.Equal("Aoi: \"Morning!\"", (await Make(api.Url).TranslateTextAsync("葵\n「おは\nよう」")).Display);
        Assert.Equal(new[] { "葵", "「おはよう」" }, api.Lines(0));
    }

    [Fact]
    public async Task GlossaryTermsAreProtectedLongestFirst()
    {
        using var api = new StubApi(StubApi.Ok("<span translate=\"no\">Tom &amp; Co</span> is here"));
        var t = Make(api.Url, new() { ["生徒"] = "Student", ["生徒会"] = "Tom & Co" });
        Assert.Equal("Tom & Co is here", (await t.TranslateTextAsync("<生徒会だ")).Text);
        Assert.Equal("&lt;<span translate=\"no\">Tom &amp; Co</span>だ", api.Lines(0)[0]);
    }

    [Fact]
    public async Task ChoicesAreTranslatedSeparatelyAndNumbered()
    {
        using var api = new StubApi(StubApi.Ok("Go", "Don&#39;t go"));
        Assert.Equal("1. Go\n2. Don't go", (await Make(api.Url).TranslateChoicesAsync("行く\n行かない")).Display);
        Assert.Equal(new[] { "行く", "行かない" }, api.Lines(0));
    }

    [Theory]
    [InlineData(403, "{\"error\":{\"message\":\"API key not valid.\"}}", "403: API key not valid.")]
    [InlineData(500, "oops", "500: no details")]
    [InlineData(200, "{}", "unexpected reply")]
    public async Task FailuresBecomeReadableErrors(int status, string body, string expected)
    {
        using var api = new StubApi((status, body));
        var e = await Assert.ThrowsAsync<TranslationException>(() => Make(api.Url).TranslateTextAsync("x"));
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public async Task OfflineIsExplained()
    {
        var e = await Assert.ThrowsAsync<TranslationException>(() => Make("http://localhost:1").TranslateTextAsync("x"));
        Assert.Contains("Can't reach Google Translate", e.Message);
    }

    [Fact]
    public async Task EmptyTextSendsNothing() =>
        Assert.Same(Translation.Empty, await Make("http://localhost:1").TranslateTextAsync(" \n "));
}

public class GoogleFreeTests
{
    private static GoogleFreeTranslator Make(string url, Dictionary<string, string>? glossary = null) =>
        new(new AppConfig { Glossary = glossary ?? new() }, url);

    private static (int, string) Reply(object translation)
    {
        string inner = JsonSerializer.Serialize(new object?[] { null, new object[] { new[] { translation } } });
        return (200, ")]}'\n\n" + JsonSerializer.Serialize(new object[] { new object?[] { "wrb.fr", "MkEWBc", inner, null, null, null, "generic" }, new object[] { "di", 20 } }));
    }

    private static (int, string) Ok(params string[] sentences) =>
        Reply(new object?[] { null, null, null, true, null, sentences.Select(s => new object?[] { s, null }) });

    private static JsonElement Sent(StubApi api, int i) =>
        JsonDocument.Parse(api.Requests[i].Body[0][0][1].GetString()!).RootElement[0];

    [Fact]
    public async Task IsTheDefaultAndNeedsNoKey()
    {
        Assert.IsType<GoogleFreeTranslator>(Translator.Create(new AppConfig()));
        Assert.IsType<GoogleApiTranslator>(Translator.Create(new AppConfig { Translator = "googletranslatelegitimate" }));

        using var api = new StubApi(Ok("Good morning.", "Let's go & see."));
        Assert.Equal("Good morning. Let's go & see.", (await Make(api.Url).TranslateTextAsync("おはよう。\n行こう")).Display);
        Assert.Equal("MkEWBc", api.Requests[0].Body[0][0][0].GetString());
        Assert.Equal("generic", api.Requests[0].Body[0][0][3].GetString());
        Assert.Equal("おはよう。行こう", Sent(api, 0)[0].GetString());
        Assert.Equal("ja", Sent(api, 0)[1].GetString());
        Assert.Equal("en", Sent(api, 0)[2].GetString());
        Assert.Null(api.Requests[0].Key);
    }

    [Fact]
    public async Task KnownSpeakerIsNotSentAgain()
    {
        using var api = new StubApi(Ok("Aoi"), Ok("Hi"), Ok("Bye"));
        var t = Make(api.Url);
        Assert.Equal("Aoi: Hi", (await t.TranslateTextAsync("葵\n「やあ」")).Display);
        Assert.Equal("Aoi: Bye", (await t.TranslateTextAsync("葵\n「じゃあね」")).Display);
        Assert.Equal(3, api.Requests.Count);
    }

    [Fact]
    public async Task ReadsSingleFormAndUsesGlossary()
    {
        using var api = new StubApi(Reply(new object[] { "Aoi is here" }));
        Assert.Equal("Aoi is here", (await Make(api.Url, new() { ["葵"] = "Aoi" }).TranslateTextAsync("葵だ")).Text);
        Assert.Equal("Aoiだ", Sent(api, 0)[0].GetString());
    }

    [Fact]
    public async Task StopsAskingAfterBeingLimited()
    {
        using var api = new StubApi((429, "slow down"));
        var t = Make(api.Url);
        for (int i = 0; i < 2; i++)
            Assert.Contains("limiting", (await Assert.ThrowsAsync<TranslationException>(() => t.TranslateTextAsync("x" + i))).Message);
        Assert.Single(api.Requests);
    }

    [Theory]
    [InlineData(500, "", "error 500")]
    [InlineData(200, "<html>consent</html>", "unexpected reply")]
    [InlineData(200, ")]}'\n\n[[\"wrb.fr\",\"MkEWBc\",null]]", "unexpected reply")]
    [InlineData(200, ")]}'\n\n[[\"er\"]]", "unexpected reply")]
    public async Task FailuresBecomeReadableErrors(int status, string body, string expected)
    {
        using var api = new StubApi((status, body));
        var e = await Assert.ThrowsAsync<TranslationException>(() => Make(api.Url).TranslateTextAsync("x"));
        Assert.Contains(expected, e.Message);
    }
}
