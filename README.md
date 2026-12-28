# kurohaMTL

A live game translator for Windows. It reads Japanese text from the screen and shows an English translation in a small box that stays on top of the game. Windows reads the text on your PC, and [Google Cloud Translation](https://cloud.google.com/translate) (API v2) translates it. Because it only looks at the screen, it isn't tied to one game engine.

## Get it

Open the repository's **Actions** tab, pick the latest successful **build** run, and download **KurohaMTL-windows** at the bottom. Unzip it into a normal folder (not Program Files). You don't need to install .NET. The program isn't code-signed, so Windows may show a warning the first time.

Needs 64-bit Windows 10 version 2004 or newer, or Windows 11.

## Set up

1. In the [Google Cloud console](https://console.cloud.google.com), create a project, turn on billing and enable the **Cloud Translation API**.
2. Under **APIs & Services > Credentials**, create an API key. Restrict it to the Cloud Translation API.
3. Copy `config.example.json` to `config.json` in the same folder and paste the key into `google_api_key`. Or run this and then restart kurohaMTL:

   ```
   setx GOOGLE_TRANSLATE_API_KEY "your-key"
   ```

4. In Windows' language settings, add **Japanese** so Windows can read Japanese text on screen.

Google charges by the number of characters, with a free monthly allowance; see [their pricing](https://cloud.google.com/translate/pricing). You can set a quota in the console to cap your use. The text read from the box is sent to Google; the picture of your screen is not. Keep your key private: don't share your `config.json`.

If you used an older version, start from a fresh `config.json`: the Ollama and Claude settings (`translator`, `model`, `ocr_engine`, `game_notes` and so on) are gone, and kurohaMTL stops with an error if it finds them.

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

- `source_language` and `target_language`: a name such as `Japanese` or a code such as `ja`.
- `glossary`: fixed translations for names and terms.
- `change_threshold`: raise it if a moving background causes repeats, lower it if short lines are missed.

## Build it yourself

With Microsoft's .NET 8 SDK:

```
dotnet test tests/KurohaMTL.Tests
dotnet publish src/KurohaMTL.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

`src/KurohaMTL.Core` holds the settings, change detection and translator; `src/KurohaMTL.App` is the Windows interface.
