"""kurohaMTL: live screen-OCR game translator (Japanese -> English with Claude).

Hotkeys (configurable in config.toml):
  F8  select the game's text box     F9  translate now
  F10 toggle auto mode               F11 show/hide overlay
  Ctrl+Shift+Q quit
"""

from __future__ import annotations

import argparse
import json
import queue
import sys
import threading
import time
import tkinter as tk
from pathlib import Path

from .capture import ChangeDetector, Region, ScreenGrabber
from .config import DEFAULT_CONFIG_PATH, Config
from .ocr import make_engine
from .translator import TranslationError, Translator

STATE_PATH = Path(".kurohamtl_state.json")


def enable_dpi_awareness() -> None:
    """On Windows, make Tk use physical pixels so selections match screenshots."""
    if sys.platform != "win32":
        return
    import ctypes

    try:
        ctypes.windll.shcore.SetProcessDpiAwareness(2)  # per-monitor aware
    except (AttributeError, OSError):
        try:
            ctypes.windll.user32.SetProcessDPIAware()
        except (AttributeError, OSError):
            pass


def load_region() -> Region | None:
    try:
        data = json.loads(STATE_PATH.read_text(encoding="utf-8"))
        return Region(*data["region"])
    except (OSError, ValueError, KeyError, TypeError):
        return None


def save_region(region: Region) -> None:
    STATE_PATH.write_text(json.dumps({"region": region.as_list()}), encoding="utf-8")


class Worker(threading.Thread):
    """Captures, OCRs and translates off the UI thread."""

    def __init__(self, cfg: Config, ui: "queue.Queue[tuple]") -> None:
        super().__init__(daemon=True)
        self.cfg = cfg
        self.ui = ui
        self.commands: "queue.Queue[tuple]" = queue.Queue()
        self.region: Region | None = None
        self.auto = False
        self.detector = ChangeDetector(cfg.change_threshold, cfg.stable_frames)

    def run(self) -> None:
        self.ui.put(("status", "Loading…"))
        try:
            ocr = make_engine(self.cfg.ocr_engine)
            translator = Translator(self.cfg)
        except Exception as e:  # missing optional OCR package, bad config, ...
            self.ui.put(("error", f"Startup failed: {e}"))
            return
        grabber = ScreenGrabber()
        self.ui.put(("status", "Ready"))

        while True:
            timeout = self.cfg.poll_interval_ms / 1000 if self.auto else None
            try:
                cmd, arg = self.commands.get(timeout=timeout)
            except queue.Empty:
                cmd, arg = "poll", None

            if cmd == "region":
                self.region = arg
                self.detector.reset()
                continue
            if cmd == "auto":
                self.auto = arg
                self.detector.reset()
                continue
            if self.region is None:
                if cmd == "translate":
                    self.ui.put(("error", "Select the text box first (F8)."))
                continue

            frame = grabber.grab(self.region)
            if cmd == "poll" and not self.detector.feed(frame):
                continue
            if cmd == "translate":
                self.detector.mark_done(frame)

            self.ui.put(("status", "Translating…"))
            started = time.monotonic()
            try:
                if ocr is None:
                    result = translator.translate_image(frame)
                else:
                    text = ocr.read(frame)
                    if not text.strip():
                        self.ui.put(("status", "No text found"))
                        continue
                    result = translator.translate_text(text)
            except TranslationError as e:
                self.ui.put(("error", str(e)))
                continue
            except Exception as e:  # OCR failures etc. shouldn't kill the worker
                self.ui.put(("error", f"{type(e).__name__}: {e}"))
                continue
            elapsed = time.monotonic() - started
            self.ui.put(("result", result, elapsed))


class App:
    def __init__(self, cfg: Config) -> None:
        from .overlay import Overlay  # tkinter windows

        self.cfg = cfg
        self.root = tk.Tk()
        self.root.withdraw()
        self.ui: "queue.Queue[tuple]" = queue.Queue()
        self.overlay = Overlay(self.root, cfg)
        self.worker = Worker(cfg, self.ui)
        self.auto = False
        self.selecting = False

        region = load_region()
        if region:
            self.worker.commands.put(("region", region))
            self.overlay.place_below(region)
        self.worker.start()
        self._start_hotkeys()
        self.overlay.show(
            "",
            f"{cfg.hotkey_select_region.strip('<>').upper()}: select text box   "
            f"{cfg.hotkey_translate.strip('<>').upper()}: translate   "
            f"{cfg.hotkey_toggle_auto.strip('<>').upper()}: auto mode",
        )
        self.root.after(50, self._pump)

    # Hotkey callbacks run on pynput's thread; hop onto the UI queue.
    def _start_hotkeys(self) -> None:
        from pynput import keyboard

        c = self.cfg
        self.hotkeys = keyboard.GlobalHotKeys({
            c.hotkey_select_region: lambda: self.ui.put(("select",)),
            c.hotkey_translate: lambda: self.worker.commands.put(("translate", None)),
            c.hotkey_toggle_auto: lambda: self.ui.put(("toggle_auto",)),
            c.hotkey_toggle_overlay: lambda: self.ui.put(("toggle_overlay",)),
            c.hotkey_quit: lambda: self.ui.put(("quit",)),
        })
        self.hotkeys.start()

    def _pump(self) -> None:
        try:
            while True:
                self._handle(self.ui.get_nowait())
        except queue.Empty:
            pass
        self.root.after(50, self._pump)

    def _handle(self, msg: tuple) -> None:
        kind = msg[0]
        if kind == "status":
            self.overlay.set_status(self._status_prefix() + msg[1])
        elif kind == "error":
            self.overlay.set_status(self._status_prefix() + "⚠ " + msg[1])
        elif kind == "result":
            result, elapsed = msg[1], msg[2]
            self.overlay.show(result.source if self.cfg.show_original else "", result.display())
            self.overlay.set_status(self._status_prefix() + f"{elapsed:.1f}s")
        elif kind == "select" and not self.selecting:
            from .overlay import RegionSelector

            self.selecting = True
            RegionSelector(self.root, self._region_chosen)
        elif kind == "toggle_auto":
            self.auto = not self.auto
            self.worker.commands.put(("auto", self.auto))
            self.overlay.set_status(self._status_prefix() + ("Auto mode on" if self.auto else "Auto mode off"))
        elif kind == "toggle_overlay":
            self.overlay.toggle()
        elif kind == "quit":
            self.hotkeys.stop()
            self.root.destroy()

    def _region_chosen(self, region: Region | None) -> None:
        self.selecting = False
        if region is None:
            return
        save_region(region)
        self.worker.commands.put(("region", region))
        self.overlay.place_below(region)
        self.overlay.set_status(self._status_prefix() + "Text box set")

    def _status_prefix(self) -> str:
        return "[AUTO] " if self.auto else ""

    def run(self) -> None:
        self.root.mainloop()


def main(argv: list[str] | None = None) -> None:
    parser = argparse.ArgumentParser(prog="kurohamtl", description=__doc__,
                                     formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("-c", "--config", type=Path, default=DEFAULT_CONFIG_PATH,
                        help="settings file (default: config.toml)")
    args = parser.parse_args(argv)
    cfg = Config.load(args.config)
    enable_dpi_awareness()
    App(cfg).run()


if __name__ == "__main__":
    main()
