"""Screen capture and change detection."""

from __future__ import annotations

from dataclasses import dataclass

from PIL import Image, ImageChops, ImageStat


@dataclass(frozen=True)
class Region:
    left: int
    top: int
    width: int
    height: int

    @classmethod
    def from_corners(cls, x1: int, y1: int, x2: int, y2: int) -> "Region":
        return cls(min(x1, x2), min(y1, y2), abs(x2 - x1), abs(y2 - y1))

    def as_list(self) -> list[int]:
        return [self.left, self.top, self.width, self.height]


class ScreenGrabber:
    """Grabs a screen region as a PIL image. mss is created lazily per thread."""

    def __init__(self) -> None:
        self._sct = None

    def grab(self, region: Region) -> Image.Image:
        import mss  # imported here so non-GUI parts and tests don't need it

        if self._sct is None:
            self._sct = mss.mss()
        shot = self._sct.grab(
            {"left": region.left, "top": region.top, "width": region.width, "height": region.height}
        )
        return Image.frombytes("RGB", shot.size, shot.bgra, "raw", "BGRX")


def _thumb(img: Image.Image) -> Image.Image:
    # Small greyscale copy: cheap to compare and ignores tiny noise.
    w = 160
    h = max(1, round(img.height * w / max(1, img.width)))
    return img.convert("L").resize((w, h), Image.Resampling.BILINEAR)


def frame_difference(a: Image.Image, b: Image.Image) -> float:
    """Mean absolute pixel difference (0-255) between two frames."""
    ta, tb = _thumb(a), _thumb(b)
    if ta.size != tb.size:
        return 255.0
    return ImageStat.Stat(ImageChops.difference(ta, tb)).mean[0]


class ChangeDetector:
    """Decides when a new, settled line of text is on screen.

    feed() returns True once the frame has changed from the last translated
    frame *and* has stayed still for `stable_frames` polls, so typewriter-style
    text is translated once it finishes, not on every character.
    """

    def __init__(self, threshold: float = 6.0, stable_frames: int = 2) -> None:
        self.threshold = threshold
        self.stable_frames = stable_frames
        self._last_done: Image.Image | None = None
        self._prev: Image.Image | None = None
        self._still = 0

    def feed(self, frame: Image.Image) -> bool:
        if self._prev is not None and frame_difference(frame, self._prev) < self.threshold:
            self._still += 1
        else:
            self._still = 0
        self._prev = frame

        if self._still < self.stable_frames:
            return False
        if self._last_done is not None and frame_difference(frame, self._last_done) < self.threshold:
            return False
        self._last_done = frame
        return True

    def mark_done(self, frame: Image.Image) -> None:
        """Record a frame translated by hand so auto mode won't repeat it."""
        self._last_done = frame

    def reset(self) -> None:
        self._last_done = None
        self._prev = None
        self._still = 0
