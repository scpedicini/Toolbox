#!/usr/bin/env -S uv run --script
# /// script
# requires-python = ">=3.12"
# dependencies = ["pillow>=11"]
# ///
"""png2webp - convert PNGs to lossy WebP, carrying all of their metadata.

Each PNG is encoded as WebP (quality 90, method 6 by default) next to the
original, under the same name with a .webp extension.

Metadata. WebP has no PNG text chunks and no IPTC, so:

  * Every PNG text chunk (tEXt/zTXt/iTXt) is stored verbatim, under its
    original keyword, as JSON in one XMP field: png2webp:TextChunks.
    This is the lossless copy; nothing is dropped.
  * Well-known chunks are also written where other software looks for them:
      Description   -> XMP dc:Description, EXIF ImageDescription
      Title         -> XMP dc:Title
      Author        -> XMP dc:Creator, EXIF Artist
      Copyright     -> XMP dc:Rights, EXIF Copyright
      Comment       -> XMP exif:UserComment (+ EXIF UserComment if free)
      Software      -> XMP xmp:CreatorTool, EXIF Software
      Creation Time -> XMP xmp:CreateDate, EXIF DateTimeOriginal (if it parses)
      parameters    -> EXIF UserComment              (Automatic1111 convention)
      prompt        -> EXIF Model = "prompt:<json>"   (ComfyUI convention)
      workflow      -> EXIF Make  = "workflow:<json>" (ComfyUI convention)
  * IPTC DateCreated -> XMP photoshop:DateCreated; IPTC Keywords are added
    to XMP dc:Subject. (The raw IPTC block is a text chunk, so it is in
    TextChunks too.)
  * XMP and EXIF are copied as they are; the ICC profile is embedded by
    the encoder; the tIME chunk becomes XMP xmp:ModifyDate.

Verification. After writing each WebP (under a temporary name) the tool
reads the metadata of both files and checks that every field of the PNG is
in the WebP: every text chunk byte-for-byte in TextChunks, every mapped
field, every XMP and EXIF tag, the ICC profile, and anything else exiftool
reports. It also decodes the WebP and checks its size, and that its pixels
are recognisably the PNG's (PSNR >= --min-psnr, default 20 dB: this catches
a broken encode, not ordinary lossiness; 0 turns it off). Only then does the WebP get its
final name and the PNG's modification time. If any check fails the PNG is
left alone and the file is reported as failed.

Originals are kept unless --delete-originals is given; then a PNG is
deleted only after its WebP has passed every check. Running again is safe:
an existing WebP is re-verified against its PNG instead of being re-encoded.

Requires exiftool on PATH (brew install exiftool).
"""

from __future__ import annotations

import argparse
import email.utils
from datetime import datetime
import hashlib
import json
import math
import os
import re
import shutil
import subprocess
import sys
from concurrent.futures import ProcessPoolExecutor, as_completed
from dataclasses import dataclass, field
from pathlib import Path

from PIL import Image, ImageChops, ImageStat

DEFAULT_QUALITY = 90
WEBP_METHOD = 6
# The pixel check only exists to catch a broken encode (garbled or wrong
# pixels score ~10-15 dB). Ordinary lossiness is never a failure: q90 gives
# ~30-50 dB. --min-psnr 0 turns the check off.
DEFAULT_MIN_PSNR = 20.0
LOW_PSNR_REPORT = 32.0  # files below this are listed after the run
NAME_MAX = 255  # bytes, macOS/Linux filename limit
OUT_DIR_NAME = "png2webp-out"

EXIFTOOL_CONFIG = Path(__file__).resolve().with_name("png2webp.exiftool_config")
TEXT_CHUNKS_TAG = "XMP-png2webp:TextChunks"

# The XMP packet itself travels as real XMP (copied by exiftool), not as text.
XMP_KEYWORD = "XML:com.adobe.xmp"

