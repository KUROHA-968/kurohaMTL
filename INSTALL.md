# Installing kurohaMTL

You need 64-bit Windows 10 version 2004 or newer, or Windows 11. You also need a GitHub account to download it.

## 1. Download

1. Sign in to GitHub and open the [build list](https://github.com/KUROHA-968/kurohaMTL/actions/workflows/build.yml).
2. Click the newest run with a green tick.
3. Under **Artifacts** at the bottom, download **KurohaMTL-windows**. If it has expired, pick a newer run.
4. Unzip it into a normal folder, such as `Documents\kurohaMTL`. Don't use Program Files: kurohaMTL has to save its settings next to the program.

You don't need to install .NET.

## 2. Add Japanese to Windows

Windows reads the text on screen, so it needs the language installed:

1. Open **Settings > Time & language > Language** (**Language & region** on Windows 11).
2. Choose **Add a language**, pick **Japanese** and install it. You don't have to make it your display language.

If your game is in another language, install that one instead, then choose it in kurohaMTL: right-click the translation box and use **Translate from**. Use **Translate to** for the language you want to read.

## 3. Try it

1. Start `KurohaMTL.exe`. The program isn't code-signed, so Windows may show a warning the first time.
2. Run your game in **windowed** or **borderless** mode.
3. Press **F8** and drag a box around the text, then press **F9** to translate it.

You don't need an account or API key. The other keys are in the [README](README.md#use-it).

## Change settings

Right-click the translation box and choose **Open settings**. This opens `config.json`, which kurohaMTL creates the first time it starts. Save it, then restart kurohaMTL.

## Optional: use Google's official API

The free translator is unofficial, so Google can change it or limit you. If that happens often, use the official API instead. It needs a payment card and charges by the number of characters, with a free monthly allowance; see [their pricing](https://cloud.google.com/translate/pricing).

1. Open the [Google Cloud console](https://console.cloud.google.com), create a project and turn on billing.
2. Search for **Cloud Translation API** and click **Enable**. You can set a quota there to cap your use.
3. Go to **APIs & Services > Credentials** and choose **Create credentials > API key**. Restrict it to the **Cloud Translation API**.
4. In `config.json`, change these two lines, then restart kurohaMTL:

   ```
   "translator": "GoogleTranslateLegitimate",
   "google_api_key": "your-key",
   ```

Instead of saving the key in the file, you can set the `GOOGLE_TRANSLATE_API_KEY` environment variable. Keep the key private: don't share your `config.json`.

## Updating

Quit kurohaMTL, then unzip the new version over the old folder. Your `config.json` is not in the download, so your settings are kept.

If your `config.json` is from the older Ollama or Claude version, rename it first. Those settings no longer exist, and kurohaMTL stops with an error if it finds them. It creates a new file the next time it starts.

## If something goes wrong

| Message | What to do |
|---|---|
| Google is limiting free translations | Wait a few minutes. Auto mode sends the most requests, so turn it off for a while (F10). If it keeps happening, use the official API |
| Google Translate sent an unexpected reply | The free service may have changed. Look for a newer version, or use the official API |
| No Google API key | Only the official API needs one. Fill in `google_api_key`, or set `translator` to `GoogleTranslateV2` |
| Google Translate error 400 or 403 | With the official API, check that the key is copied in full, the Cloud Translation API is enabled and billing is on |
| Windows has no Japanese (or other language) OCR installed | Do step 2 for that language, then restart kurohaMTL |
| Problem in config.json | The message says which line or setting is wrong. To start over, rename the file and restart kurohaMTL |
| Already used by another program | Change that hotkey in `config.json` |

If the hotkeys do nothing while the game is focused, the game may be running as administrator. Run kurohaMTL as administrator too.
