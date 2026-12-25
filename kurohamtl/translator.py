"""Japanese -> English translation with Claude."""

from __future__ import annotations

import base64
import io
import json
from collections import deque
from dataclasses import dataclass

import anthropic
from PIL import Image

from .config import Config

FALLBACK_BETA = "server-side-fallback-2026-07-01"

OUTPUT_SCHEMA = {
    "type": "object",
    "properties": {
        "speaker": {"type": "string"},
        "source": {"type": "string"},
        "translation": {"type": "string"},
    },
    "required": ["speaker", "source", "translation"],
    "additionalProperties": False,
}


@dataclass
class Translation:
    speaker: str
    source: str
    translation: str

    def display(self) -> str:
        return f"{self.speaker}: {self.translation}" if self.speaker else self.translation


class TranslationError(Exception):
    pass


def build_system_prompt(cfg: Config) -> str:
    src, tgt = cfg.source_language, cfg.target_language
    parts = [
        f"You translate {src} video game text into natural, fluent {tgt} for a player "
        f"reading along in real time.",
        "",
        "Guidelines:",
        "- Translate the meaning and tone, not word for word. Keep it as concise as the "
        "original so it reads well in a small overlay.",
        "- Keep each character's voice consistent with the earlier lines you are shown.",
        "- Keep honorifics (-san, -chan, senpai) and romanise names with Hepburn unless the "
        "glossary says otherwise.",
        "- The text may come from OCR and contain misread characters. Infer the intended "
        "text from context, and put your corrected reading in `source`.",
        "- If a speaker name is shown (a name box, or 【Name】/「」 styling), put the "
        "translated name in `speaker` and only the spoken line in `translation`. "
        "Otherwise leave `speaker` empty.",
        "- Ignore UI chrome such as buttons, menus or 'Auto/Skip/Log' labels unless that is "
        "the only text.",
        "- If there is no readable text, return empty strings.",
    ]
    if cfg.game_notes.strip():
        parts += ["", "About this game:", cfg.game_notes.strip()]
    if cfg.glossary:
        parts += ["", "Glossary (always use these renderings):"]
        parts += [f"- {k} = {v}" for k, v in sorted(cfg.glossary.items())]
    return "\n".join(parts)


def _png_b64(img: Image.Image) -> str:
    # Downscale very large captures; text stays legible and requests stay small.
    max_side = 1568
    if max(img.size) > max_side:
        img = img.copy()
        img.thumbnail((max_side, max_side), Image.Resampling.LANCZOS)
    buf = io.BytesIO()
    img.save(buf, format="PNG")
    return base64.standard_b64encode(buf.getvalue()).decode("ascii")


class Translator:
    def __init__(self, cfg: Config, client: anthropic.Anthropic | None = None) -> None:
        self.cfg = cfg
        self.client = client or anthropic.Anthropic()
        self.system = build_system_prompt(cfg)
        self.history: deque[Translation] = deque(maxlen=max(0, cfg.context_lines))
        self._cache: dict[str, Translation] = {}

    # -- public -------------------------------------------------------------

    def translate_text(self, text: str) -> Translation:
        text = text.strip()
        if not text:
            return Translation("", "", "")
        if text in self._cache:
            return self._cache[text]
        result = self._request([{"type": "text", "text": self._context_block()
                                 + f"Translate this {self.cfg.source_language} game text "
                                 f"(from OCR):\n\n{text}"}])
        self._cache[text] = result
        return result

    def translate_image(self, img: Image.Image) -> Translation:
        content = [
            {
                "type": "image",
                "source": {"type": "base64", "media_type": "image/png", "data": _png_b64(img)},
            },
            {
                "type": "text",
                "text": self._context_block()
                + f"This is a screenshot of a game's text box. Read the "
                f"{self.cfg.source_language} text in it and translate it.",
            },
        ]
        return self._request(content)

    # -- internals ----------------------------------------------------------

    def _context_block(self) -> str:
        if not self.history:
            return ""
        lines = []
        for t in self.history:
            who = f"{t.speaker}: " if t.speaker else ""
            lines.append(f"{t.source}\n  -> {who}{t.translation}")
        return (
            "Earlier lines, for context only (do not translate them again):\n"
            + "\n".join(lines)
            + "\n\n"
        )

    def _request(self, content: list[dict]) -> Translation:
        last_reason = ""
        for _ in range(2):  # one retry if the output misses the schema
            try:
                response = self.client.beta.messages.create(
                    model=self.cfg.model,
                    max_tokens=4000,
                    betas=[FALLBACK_BETA],
                    fallbacks="default",
                    system=[{"type": "text", "text": self.system,
                             "cache_control": {"type": "ephemeral"}}],
                    messages=[{"role": "user", "content": content}],
                    output_config={
                        "effort": self.cfg.effort,
                        "format": {"type": "json_schema", "schema": OUTPUT_SCHEMA},
                    },
                )
            except anthropic.AuthenticationError as e:
                raise TranslationError(
                    "Not signed in to the Claude API: run `ant auth login` or set ANTHROPIC_API_KEY."
                ) from e
            except anthropic.NotFoundError as e:
                raise TranslationError(f"Model {self.cfg.model!r} not found.") from e
            except anthropic.RateLimitError as e:
                raise TranslationError("Rate limited by the Claude API; try again shortly.") from e
            except anthropic.APIStatusError as e:
                raise TranslationError(f"Claude API error {e.status_code}: {e.message}") from e
            except anthropic.APIConnectionError as e:
                raise TranslationError("Could not reach the Claude API (network error).") from e

            if response.stop_reason == "schema_enforcement_failed":
                last_reason = "the reply did not match the expected format"
                continue
            if response.stop_reason == "refusal":
                raise TranslationError("Claude declined to translate this text.")
            if response.stop_reason != "end_turn":
                raise TranslationError(f"No usable reply (stop reason: {response.stop_reason}).")

            text = next((b.text for b in reversed(response.content) if b.type == "text"), "")
            try:
                data = json.loads(text)
            except json.JSONDecodeError:
                last_reason = "the reply was not valid JSON"
                continue
            result = Translation(data["speaker"], data["source"], data["translation"])
            if result.translation:
                self.history.append(result)
            return result
        raise TranslationError(f"Translation failed: {last_reason}.")