# PNG text keyword -> (destination tags, prefix, check).
# "eq": the destination must equal prefix + value afterwards.
# ("Creation Time" is handled separately: it is free text, so it is parsed
# into proper date fields; see creation_time_fields.)
TEXT_DESTINATIONS: dict[str, tuple[list[str], str, str]] = {
    "Description": (["XMP-dc:Description", "IFD0:ImageDescription"], "", "eq"),
    "Title": (["XMP-dc:Title"], "", "eq"),
    "Author": (["XMP-dc:Creator", "IFD0:Artist"], "", "eq"),
    "Copyright": (["XMP-dc:Rights", "IFD0:Copyright"], "", "eq"),
    "Comment": (["XMP-exif:UserComment", "ExifIFD:UserComment"], "", "eq"),
    "Software": (["XMP-xmp:CreatorTool", "IFD0:Software"], "", "eq"),
    "parameters": (["ExifIFD:UserComment"], "", "eq"),
    "prompt": (["IFD0:Model"], "prompt:", "eq"),
    "workflow": (["IFD0:Make"], "workflow:", "eq"),
}
# When two chunks want the same EXIF slot, the earlier one here gets it
# (e.g. A1111 "parameters" wins EXIF UserComment over a plain "Comment").
SLOT_PRIORITY = ["parameters", "prompt", "workflow"]

# PNG tags that describe the pixels, not metadata. The encoder handles them,
# or (DPI, background colour, gamma/chromaticities) they have no WebP
# equivalent and don't change the pixel values.
PNG_STRUCTURAL = {
    "ImageWidth", "ImageHeight", "BitDepth", "ColorType", "Compression",
    "Filter", "Interlace", "BackgroundColor", "Palette", "Transparency",
    "SignificantBits", "SRGBRendering", "Gamma", "WhitePointX", "WhitePointY",
    "RedX", "RedY", "GreenX", "GreenY", "BlueX", "BlueY",
}

# Groups exiftool reports that describe the file, not its content.
IGNORED_GROUPS = {"System", "File", "Composite", "ExifTool", "PNG-pHYs"}
EXIF_GROUPS = {"IFD0", "ExifIFD", "GPS", "InteropIFD", "IFD1"}
# Groups exiftool decodes from a "Raw profile type <x>" text chunk; that
# chunk is kept verbatim in TextChunks.
RAW_PROFILE_GROUPS = {"IPTC": "iptc", "Photoshop": "8bim"}
# exiftool writes its own toolkit name into every XMP packet.
UNCHECKED_TAGS = {"XMP-x:XMPToolkit"}


@dataclass
class Result:
    src: str
    status: str  # converted | verified-existing | skipped | failed | would-convert ...
    detail: str = ""
    png_bytes: int = 0
    webp_bytes: int = 0
    psnr: float | None = None
    fields: int = 0
    deleted: bool = False


@dataclass
class Plan:
    """What the WebP must contain, worked out from the PNG."""
    text_chunks: dict[str, str]
    assignments: list[tuple[str, str]] = field(default_factory=list)  # (tag, value)
    checks: list[tuple[str, str, str]] = field(default_factory=list)  # (tag, value, mode)
    keywords: list[str] = field(default_factory=list)


# --- exiftool ---------------------------------------------------------------

def exiftool(*args: str) -> subprocess.CompletedProcess:
    return subprocess.run(
        ["exiftool", "-config", str(EXIFTOOL_CONFIG), *args],
        capture_output=True, text=True,
    )


def read_tags(path: Path) -> dict:
    proc = exiftool("-j", "-G1", "-m", "-q", "-q", "--", str(path))
    if proc.returncode != 0:
        raise RuntimeError(f"exiftool could not read {path.name}: {proc.stderr.strip()}")
    tags = json.loads(proc.stdout)[0]
    tags.pop("SourceFile", None)
    return {k: v for k, v in tags.items() if k.split(":", 1)[0] not in IGNORED_GROUPS}


def write(args: list[str], dst: Path) -> None:
    proc = exiftool("-q", "-q", "-m", "-overwrite_original", *args, "--", str(dst))
    if proc.returncode != 0:
        raise RuntimeError(f"exiftool failed: {proc.stderr.strip() or proc.returncode}")


