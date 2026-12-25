"""Local OCR engines. Each is optional and imported only when selected.

With ocr_engine = "claude" no local OCR runs: the screenshot goes straight to
Claude, which reads and translates it in one request.
"""

from __future__ import annotations

from typing import Protocol

from PIL import Image


class OcrEngine(Protocol):
    def read(self, img: Image.Image) -> str: ...


class WindowsOcr:
    """Windows 10/11 built-in OCR. Needs the Japanese language pack's OCR feature."""

    def __init__(self, lang: str = "ja") -> None:
        import winocr  # noqa: F401  (pip install winocr)

        self._winocr = winocr
        self.lang = lang

    def read(self, img: Image.Image) -> str:
        result = self._winocr.recognize_pil_sync(img, self.lang)
        lines = [line["text"].replace(" ", "") for line in result.get("lines", [])]
        return "\n".join(lines)


class TesseractOcr:
    def __init__(self, lang: str = "jpn") -> None:
        import pytesseract  # pip install pytesseract; install Tesseract + jpn data

        self._pt = pytesseract
        self.lang = lang

    def read(self, img: Image.Image) -> str:
        text = self._pt.image_to_string(img, lang=self.lang)
        # Tesseract puts spaces between Japanese characters.
        return "\n".join(line.replace(" ", "") for line in text.splitlines() if line.strip())


class MangaOcr:
    def __init__(self) -> None:
        from manga_ocr import MangaOcr as _M  # pip install manga-ocr

        self._m = _M()

    def read(self, img: Image.Image) -> str:
        return self._m(img)


def make_engine(name: str) -> OcrEngine | None:
    name = name.lower()
    if name == "claude":
        return None
    if name == "windows":
        return WindowsOcr()
    if name == "tesseract":
        return TesseractOcr()
    if name == "manga":
        return MangaOcr()
    raise ValueError(f"Unknown ocr_engine {name!r}; use claude, windows, tesseract or manga")
