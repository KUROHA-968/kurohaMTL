"""Settings, loaded from a TOML file with sensible defaults."""

from __future__ import annotations

import tomllib
from dataclasses import dataclass, field, fields
from pathlib import Path

DEFAULT_CONFIG_PATH = Path("config.toml")


@dataclass
class Config:
    # --- Translation -------------------------------------------------------
    model: str = "claude-opus-5-6"
    # Opus 5.6 always thinks; effort trades depth for speed. "low" keeps the
    # overlay snappy; raise to "medium" or "high" for trickier prose.
    effort: str = "low"
    source_language: str = "Japanese"
    target_language: str = "English"
    # Recent lines sent along with each request so names, tone and running
    # jokes stay consistent.
    context_lines: int = 6
    # Free-form notes about the game (setting, characters, tone).
    game_notes: str = ""
    # Fixed renderings, e.g. {"勇者" = "Hero"}.
    glossary: dict[str, str] = field(default_factory=dict)

    # --- OCR ---------------------------------------------------------------
    # "claude"    : send the screenshot itself; Claude reads and translates it
    #               in one step (no local OCR install, best on stylised fonts)
    # "windows"   : Windows built-in OCR (pip install winocr, Japanese pack)
    # "tesseract" : Tesseract with jpn data (pip install pytesseract)
    # "manga"     : manga-ocr (pip install manga-ocr; large, needs PyTorch)
    ocr_engine: str = "claude"

    # --- Capture / auto mode -----------------------------------------------
    poll_interval_ms: int = 400
    # How different (0-255 mean pixel delta) a frame must be to count as new.
    change_threshold: float = 6.0
    # Frames the text must stay still before translating (waits out
    # typewriter text effects).
    stable_frames: int = 2

    # --- Overlay -----------------------------------------------------------
    font_family: str = "Segoe UI"
    font_size: int = 16
    show_original: bool = True
    overlay_opacity: float = 0.85
    overlay_width: int = 720

    # --- Hotkeys (pynput syntax) -------------------------------------------
    hotkey_select_region: str = "<f8>"
    hotkey_translate: str = "<f9>"
    hotkey_toggle_auto: str = "<f10>"
    hotkey_toggle_overlay: str = "<f11>"
    hotkey_quit: str = "<ctrl>+<shift>+q"

    @classmethod
    def load(cls, path: Path = DEFAULT_CONFIG_PATH) -> "Config":
        if not path.exists():
            return cls()
        with path.open("rb") as f:
            data = tomllib.load(f)
        known = {f.name for f in fields(cls)}
        unknown = set(data) - known
        if unknown:
            raise ValueError(f"Unknown setting(s) in {path}: {', '.join(sorted(unknown))}")
        return cls(**data)