def write_metadata(src: Path, plan: Plan, dst: Path, scratch: Path) -> None:
    # Pass 1: copy XMP and EXIF as they are, and the IPTC date into XMP.
    write(["-tagsFromFile", str(src), "-all:all",
           "-XMP-photoshop:DateCreated<IPTC:DateCreated"], dst)
    # Pass 2: text chunks. Values go through files so that long values
    # (ComfyUI workflows) and newlines survive intact.
    args, files = [], []
    values = [(TEXT_CHUNKS_TAG, json.dumps(plan.text_chunks, ensure_ascii=False))]
    for i, (tag, value) in enumerate(values + plan.assignments):
        path = scratch.with_name(f"{scratch.name}.{i}.txt")
        path.write_text(value, encoding="utf-8")
        files.append(path)
        args.append(f"-{tag}<={path}")
    # Keywords are appended here rather than with "+<IPTC:Keywords" in pass 1:
    # within one -tagsFromFile pass exiftool lets the last source for a list
    # tag win, which would replace the copied dc:Subject instead of adding to it.
    args += [f"-XMP-dc:Subject+={k}" for k in plan.keywords]
    try:
        write(args, dst)
    finally:
        for path in files:
            path.unlink(missing_ok=True)


# --- planning ---------------------------------------------------------------------

def as_text(value) -> str:
    if isinstance(value, list):
        return "\n".join(as_text(v) for v in value)
    return str(value).strip()


def as_list(value) -> list[str]:
    return [as_text(v) for v in value] if isinstance(value, list) else [as_text(value)]


def parse_png_time(value: str) -> datetime | None:
    """PNG "Creation Time" is free text; RFC 1123 is recommended, ISO and EXIF are common."""
    value = value.strip()
    try:
        return email.utils.parsedate_to_datetime(value)  # Sun, 14 Jul 2024 01:10:54 GMT
    except (TypeError, ValueError, IndexError):
        pass
    for parse in (datetime.fromisoformat,
                  lambda v: datetime.strptime(v, "%Y:%m:%d %H:%M:%S")):
        try:
            return parse(value)
        except ValueError:
            pass
    return None


def creation_time_fields(value: str) -> list[tuple[str, str]]:
    """The PNG creation time as XMP CreateDate and EXIF DateTimeOriginal ("date taken")."""
    moment = parse_png_time(value)
    if moment is None:
        return []  # unparseable: kept verbatim in TextChunks only
    local = moment.strftime("%Y:%m:%d %H:%M:%S")
    offset = moment.strftime("%z")
    offset = f"{offset[:3]}:{offset[3:]}" if offset else ""
    fields = [("XMP-xmp:CreateDate", local + offset), ("ExifIFD:DateTimeOriginal", local)]
    if offset:
        fields.append(("ExifIFD:OffsetTimeOriginal", offset))
    return fields


def make_plan(text: dict[str, str], src_tags: dict) -> Plan:
    plan = Plan(text_chunks={k: str(v) for k, v in text.items() if k != XMP_KEYWORD})
    # Fields the PNG's own XMP/EXIF already fill are never overwritten; the
    # text chunk is still kept verbatim in TextChunks.
    taken = {k for k in src_tags
             if k.split(":", 1)[0] in EXIF_GROUPS or k.startswith("XMP-")}
    order = sorted(plan.text_chunks, key=lambda k: (k not in SLOT_PRIORITY,
                                                    SLOT_PRIORITY.index(k) if k in SLOT_PRIORITY else 0))
    for keyword in order:
        if keyword not in TEXT_DESTINATIONS:
            continue
        dests, prefix, mode = TEXT_DESTINATIONS[keyword]
        value = prefix + plan.text_chunks[keyword]
        for dest in dests:
            if dest in taken:
                continue
            taken.add(dest)
            plan.assignments.append((dest, value))
            plan.checks.append((dest, value, mode))
    if "Creation Time" in plan.text_chunks:
        for dest, value in creation_time_fields(plan.text_chunks["Creation Time"]):
            if dest not in taken:
                taken.add(dest)
                plan.assignments.append((dest, value))
                plan.checks.append((dest, value, "eq"))
    if "IPTC:Keywords" in src_tags:
        subjects = set(as_list(src_tags.get("XMP-dc:Subject", [])))
        plan.keywords = [k for k in as_list(src_tags["IPTC:Keywords"]) if k not in subjects]
    return plan


# --- verification -------------------------------------------------------------------

def normalize(name: str) -> str:
    return re.sub(r"[^a-z0-9]", "", name.lower())


