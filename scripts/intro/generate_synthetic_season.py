#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""Generate a labeled six-episode intro fixture; only JSON labels and fingerprints are kept."""

import argparse
import json
import shutil
import struct
import subprocess
import tempfile
from pathlib import Path


def run(args: list[str]) -> bytes:
    return subprocess.run(args, check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE).stdout


def make_noise(path: Path, duration: int, seed: int) -> None:
    run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-f", "lavfi", "-i",
         f"anoisesrc=color=pink:amplitude=0.25:duration={duration}:sample_rate=11025:seed={seed}",
         "-ac", "1", "-ar", "11025", "-c:a", "pcm_s16le", str(path)])


def concat(parts: list[Path], output: Path) -> None:
    args = ["ffmpeg", "-hide_banner", "-loglevel", "error", "-y"]
    for part in parts:
        args += ["-i", str(part)]
    inputs = "".join(f"[{index}:a]" for index in range(len(parts)))
    args += ["-filter_complex", f"{inputs}concat=n={len(parts)}:v=0:a=1[out]", "-map", "[out]",
             "-ac", "1", "-ar", "11025", "-c:a", "pcm_s16le", str(output)]
    run(args)


def fingerprint(path: Path) -> tuple[list[int], str]:
    fpcalc = shutil.which("fpcalc")
    if fpcalc:
        output = run([fpcalc, "-raw", "-length", "600", str(path)]).decode("ascii")
        line = next(line for line in output.splitlines() if line.startswith("FINGERPRINT="))
        return [int(value) & 0xFFFFFFFF for value in line.split("=", 1)[1].split(",")], "fpcalc -raw"
    # FFmpeg's chromaprint muxer emits the identical raw 32-bit point stream when fpcalc is absent.
    raw = run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-i", str(path), "-map", "0:a:0",
               "-f", "chromaprint", "-fp_format", "raw", "pipe:1"])
    if len(raw) % 4:
        raise ValueError("raw Chromaprint output was not a sequence of 32-bit points")
    return [value[0] for value in struct.iter_unpack("<I", raw)], "FFmpeg chromaprint raw muxer (fpcalc unavailable)"


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, default=Path("tests/sms/Stratos.MediaServer.Tests/Intro/Fixtures/synthetic-season.json"))
    parser.add_argument("--work", type=Path, default=Path("spikes/INTRO-02/out"))
    args = parser.parse_args()
    args.work.mkdir(parents=True, exist_ok=True)
    args.output.parent.mkdir(parents=True, exist_ok=True)

    with tempfile.TemporaryDirectory(dir=args.work) as temp:
        work = Path(temp)
        shared = work / "shared.wav"
        run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-f", "lavfi", "-i",
             "sine=frequency=440:sample_rate=11025:duration=45", "-f", "lavfi", "-i",
             "sine=frequency=733:sample_rate=11025:duration=45", "-filter_complex", "[0:a][1:a]amix=inputs=2:duration=longest",
             "-ac", "1", "-ar", "11025", "-c:a", "pcm_s16le", str(shared)])
        altered = work / "altered.wav"
        run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", "-i", str(shared), "-af", "volume=0.92",
             "-ac", "1", "-ar", "11025", "-c:a", "pcm_s16le", str(altered)])

        definitions = [(0, "shared", 0), (1, "shared", 60), (2, "shared", 300),
                       (3, "shared", 60), (4, "altered", 120), (5, "none", None)]
        records = []
        generator = None
        for episode, kind, offset in definitions:
            parts: list[Path] = []
            if kind == "none":
                filler = work / f"none-{episode}.wav"
                make_noise(filler, 135, 900 + episode)
                parts.append(filler)
            else:
                if offset:
                    cold_open = work / f"cold-{episode}.wav"
                    make_noise(cold_open, offset, 100 + episode)
                    parts.append(cold_open)
                parts.append(shared if kind == "shared" else altered)
                tail = work / f"tail-{episode}.wav"
                make_noise(tail, 35, 500 + episode)
                parts.append(tail)
            wav = work / f"episode-{episode}.wav"
            concat(parts, wav)
            points, generator = fingerprint(wav)
            records.append({"episode": episode, "labelStartMs": offset * 1000 if offset is not None else None,
                            "labelEndMs": (offset + 45) * 1000 if offset is not None else None,
                            "points": points})

        args.output.write_text(json.dumps({"generator": generator, "episodes": records}, separators=(",", ":")) + "\n")
        print(f"wrote {args.output}; {len(records)} episodes; {generator}; audio removed with temporary directory")


if __name__ == "__main__":
    main()
