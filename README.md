# kurohaMTL

A live game translator for Windows. It reads Japanese text from the screen and shows an English translation in a small box that stays on top of the game. By default it is free: the translation runs on your own PC with [Ollama](https://ollama.com). You can switch to the Claude API for better quality. Because it only looks at the screen, it isn't tied to one game engine.

## Get it

Open the repository's **Actions** tab, pick the latest successful **build** run, and download **KurohaMTL-windows** at the bottom. Unzip it into a normal folder (not Program Files). You don't need to install .NET. The program isn't code-signed, so Windows may show a warning the first time.

Needs 64-bit Windows 10 version 2004 or newer, or Windows 11.

## Set up the free translator

1. Install Ollama from https://ollama.com/download.
2. Download the translation model (a few GB), once:

   ```
   ollama pull gemma3:4b
   ```

3. In Windows' language settings, add **Japanese** so Windows can read Japanese text on screen.

No account or key is needed, and your text stays on your PC. The model shares memory with your game, so a graphics card with room to spare helps; without one, each line takes longer. `ollama_model` in `config.json` picks a different model.

## Or use Claude (paid)

Set `"translator": "claude"` in `config.json`. Usage is billed to your Claude Console account. Sign in with:

```
ant auth login   # or set ANTHROPIC_API_KEY, ant CLI: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart
```

To use an API key instead, run this and then restart kurohaMTL:

```
setx ANTHROPIC_API_KEY "your-key"
```

With Claude you can also set `"ocr_engine": "claude"`, which sends a picture of the text box and handles stylised fonts best. The text box and the last few lines are sent to the Claude API for each translation. If the model declines a line, the API may retry it on a fallback model.

## Use it

Run the game in **windowed** or **borderless** mode, start `KurohaMTL.exe`, then:

| Key | Action |
|---|---|
| F8 | Drag a box around the game's text (Esc cancels) |
| F9 | Translate now |
| F7 | Translate a choice menu: drag a box around all the options. Your F8 text box stays set |
| F10 | Auto mode on/off: translates each new line once it finishes appearing |
| F11 | Show/hide the translation box |
| Ctrl+Shift+Q | Quit (or right-click the translation box) |

Drag the translation box anywhere, even over the original text: it is hidden from screen captures, so it won't translate itself. That also hides it from screenshots and most recording software.

If the game runs as administrator, run kurohaMTL as administrator too, or the hotkeys may not work while the game is focused.

## Settings

Copy `config.example.json` to `config.json` in the same folder and edit it. The most useful settings:

- `game_notes` and `glossary`: characters, setting and fixed names.
- `effort` (Claude only): `low` is fastest; `medium` or `high` is more careful.
- `change_threshold`: raise it if a moving background causes repeats, lower it if short lines are missed.
- `model` (Claude only): `claude-opus-5-6` by default. It needs 30-day data retention on your Claude organization; with zero data retention use `claude-opus-5-5`.

## Build it yourself

With Microsoft's .NET 8 SDK:

```
dotnet test tests/KurohaMTL.Tests
dotnet publish src/KurohaMTL.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

`src/KurohaMTL.Core` holds the settings, change detection and translators; `src/KurohaMTL.App` is the Windows interface.