def verify_metadata(src_tags: dict, plan: Plan, icc: bytes | None, dst: Path) -> int:
    """Check every metadata field of the PNG is in the WebP; return how many were checked."""
    dst_tags = read_tags(dst)
    problems: list[str] = []
    checked = 0

    # 1. Every text chunk, verbatim.
    try:
        stored = json.loads(as_text(dst_tags.get(TEXT_CHUNKS_TAG, "{}")))
    except json.JSONDecodeError:
        stored = None
    if stored != plan.text_chunks:
        problems.append("text chunks not stored verbatim")
    checked += len(plan.text_chunks)

    # 2. Where the well-known chunks were also written.
    for tag, value, mode in plan.checks:
        if mode == "eq":
            checked += 1
            if tag not in dst_tags:
                problems.append(f"{tag} missing")
            elif as_text(dst_tags[tag]) != value.strip():
                problems.append(f"{tag} differs")

    # 3. Every tag exiftool sees in the PNG.
    stored_keys = {normalize(k) for k in plan.text_chunks}
    for key, value in src_tags.items():
        group, name = key.split(":", 1)
        if key in UNCHECKED_TAGS:
            continue
        checked += 1
        if group.startswith("XMP-") or group in EXIF_GROUPS:
            if key == "XMP-dc:Subject":
                if not set(as_list(value)) <= set(as_list(dst_tags.get(key, []))):
                    problems.append(f"{key} lost entries")
            elif key not in dst_tags:
                problems.append(f"{key} missing")
            elif as_text(dst_tags[key]) != as_text(value):
                problems.append(f"{key} differs")
        elif group.startswith("ICC"):
            continue  # compared byte-for-byte below
        elif group == "PNG":
            if name in PNG_STRUCTURAL:
                continue
            if name == "ModifyDate":
                if "XMP-xmp:ModifyDate" not in dst_tags:
                    problems.append("PNG tIME -> XMP-xmp:ModifyDate missing")
            elif normalize(name) not in stored_keys:
                problems.append(f"{key} not carried")
        elif group in RAW_PROFILE_GROUPS:
            if normalize(f"Raw profile type {RAW_PROFILE_GROUPS[group]}") not in stored_keys:
                problems.append(f"{key} not carried")
        else:
            problems.append(f"{key} not carried (no WebP equivalent known)")

    # 4. IPTC fields also made readable as XMP.
    if "IPTC:DateCreated" in src_tags and "XMP-photoshop:DateCreated" not in dst_tags:
        problems.append("IPTC DateCreated -> XMP-photoshop:DateCreated missing")
    subjects = set(as_list(dst_tags.get("XMP-dc:Subject", [])))
    if "IPTC:Keywords" in src_tags and not set(as_list(src_tags["IPTC:Keywords"])) <= subjects:
        problems.append("IPTC Keywords missing from XMP-dc:Subject")

    # 5. ICC profile, byte for byte.
    with Image.open(dst) as decoded:
        if decoded.info.get("icc_profile") != icc:
            problems.append("ICC profile differs")

    if problems:
        raise RuntimeError("metadata check failed: " + "; ".join(problems))
    return checked


def psnr(a: Image.Image, b: Image.Image) -> float:
    stat = ImageStat.Stat(ImageChops.difference(a, b))
    mse = sum(stat.sum2) / (a.width * a.height * len(stat.sum2))
    return math.inf if mse == 0 else 10 * math.log10(255 ** 2 / mse)


def verify_pixels(reference: Image.Image, webp: Path, min_psnr: float) -> float:
    with Image.open(webp) as decoded:
        decoded.load()
        if decoded.size != reference.size:
            raise RuntimeError(f"WebP is {decoded.size}, PNG is {reference.size}")
        score = psnr(reference, decoded.convert(reference.mode))
    if score < min_psnr:
        raise RuntimeError(f"WebP pixels don't match the PNG (PSNR {score:.1f} dB < "
                           f"--min-psnr {min_psnr:g}); looks like a broken encode")
    return score


# --- conversion -----------------------------------------------------------------

class SkipFile(Exception):
    """The PNG can't be represented as a still WebP; leave it."""


def load_png(path: Path) -> tuple[Image.Image, bytes | None, dict[str, str]]:
    """Decode the PNG into 8-bit RGB/RGBA, plus its ICC profile and text chunks."""
    with Image.open(path) as im:
        if getattr(im, "n_frames", 1) > 1:
            raise SkipFile("animated PNG")
        im.load()
        icc = im.info.get("icc_profile")
        text = dict(im.text)
        has_alpha = im.mode in ("RGBA", "LA", "PA") or "transparency" in im.info
        if im.mode in ("I", "I;16", "I;16B", "I;16L"):
            im = im.point(lambda v: v / 256).convert("L")
        image = im.convert("RGBA" if has_alpha else "RGB")
    return image, icc, text


