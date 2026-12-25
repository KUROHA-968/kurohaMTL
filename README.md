# kurohaMTL

A live game translator for Windows. It reads Japanese text from the screen and shows an English translation in a small box that stays on top of the game. Claude does the translating. Because it only looks at the screen, it isn't tied to one game engine.

## Get it

Open the repository's **Actions** tab, pick the latest successful **build** run, and download **KurohaMTL-windows** at the bottom. Unzip it into a normal folder (not Program Files). You don't need to install .NET. The program isn't code-signed, so Windows may show a warning the first time.

Needs 64-bit Windows 10 version 2004 or newer, or Windows 11.

## Sign in to the Claude API

You need a Claude Console account; usage is billed to it.

```
ant auth login   # or set ANTHROPIC_API_KEY, ant CLI: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart
```

To use an API key instead, run this and then restart kurohaMTL:

```
setx ANTHROPIC_API_KEY "your-key"
```

## Use it

Run the game in **windowed** or **borderless** mode, start `KurohaMTL.exe`, then:

| Key | Action |
|---|---|
| F8 | Drag a box around the game's text (Esc cancels) |
| F9 | Translate now |
| F10 | Auto mode on/off: translates each new line once it finishes appearing |
| F11 | Show/hide the translation box |
| Ctrl+Shift+Q | Quit (or right-click the translation box) |

Drag the translation box anywhere, even over the original text: it is hidden from screen captures, so it won't translate itself. That also hides it from screenshots and most recording software.

If the game runs as administrator, run kurohaMTL as administrator too, or the hotkeys may not work while the game is focused.

## Settings

Copy `config.example.json` to `config.json` in the same folder and edit it. The most useful settings:

- `game_notes` and `glossary`: characters, setting and fixed names.
- `ocr_engine`: `claude` sends a picture of the text box and handles stylised fonts best. `windows` reads the text on your PC and sends only the text, which is cheaper; it needs Japanese added in Windows' language settings.
- `effort`: `low` is fastest; `medium` or `high` is more careful.
- `change_threshold`: raise it if a moving background causes repeats, lower it if short lines are missed.
- `model`: `claude-opus-5-6` by default. It needs 30-day data retention on your Claude organization; with zero data retention use `claude-opus-5-5`.

The text box (as a picture or text) and the last few lines are sent to the Claude API for each translation. If the model declines a line, the API may retry it on a fallback model.

## Build it yourself

With Microsoft's .NET 8 SDK:

```
dotnet test tests/KurohaMTL.Tests
dotnet publish src/KurohaMTL.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

`src/KurohaMTL.Core` holds the settings, change detection and Claude requests; `src/KurohaMTL.App` is the Windows interface.
