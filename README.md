# kurohaMTL

A live game translator for Windows. It reads Japanese text from the screen and shows an English translation in a small box that stays on top of the game. Windows reads the text on your PC, and Google Translate translates it, free and without an API key. Because it only looks at the screen, it isn't tied to one game engine.

## Install

Follow the **[installation guide](INSTALL.md)**: download, first start and fixes for common problems.

The free translator, `GoogleTranslateV2`, is the unofficial service that XUnity.AutoTranslator also offers. Google can change it or limit you without warning. The text read from the box is sent to Google; the picture of your screen is not.

## Use it

Run the game in **windowed** or **borderless** mode, start `KurohaMTL.exe`, then:

| Key | Action |
|---|---|
| F8 | Drag a box around the game's text (Esc cancels) |
| F9 | Translate now |
| F7 | Translate a choice menu: drag a box around all the options. They appear in their own window, and your F8 text box stays set |
| F10 | Auto mode on/off: translates each new line once it finishes appearing |
| F11 | Show/hide the translation windows |
| Ctrl+Shift+Q | Quit (or right-click the translation box) |

The choices window opens next to the menu you selected. It closes when the next new line in your text box is translated, or right-click it and choose **Hide this window**.

Drag either window anywhere, even over the original text: they are hidden from screen captures, so they won't be translated themselves. That also hides them from screenshots and most recording software.

If the game runs as administrator, run kurohaMTL as administrator too, or the hotkeys may not work while the game is focused.

## Settings

Settings are in `config.json`, next to `KurohaMTL.exe`. It is created the first time you start the program. Right-click the translation box and choose **Open settings** to edit it, then restart kurohaMTL. The most useful settings:

- `translator`: `GoogleTranslateV2` (free, the default) or `GoogleTranslateLegitimate` (Google's official API, which [needs a key](INSTALL.md#optional-use-googles-official-api)).
- `source_language` and `target_language`: a name such as `Japanese` or a code such as `ja`.
- `glossary`: fixed translations for names and terms.
- `change_threshold`: raise it if a moving background causes repeats, lower it if short lines are missed.

## Build it yourself

With Microsoft's .NET 8 SDK:

```
dotnet test tests/KurohaMTL.Tests
dotnet publish src/KurohaMTL.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

`src/KurohaMTL.Core` holds the settings, change detection and translators; `src/KurohaMTL.App` is the Windows interface.
