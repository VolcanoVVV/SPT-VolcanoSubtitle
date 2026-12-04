"""Convert one F8 voice export to a draft subtitle table and review sheet."""

import argparse
import csv
import json
import re
import shutil
import sys
from pathlib import Path


SRT_TIMING = re.compile(r"^\d+:\d{2}:\d{2}[,.]\d{3}\s+-->\s+")


def read_transcript(directory, stem):
    plain = directory / f"{stem}.txt"
    if plain.is_file():
        return plain.read_text(encoding="utf-8-sig")

    srt = directory / f"{stem}.srt"
    lines = []
    in_cue = False
    for line in srt.read_text(encoding="utf-8-sig").splitlines():
        line = line.strip()
        if not line:
            in_cue = False
        elif SRT_TIMING.match(line):
            in_cue = True
        elif in_cue:
            lines.append(line)
    return " ".join(lines)


def load_whisper(model_name, device, language):
    if not shutil.which("ffmpeg"):
        raise RuntimeError("Install FFmpeg and put ffmpeg on PATH.")
    import whisper

    model = whisper.load_model(model_name, device=None if device == "auto" else device)

    def transcribe(wav):
        result = model.transcribe(
            str(wav), language=language, task="transcribe",
            condition_on_previous_text=False, fp16=model.device.type == "cuda",
            verbose=None,
        )
        return result["text"]

    return transcribe


def load_chinese_translation(language):
    from argostranslate.translate import get_installed_languages

    installed = {item.code: item for item in get_installed_languages()}
    if language in installed and "zh" in installed:
        translation = installed[language].get_translation(installed["zh"])
        if translation is not None:
            return translation.translate
    raise RuntimeError(f"Install Argos Translate models for {language} -> zh.")


def get_clips(directory, prefix):
    pattern = re.compile(rf"{re.escape(prefix)}_(.+)_(-?[0-9]+)", re.IGNORECASE)
    clips = []
    keys = set()
    for wav in sorted(directory.iterdir()):
        if not wav.is_file() or wav.suffix.lower() != ".wav":
            continue
        match = pattern.fullmatch(wav.stem)
        if not match:
            raise ValueError(f"Unexpected F8 filename: {wav.name} (prefix: {prefix})")
        trigger, net_id = match.groups()
        key = (trigger.casefold(), net_id)
        if key in keys:
            raise ValueError(f"Duplicate Trigger and NetId in {wav.name}")
        keys.add(key)
        clips.append((wav, trigger, net_id))
    if not clips:
        raise ValueError(f"No WAV files in {directory}")
    return clips


def write_results(output, report, table, rows):
    output.parent.mkdir(parents=True, exist_ok=True)
    created = []
    try:
        with output.open("x", encoding="utf-8", newline="\n") as file:
            created.append(output)
            json.dump(table, file, ensure_ascii=False, indent=2)
            file.write("\n")
        with report.open("x", encoding="utf-8-sig", newline="") as file:
            created.append(report)
            writer = csv.writer(file, delimiter="\t")
            writer.writerow(["WAV", "Trigger", "NetId", "Original", "Subtitle", "Status"])
            writer.writerows(rows)
    except (OSError, KeyboardInterrupt):
        for path in created:
            path.unlink(missing_ok=True)
        raise


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("export_dir", type=Path, help="Directory for one exported F8 VoiceKey")
    parser.add_argument("--output", type=Path, required=True, help="New <VoiceKey>.jsonc file")
    parser.add_argument("--language", default="zh", help="Spoken language code, e.g. zh, en, ru")
    parser.add_argument("--model", default="small", help="Whisper model (default: small)")
    parser.add_argument("--device", default="auto", choices=("auto", "cpu", "cuda"))
    parser.add_argument("--transcripts", type=Path, help="Import same-stem .txt or .srt files")
    parser.add_argument("--prefix", help="F8 filename prefix if the directory has been renamed")
    parser.add_argument("--translate-zh", action="store_true", help="Translate transcripts with Argos")
    args = parser.parse_args()

    if args.output.suffix.lower() != ".jsonc":
        parser.error("--output must end in .jsonc")
    report = args.output.with_suffix(".review.tsv")
    if args.output.exists() or report.exists():
        parser.error(f"Output already exists: {args.output} or {report}")
    if args.transcripts is not None and not args.transcripts.is_dir():
        parser.error(f"Transcript directory not found: {args.transcripts}")

    clips = get_clips(args.export_dir, args.prefix or args.export_dir.resolve().name)
    transcribe = None
    if args.transcripts is None:
        transcribe = load_whisper(args.model, args.device, args.language)
    translate = None
    if args.translate_zh and args.language != "zh":
        translate = load_chinese_translation(args.language)

    table = {}
    rows = []
    for index, (wav, trigger, net_id) in enumerate(clips, 1):
        print(f"[{index}/{len(clips)}] {wav.name}", flush=True)
        original = subtitle = ""
        status = "ok"
        try:
            if transcribe is None:
                original = read_transcript(args.transcripts, wav.stem)
            else:
                original = transcribe(wav)
            original = " ".join(original.split())
            if original:
                subtitle = " ".join(translate(original).split()) if translate else original
            if subtitle:
                table.setdefault(trigger, {})[net_id] = subtitle
            else:
                status = "empty translation" if original else "empty transcript"
        except FileNotFoundError as error:
            status = "missing transcript" if transcribe is None and not original else f"error: {error}"
        except (OSError, RuntimeError, ValueError) as error:
            status = f"error: {error}"
        rows.append((wav.name, trigger, net_id, original, subtitle, status))

    write_results(args.output, report, table, rows)
    written = sum(len(entries) for entries in table.values())
    print(f"Wrote {written}/{len(clips)} lines to {args.output}")
    print(f"Review results: {report}")
    return 0 if written == len(clips) else 1


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ImportError, OSError, RuntimeError, ValueError) as error:
        sys.exit(str(error))