def convert_one(src: Path, dst: Path, quality: int, min_psnr: float,
                delete: bool, dry_run: bool) -> Result:
    # Short temp name, in the output folder so the final rename stays on one
    # filesystem. (Prompts make some names nearly NAME_MAX bytes long.)
    digest = hashlib.sha1(str(src).encode()).hexdigest()[:12]
    partial = dst.with_name(f".png2webp-{digest}.partial.webp")
    result = Result(str(src), "failed", png_bytes=src.stat().st_size)
    try:
        if len(dst.name.encode()) > NAME_MAX:
            raise SkipFile(f"{dst.name!r} would exceed {NAME_MAX} bytes")
        if not dry_run:
            dst.parent.mkdir(parents=True, exist_ok=True)
        src_tags = read_tags(src)
        image, icc, text = load_png(src)
        plan = make_plan(text, src_tags)
        if dry_run:
            result.status = "would-verify-existing" if dst.exists() else "would-convert"
            return result

        if dst.exists():
            result.fields = verify_metadata(src_tags, plan, icc, dst)
            result.psnr = verify_pixels(image, dst, min_psnr)
            result.status = "verified-existing"
        else:
            options = {"quality": quality, "method": WEBP_METHOD}
            if icc:
                options["icc_profile"] = icc
            image.save(partial, "WEBP", **options)
            write_metadata(src, plan, partial, partial)
            result.fields = verify_metadata(src_tags, plan, icc, partial)
            result.psnr = verify_pixels(image, partial, min_psnr)
            stat = src.stat()
            os.utime(partial, (stat.st_atime, stat.st_mtime))
            os.replace(partial, dst)
            result.status = "converted"

        result.webp_bytes = dst.stat().st_size
        if delete:
            src.unlink()
            result.deleted = True
    except SkipFile as e:
        result.status, result.detail = "skipped", str(e)
    except Exception as e:  # noqa: BLE001 - one bad file must not stop the batch
        result.status, result.detail = "failed", f"{type(e).__name__}: {e}"
    finally:
        partial.unlink(missing_ok=True)
    return result


# --- CLI --------------------------------------------------------------------------

def plan_outputs(paths: list[Path], recursive: bool, output_dir: Path | None,
                 in_place: bool) -> dict[Path, Path]:
    """Map every PNG to convert to the WebP it becomes.

    A folder's PNGs go to FOLDER/png2webp-out/ (subfolders mirrored with -r);
    a file's to png2webp-out/ beside it. -o DIR replaces png2webp-out/ with
    DIR; --in-place writes each WebP next to its PNG.
    """
    def destination(png: Path, base: Path) -> Path:
        if in_place:
            return png.with_suffix(".webp")
        root = output_dir if output_dir else base / OUT_DIR_NAME
        return (root / png.relative_to(base)).with_suffix(".webp")

    outputs: dict[Path, Path] = {}
    for path in paths:
        path = path.resolve()
        if path.is_dir():
            pattern = "**/*" if recursive else "*"
            for png in path.glob(pattern):
                rel_parts = png.relative_to(path).parts
                if (png.is_file() and png.suffix.lower() == ".png"
                        and not png.name.startswith(".")
                        and OUT_DIR_NAME not in rel_parts
                        and not (output_dir and png.is_relative_to(output_dir))):
                    outputs.setdefault(png, destination(png, path))
        else:
            outputs.setdefault(path, destination(path, path.parent))
    return dict(sorted(outputs.items()))


def size(n: int) -> str:
    return f"{n / 1e6:,.1f} MB" if n < 1e9 else f"{n / 1e9:,.2f} GB"


HELP_DESCRIPTION = """\
Convert PNG images to lossy WebP (typically ~10% of the PNG's size) while
carrying ALL of their metadata across: prompts, authors, XMP, EXIF, IPTC,
ICC profiles, A1111 parameters, ComfyUI workflows, any custom text chunk.

Output goes to a png2webp-out/ folder: inside each folder you give it, or
beside each file you give it. Names stay the same apart from the extension
(cat.png -> png2webp-out/cat.webp). Use -o DIR to choose the folder, or
--in-place to put each WebP next to its PNG. After writing each WebP, png2webp reads both files back and checks that every
metadata field of the PNG is in the WebP and that the pixels match (PSNR).
A file that fails any check is reported and its PNG is left untouched.
Originals are only deleted if you pass --delete-originals.

Running it again is safe: PNGs that already have a WebP (in the same output
location) are re-verified against it, not re-encoded."""

