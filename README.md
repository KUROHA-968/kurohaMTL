# kurohaMTL

A live **game translator** for any game, including Unity games. It reads Japanese text from the screen and shows an English translation in a small overlay that stays on top of the game. Claude does the translating.

```
 ┌──────────── game window ────────────┐
 │                                     │
 │  ┌─ text box (you select it) ─────┐ │
 │  │ 葵「おはよう！今日も早いね」     │ │
 │  └────────────────────────────────┘ │
 └─────────────────────────────────────┘
 ┌─ kurohaMTL overlay ─────────────────┐
 │ 葵「おはよう！今日も早いね」         │
 │ Aoi: Morning! You're up early again.│
 └─────────────────────────────────────┘
```

## How it works

1. Press **F8** and drag a box around the game's text box.
2. Press **F9** to translate what's in the box, or **F10** to turn on **auto mode**: it watches the box and translates each new line once it stops typing out.
3. The overlay shows the original line and the English translation. Drag it anywhere.

Each request also sends the last few translated lines, so names, tone and running jokes stay consistent. You can add a **glossary** and notes about the game in `config.toml`.

| Key | Action |
|---|---|
| F8 | Select the text box |
| F9 | Translate now |
| F10 | Auto mode on/off |
| F11 | Show/hide the overlay |
| Ctrl+Shift+Q | Quit |

## Setup (Windows)

You need **Python 3.11 or newer** ([python.org](https://www.python.org/downloads/); tick "Add python.exe to PATH" during install).

In a terminal, inside this folder:

```bat
python -m venv .venv
.venv\Scripts\pip install -r requirements.txt
copy config.example.toml config.toml
```

Sign in to the Claude API, either:

```bat
ant auth login
```

(ant CLI: https://platform.claude.com/docs/en/cli-sdks-libraries/cli/quickstart, Windows downloads at https://github.com/anthropics/anthropic-cli/releases), **or** set an API key from https://platform.claude.com:

```bat
setx ANTHROPIC_API_KEY "sk-ant-..."
```

(open a new terminal after `setx`).

Then start it by double-clicking **`run.bat`**, or:

```bat
.venv\Scripts\python -m kurohamtl
```

Run the game in **windowed** or **borderless windowed** mode. Exclusive fullscreen hides other windows, including the overlay.

## OCR engines

Set `ocr_engine` in `config.toml`:

| Engine | Install | Notes |
|---|---|---|
| `claude` (default) | nothing extra | Sends the screenshot of the text box to Claude, which reads and translates it in one step. Handles stylised game fonts and vertical text best. |
| `windows` | `pip install winocr`, plus the Japanese language pack with its OCR feature (Settings → Time & language → Language → add Japanese) | Free, fast local OCR; only the text is sent to Claude. |
| `tesseract` | `pip install pytesseract`, plus [Tesseract](https://github.com/UB-Mannheim/tesseract/wiki) with `jpn` data | Weaker on game fonts. |
| `manga` | `pip install manga-ocr` | Very good on Japanese, but a large download (PyTorch). Best for one text bubble at a time. |

With a local engine, Claude also fixes OCR misreads from context.

## Settings

All settings are in `config.toml`; see `config.example.toml` for the full list. The most useful ones:

- `effort`: `low` (default) is fastest. `medium` or `high` gives more careful translations but each line takes longer.
- `game_notes` and `[glossary]`: tell it the characters, the setting and fixed names or terms.
- `change_threshold`: raise it if an animated background makes auto mode translate the same line again.
- `show_original`, `font_size`, `overlay_width`, `overlay_opacity`: how the overlay looks.
- `source_language` / `target_language`: Japanese → English by default; change them to translate other languages.

It uses the `claude-opus-5-6` model by default, with server-side fallback turned on so a line the model declines is retried on a fallback model. Claude Opus 5.6 needs your Claude API organization to have 30-day data retention. If your organization uses zero data retention, set `model = "claude-opus-5-5"`.

## Cost

Each translated line is one Claude API request. A screenshot of a text box costs more input tokens than the same line as OCR text, so for long play sessions a local OCR engine (`windows` or `manga`) is cheaper. Identical OCR text is translated only once per session.

## Tips

- Select only the text box, not the whole game. Smaller boxes are faster, cheaper and more accurate.
- Include the name box in the selection so the speaker's name appears in the translation.
- Keep the overlay outside the selected box, or it will translate itself.
- The last selected box is remembered between runs (`.kurohamtl_state.json`).

## Development

```bash
pip install -r requirements.txt pytest
python -m pytest
```

The tests cover change detection, config loading and the translation requests, using a fake Claude client. They need no API key and no display.
