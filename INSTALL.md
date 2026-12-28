# Installing kurohaMTL

You need 64-bit Windows 10 version 2004 or newer, or Windows 11, and a Google account.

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

## 3. Get a Google API key

1. Open the [Google Cloud console](https://console.cloud.google.com) and create a project.
2. Turn on billing for the project.
3. Search for **Cloud Translation API** and click **Enable**.
4. Go to **APIs & Services > Credentials** and choose **Create credentials > API key**.
5. Edit the key and restrict it to the **Cloud Translation API**.

Google charges by the number of characters, with a free monthly allowance; see [their pricing](https://cloud.google.com/translate/pricing). You can set a quota in the console to cap your use.

## 4. Add the key to your settings

1. Start `KurohaMTL.exe`. The program isn't code-signed, so Windows may show a warning the first time.
2. Right-click the translation box and choose **Open settings**. This opens `config.json`, which kurohaMTL creates the first time it starts.
3. Paste your key between the quotes, then save the file:

   ```
   "google_api_key": "your-key",
   ```

4. Quit kurohaMTL (**Ctrl+Shift+Q**) and start it again. Settings are read only at startup.

Keep the key private: don't share your `config.json`.

## 5. Try it

Run your game in **windowed** or **borderless** mode. Press **F8** and drag a box around the text, then press **F9** to translate it. The other keys are in the [README](README.md#use-it).

## Updating

Quit kurohaMTL, then unzip the new version over the old folder. Your `config.json` is not in the download, so your settings are kept.

If your `config.json` is from the older Ollama or Claude version, rename it first. Those settings no longer exist, and kurohaMTL stops with an error if it finds them. It creates a new file the next time it starts.

## If something goes wrong

| Message | What to do |
|---|---|
| No Google API key | Do step 4, then restart kurohaMTL |
| Google Translate error 400 or 403 | Check that the key is copied in full, the Cloud Translation API is enabled and billing is on |
| Windows has no Japanese OCR installed | Do step 2, then restart kurohaMTL |
| Problem in config.json | The message says which line or setting is wrong. To start over, rename the file and restart kurohaMTL |
| Already used by another program | Change that hotkey in `config.json` |

If the hotkeys do nothing while the game is focused, the game may be running as administrator. Run kurohaMTL as administrator too.