HELP_EPILOG = """\
examples:
  png2webp cat.png                     one file      -> png2webp-out/cat.webp
  png2webp a.png b.png c.png           several files -> png2webp-out/a.webp ...
  png2webp ~/Pictures/*.png            a shell glob  -> ~/Pictures/png2webp-out/
  png2webp ~/Pictures/art              a folder      -> ~/Pictures/art/png2webp-out/
  png2webp -r ~/Pictures/art           + subfolders  -> .../png2webp-out/<sub>/x.webp
  png2webp -o ~/Desktop/webp art/      choose the output folder
  png2webp --in-place art/             art/x.png -> art/x.webp
  png2webp -n art/                     dry run: read everything, write nothing
  png2webp -v -q 85 art/               quality 85, one line per file

  Replacing a folder of PNGs with WebPs, safely:
  png2webp --in-place DIR                     1. write and verify the WebPs
  png2webp --in-place --delete-originals DIR  2. re-verify each pair, delete the PNGs

exit status:
  0  every file converted (or was already converted) and verified
  1  at least one file FAILED a check; its PNG was left alone
  2  bad usage, or exiftool is not installed

Needs exiftool (brew install exiftool). How metadata is mapped and
verified: ~/dev/Toolbox/png2webp/README.md"""


def quality_arg(value: str) -> int:
    number = int(value)
    if not 0 <= number <= 100:
        raise argparse.ArgumentTypeError("must be between 0 and 100")
    return number


def positive_int(value: str) -> int:
    number = int(value)
    if number < 1:
        raise argparse.ArgumentTypeError("must be at least 1")
    return number


