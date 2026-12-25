"""Tkinter windows: the drag-to-select region picker and the translation overlay."""

from __future__ import annotations

import tkinter as tk
from typing import Callable

from .capture import Region
from .config import Config


def virtual_screen() -> Region:
    """Bounding box of all monitors, in physical pixels."""
    import mss

    with mss.mss() as sct:
        m = sct.monitors[0]
    return Region(m["left"], m["top"], m["width"], m["height"])


class RegionSelector:
    """Full-screen dimmed window; drag a box around the game's text box."""

    def __init__(self, root: tk.Tk, on_done: Callable[[Region | None], None]) -> None:
        self.on_done = on_done
        screen = virtual_screen()
        self.origin = screen
        self.win = tk.Toplevel(root)
        self.win.overrideredirect(True)
        self.win.attributes("-topmost", True)
        self.win.attributes("-alpha", 0.3)
        self.win.geometry(f"{screen.width}x{screen.height}+{screen.left}+{screen.top}")
        self.canvas = tk.Canvas(self.win, bg="black", cursor="crosshair", highlightthickness=0)
        self.canvas.pack(fill="both", expand=True)
        self.canvas.create_text(
            screen.width // 2,
            60,
            text="Drag around the game's text box  ·  Esc to cancel",
            fill="white",
            font=("Segoe UI", 20, "bold"),
        )
        self.start: tuple[int, int] | None = None
        self.rect = None
        self.canvas.bind("<ButtonPress-1>", self._press)
        self.canvas.bind("<B1-Motion>", self._drag)
        self.canvas.bind("<ButtonRelease-1>", self._release)
        self.win.bind("<Escape>", lambda _e: self._finish(None))
        self.win.focus_force()

    def _press(self, e: tk.Event) -> None:
        self.start = (e.x, e.y)
        self.rect = self.canvas.create_rectangle(e.x, e.y, e.x, e.y, outline="#ff4d6d", width=3)

    def _drag(self, e: tk.Event) -> None:
        if self.start and self.rect:
            self.canvas.coords(self.rect, *self.start, e.x, e.y)

    def _release(self, e: tk.Event) -> None:
        if not self.start:
            return
        r = Region.from_corners(*self.start, e.x, e.y)
        if r.width < 10 or r.height < 10:
            self._finish(None)
            return
        # Canvas coords are relative to the window; shift to screen coords.
        self._finish(Region(r.left + self.origin.left, r.top + self.origin.top, r.width, r.height))

    def _finish(self, region: Region | None) -> None:
        self.win.destroy()
        self.on_done(region)


class Overlay:
    """Always-on-top translucent box showing the latest translation. Drag to move."""

    def __init__(self, root: tk.Tk, cfg: Config) -> None:
        self.cfg = cfg
        self.win = tk.Toplevel(root)
        self.win.overrideredirect(True)
        self.win.attributes("-topmost", True)
        self.win.attributes("-alpha", cfg.overlay_opacity)
        self.win.configure(bg="#111318")
        pad = dict(padx=14, anchor="w", justify="left", bg="#111318")
        wrap = cfg.overlay_width - 28
        self.status = tk.Label(self.win, fg="#8a8f98", font=(cfg.font_family, 9), **pad)
        self.status.pack(fill="x", pady=(6, 0))
        self.original = tk.Label(
            self.win, fg="#a9b1bd", wraplength=wrap,
            font=(cfg.font_family, max(9, cfg.font_size - 4)), **pad,
        )
        if cfg.show_original:
            self.original.pack(fill="x")
        self.text = tk.Label(
            self.win, fg="#f5f6f8", wraplength=wrap,
            font=(cfg.font_family, cfg.font_size), **pad,
        )
        self.text.pack(fill="x", pady=(2, 10))
        self.win.geometry(f"{cfg.overlay_width}x10+80+80")
        for w in (self.win, self.status, self.original, self.text):
            w.bind("<ButtonPress-1>", self._start_move)
            w.bind("<B1-Motion>", self._move)
        self._drag_from = (0, 0)
        self.visible = True

    def place_below(self, region: Region) -> None:
        self.win.geometry(f"+{region.left}+{region.top + region.height + 8}")

    def set_status(self, msg: str) -> None:
        self.status.configure(text=msg)
        self._fit()

    def show(self, original: str, translation: str) -> None:
        self.original.configure(text=original)
        self.text.configure(text=translation)
        self._fit()

    def toggle(self) -> None:
        self.visible = not self.visible
        (self.win.deiconify if self.visible else self.win.withdraw)()

    def _fit(self) -> None:
        self.win.update_idletasks()
        h = self.win.winfo_reqheight()
        self.win.geometry(f"{self.cfg.overlay_width}x{h}")

    def _start_move(self, e: tk.Event) -> None:
        self._drag_from = (e.x_root - self.win.winfo_x(), e.y_root - self.win.winfo_y())

    def _move(self, e: tk.Event) -> None:
        dx, dy = self._drag_from
        self.win.geometry(f"+{e.x_root - dx}+{e.y_root - dy}")
