import json
from pathlib import Path
from types import SimpleNamespace

import pytest
from PIL import Image, ImageDraw

from kurohamtl.capture import ChangeDetector, Region, frame_difference
from kurohamtl.config import Config
from kurohamtl.translator import TranslationError, Translator, build_system_prompt

ROOT = Path(__file__).resolve().parent.parent


def frame(text_width: int) -> Image.Image:
    """A fake text box with a white bar standing in for text of a given length."""
    img = Image.new("RGB", (400, 100), "black")
    if text_width:
        ImageDraw.Draw(img).rectangle([10, 40, 10 + text_width, 60], fill="white")
    return img


def test_region_from_corners_normalises():
    assert Region.from_corners(50, 80, 10, 20) == Region(10, 20, 40, 60)


def test_frame_difference():
    assert frame_difference(frame(100), frame(100)) == 0
    assert frame_difference(frame(0), frame(300)) > 20


def test_detector_waits_for_text_to_settle_and_fires_once():
    d = ChangeDetector(threshold=3, stable_frames=2)
    # Typewriter effect: text keeps growing, so nothing fires.
    assert [d.feed(frame(w)) for w in (50, 100, 150, 200)] == [False] * 4
    # Text stops changing: fires once after 2 still frames, then stays quiet.
    assert [d.feed(frame(250)) for _ in range(5)] == [False, False, True, False, False]
    # A new line appears and settles: fires again.
    assert [d.feed(frame(80)) for _ in range(3)] == [False, False, True]


def test_detector_skips_frame_marked_done():
    d = ChangeDetector(threshold=3, stable_frames=1)
    d.mark_done(frame(120))
    assert [d.feed(frame(120)) for _ in range(3)] == [False, False, False]


def test_example_config_loads():
    cfg = Config.load(ROOT / "config.example.toml")
    assert cfg.source_language == "Japanese" and cfg.target_language == "English"
    assert cfg.glossary["葵"] == "Aoi"


def test_unknown_config_key_rejected(tmp_path):
    p = tmp_path / "c.toml"
    p.write_text('modle = "x"\n', encoding="utf-8")
    with pytest.raises(ValueError, match="modle"):
        Config.load(p)


def test_system_prompt_includes_glossary_and_notes():
    cfg = Config(glossary={"勇者": "Hero"}, game_notes="Fantasy RPG.")
    s = build_system_prompt(cfg)
    assert "勇者 = Hero" in s and "Fantasy RPG." in s and "Japanese" in s and "English" in s


class FakeMessages:
    def __init__(self, replies):
        self.replies = list(replies)
        self.calls = []

    def create(self, **kwargs):
        self.calls.append(kwargs)
        stop, payload = self.replies.pop(0)
        content = [SimpleNamespace(type="thinking", thinking="")]
        if payload is not None:
            content.append(SimpleNamespace(type="text", text=json.dumps(payload, ensure_ascii=False)))
        return SimpleNamespace(stop_reason=stop, content=content)


def fake_client(*replies):
    msgs = FakeMessages(replies)
    return SimpleNamespace(beta=SimpleNamespace(messages=msgs)), msgs


def test_translate_text_builds_request_caches_and_keeps_context():
    reply = {"speaker": "Aoi", "source": "おはよう！", "translation": "Morning!"}
    reply2 = {"speaker": "", "source": "行こう", "translation": "Let's go."}
    client, msgs = fake_client(("end_turn", reply), ("end_turn", reply2))
    t = Translator(Config(), client=client)

    r = t.translate_text("おはよう！")
    assert r.display() == "Aoi: Morning!"
    call = msgs.calls[0]
    assert call["model"] == "claude-opus-5-6"
    assert call["fallbacks"] == "default"
    assert call["output_config"]["format"]["type"] == "json_schema"
    assert call["output_config"]["effort"] == "low"

    # Same text again: served from cache, no new request.
    assert t.translate_text("おはよう！") is r
    assert len(msgs.calls) == 1

    # Next line carries the previous one as context.
    t.translate_text("行こう")
    text = msgs.calls[1]["messages"][0]["content"][0]["text"]
    assert "Earlier lines" in text and "Aoi: Morning!" in text


def test_translate_image_sends_png():
    reply = {"speaker": "", "source": "はい", "translation": "Yes."}
    client, msgs = fake_client(("end_turn", reply))
    r = Translator(Config(), client=client).translate_image(frame(100))
    assert r.translation == "Yes."
    block = msgs.calls[0]["messages"][0]["content"][0]
    assert block["type"] == "image" and block["source"]["media_type"] == "image/png"


def test_retries_once_on_schema_failure_then_succeeds():
    reply = {"speaker": "", "source": "a", "translation": "b"}
    client, msgs = fake_client(("schema_enforcement_failed", None), ("end_turn", reply))
    assert Translator(Config(), client=client).translate_text("a").translation == "b"
    assert len(msgs.calls) == 2


def test_refusal_raises():
    client, _ = fake_client(("refusal", None))
    with pytest.raises(TranslationError, match="declined"):
        Translator(Config(), client=client).translate_text("x")