def main() -> int:
    parser = argparse.ArgumentParser(
        prog="png2webp",
        description=HELP_DESCRIPTION,
        epilog=HELP_EPILOG,
        formatter_class=argparse.RawDescriptionHelpFormatter,
    )
    parser.add_argument("paths", nargs="+", type=Path, metavar="PATH",
                        help="PNG file(s) and/or folder(s). Folders are scanned for *.png "
                             "(not subfolders unless -r)")
    parser.add_argument("-r", "--recursive", action="store_true",
                        help="also convert PNGs in subfolders of any folder given")
    parser.add_argument("-q", "--quality", type=quality_arg, default=DEFAULT_QUALITY, metavar="0-100",
                        help=f"WebP quality; higher is larger and closer to the PNG (default {DEFAULT_QUALITY})")
    where = parser.add_mutually_exclusive_group()
    where.add_argument("-o", "--output-dir", type=Path, metavar="DIR",
                       help=f"write the WebPs here instead of {OUT_DIR_NAME}/ "
                            "(a folder's subfolders are mirrored inside it)")
    where.add_argument("--in-place", action="store_true",
                       help="write each WebP next to its PNG instead of into an output folder")
    parser.add_argument("--delete-originals", action="store_true",
                        help="delete each PNG, but only after its WebP has passed every check")
    parser.add_argument("-n", "--dry-run", action="store_true",
                        help="read every PNG and report what would happen; write nothing")
    parser.add_argument("-j", "--jobs", type=positive_int, default=os.cpu_count() or 4, metavar="N",
                        help=f"files to convert in parallel (default: CPU count, {os.cpu_count()})")
    parser.add_argument("-v", "--verbose", action="store_true",
                        help="print a line for every file (sizes, PSNR, fields verified), "
                             "not just problems")
    parser.add_argument("--min-psnr", type=float, default=DEFAULT_MIN_PSNR, metavar="DB",
                        help=f"sanity check that the WebP's pixels are the PNG's; below this "
                             f"PSNR the file fails as a broken encode. Default {DEFAULT_MIN_PSNR:g} "
                             f"only catches garbage (normal q90 output is ~30-50); 0 disables it")
    args = parser.parse_args()

    if not shutil.which("exiftool"):
        print("exiftool not found on PATH (brew install exiftool)", file=sys.stderr)
        return 2
    bad = [p for p in args.paths
           if not (p.is_dir() or (p.is_file() and p.suffix.lower() == ".png"))]
    if bad:
        for p in bad:
            reason = "no such file or folder" if not p.exists() else "not a .png file or a folder"
            print(f"png2webp: {p}: {reason}", file=sys.stderr)
        return 2
    output_dir = args.output_dir.expanduser().resolve() if args.output_dir else None
    outputs = plan_outputs(args.paths, args.recursive, output_dir, args.in_place)
    if not outputs:
        print("no PNGs found")
        return 0
    clashes: dict[Path, list[Path]] = {}
    for png, webp in outputs.items():
        clashes.setdefault(webp, []).append(png)
    clashes = {webp: pngs for webp, pngs in clashes.items() if len(pngs) > 1}
    if clashes:
        for webp, pngs in list(clashes.items())[:10]:
            print(f"png2webp: {len(pngs)} PNGs would all become {webp}: "
                  + ", ".join(str(p) for p in pngs), file=sys.stderr)
        print("png2webp: give them separate output folders (or drop -o)", file=sys.stderr)
        return 2
    pngs = list(outputs)
    if args.in_place:
        roots = {str(p.resolve() if p.is_dir() else p.resolve().parent) for p in args.paths}
    elif output_dir:
        roots = {str(output_dir)}
    else:
        roots = {str((p.resolve() if p.is_dir() else p.resolve().parent) / OUT_DIR_NAME)
                 for p in args.paths}
    print(f"{len(pngs)} PNG(s), quality {args.quality}, {args.jobs} worker(s)"
          + (", DRY RUN" if args.dry_run else "")
          + (", deleting originals after verification" if args.delete_originals else ""),
          flush=True)
    print("output: " + ", ".join(sorted(roots))
          + (" (next to each PNG)" if args.in_place else ""), flush=True)

    results: list[Result] = []
    with ProcessPoolExecutor(max_workers=args.jobs) as pool:
        futures = [pool.submit(convert_one, png, webp, args.quality, args.min_psnr,
                               args.delete_originals, args.dry_run)
                   for png, webp in outputs.items()]
        for i, future in enumerate(as_completed(futures), 1):
            r = future.result()
            results.append(r)
            name = Path(r.src).name
            if r.status in ("skipped", "failed"):
                print(f"[{i}/{len(pngs)}] {r.status.upper()} {name}: {r.detail}", flush=True)
            elif args.verbose:
                sizes = f" {size(r.png_bytes)} -> {size(r.webp_bytes)}" if r.webp_bytes else ""
                score = f", PSNR {r.psnr:.1f}" if r.psnr not in (None, math.inf) else ""
                fields = f", {r.fields} metadata fields verified" if r.fields else ""
                print(f"[{i}/{len(pngs)}] {r.status} {name}{sizes}{score}{fields}"
                      + (" (PNG deleted)" if r.deleted else ""), flush=True)
            elif i % 250 == 0:
                print(f"[{i}/{len(pngs)}] ...", flush=True)

    counts: dict[str, int] = {}
    for r in results:
        counts[r.status] = counts.get(r.status, 0) + 1
    print("\n" + ", ".join(f"{n} {s}" for s, n in sorted(counts.items())))
    done = [r for r in results if r.status in ("converted", "verified-existing")]
    if done:
        before = sum(r.png_bytes for r in done)
        after = sum(r.webp_bytes for r in done)
        scores = [r.psnr for r in done if r.psnr not in (None, math.inf)]
        print(f"PNG {size(before)} -> WebP {size(after)} ({after / before:.1%})"
              + (f", lowest PSNR {min(scores):.1f} dB" if scores else "")
              + f", {sum(r.fields for r in done):,} metadata fields verified")
        low = sorted((r for r in done if r.psnr is not None and r.psnr < LOW_PSNR_REPORT),
                     key=lambda r: r.psnr)
        if low:
            print(f"\n{len(low)} file(s) below {LOW_PSNR_REPORT:g} dB PSNR (the lossiest; "
                  f"worth a look, or use a higher -q):")
            for r in low[:15]:
                print(f"  {r.psnr:5.1f} dB  {r.src}")
            if len(low) > 15:
                print(f"  ... and {len(low) - 15} more")
        deleted = sum(r.deleted for r in done)
        if deleted:
            print(f"deleted {deleted} original PNG(s)")
    return 1 if counts.get("failed") else 0


if __name__ == "__main__":
    sys.exit(main())
