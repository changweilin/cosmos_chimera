#!/usr/bin/env python3
"""Standalone validator for SM-08 trilingual localization & naming contracts."""
import json
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
FORBIDDEN = ("TODO", "TBD", "台詞文案待補", "文案待補")

def main():
    strings = json.loads((REPO / "Assets/_Project/Data/Copy/strings.json").read_text(encoding="utf-8"))
    for k, v in strings.items():
        if not isinstance(v, dict):
            continue
        assert set(v.keys()) == {"zh-TW", "en", "ja"}, f"Locale mismatch on {k}"
        for lang, txt in v.items():
            assert isinstance(txt, str) and txt.strip(), f"Empty string on {k}.{lang}"
            for bad in FORBIDDEN:
                assert bad not in txt, f"Placeholder '{bad}' found in {k}.{lang}"
    # Verify naming contracts
    for i in range(9):
        name = strings[f"settlement.{i}.name"]["zh-TW"]
        assert name.startswith(f"#{i+1} "), f"Settlement {i} violates #N format: {name}"
    for key, val in strings.items():
        if key.startswith("trial.master.") and key.endswith(".name"):
            assert val["zh-TW"].endswith("試煉主"), f"Trial master violates format: {val['zh-TW']}"
    enc = json.loads((REPO / "Data/_catalog/encyclopedia_worldview_entries.json").read_text(encoding="utf-8"))
    assert len(enc) >= 4
    print(f"SM-08 PASS: {len(strings)} trilingual string keys, {len(enc)} encyclopedia entries verified.")

if __name__ == "__main__":
    main()
