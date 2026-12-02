# png2webp

Converts PNGs to lossy WebP (quality 90, method 6) and carries all of their
metadata across. Written for the Midjourney archive, where the prompt lives in
PNG text chunks that a plain re-encode drops.

```
png2webp [-r] [-o DIR | --in-place] [--delete-originals] [-n] [-q 0-100] [-j N] [-v] [--min-psnr DB] PATH...
```

`PATH` can be one file, several files, a shell glob, one or more folders,
or a mix. `png2webp --help` has examples.

**Where output goes**

| Command | Output |
|---|---|
| `png2webp art/` | `art/png2webp-out/x.webp` |
| `png2webp -r art/` | `art/png2webp-out/x.webp`, `art/png2webp-out/sub/y.webp` |
| `png2webp cat.png` | `png2webp-out/cat.webp` (beside the file) |
| `png2webp -o ~/Desktop/w art/` | `~/Desktop/w/x.webp` |
| `png2webp --in-place art/` | `art/x.webp`, next to `art/x.png` |

Names stay the same apart from the extension. `png2webp-out/` folders are
never scanned as input. If two PNGs would produce the same output file (for
example `a/x.png` and `b/x.png` with `-o`), it stops before converting anything.

**Other options**

- `-n` / `--dry-run`: read every PNG, write nothing
- `--delete-originals`: delete each PNG once its WebP has passed every check
- `-q`: WebP quality (default 90)
- `-v`: one line per file (size before/after, PSNR, metadata fields verified)
- `--min-psnr`: see Verification. `0` turns the pixel check off.
- Exit status: 0 all good, 1 some file failed a check, 2 bad usage or exiftool missing

Needs `uv` and `exiftool` (`brew install exiftool`). Symlinked as
`~/bin/png2webp`. `png2webp.exiftool_config` must stay next to the script.

## Where the metadata goes

WebP has no PNG text chunks and no IPTC, so:

1. **Every PNG text chunk is stored verbatim**, under its original name, as
   JSON in one XMP field, `png2webp:TextChunks`. This is the lossless copy.
   Read it with
   `exiftool -config png2webp.exiftool_config -XMP-png2webp:TextChunks file.webp`.
2. **Well-known chunks are also written where other software looks for them:**

   | PNG text chunk | WebP field |
   |---|---|
   | `Description` (Midjourney prompt) | XMP `dc:Description`, EXIF `ImageDescription` |
   | `Title` | XMP `dc:Title` |
   | `Author` (Midjourney Discord link) | XMP `dc:Creator`, EXIF `Artist` |
   | `Copyright` | XMP `dc:Rights`, EXIF `Copyright` |
   | `Comment` | XMP `exif:UserComment` (+ EXIF `UserComment` if free) |
   | `Software` | XMP `xmp:CreatorTool`, EXIF `Software` |
   | `Creation Time` | XMP `xmp:CreateDate`, EXIF `DateTimeOriginal` ("date taken") + `OffsetTimeOriginal`, if it parses as a date (RFC 1123, ISO or EXIF format) |
   | `parameters` (Automatic1111) | EXIF `UserComment`, which is A1111's own WebP convention |
   | `prompt` / `workflow` (ComfyUI) | EXIF `Model` = `prompt:<json>` / `Make` = `workflow:<json>`, which is ComfyUI's own WebP convention |

3. **XMP and EXIF already inside the PNG are copied as they are** (e.g. the
   Midjourney job ID in `dc:Subject`). If the PNG's own XMP/EXIF already
   fills one of the fields in the table, that value is kept, and the text
   chunk lives on in `TextChunks`.
4. IPTC `DateCreated` → XMP `photoshop:DateCreated`. IPTC `Keywords` are
   added to XMP `dc:Subject`. The raw IPTC block is itself a text chunk, so
   it's in `TextChunks` too.
5. The ICC profile is embedded by the encoder. The PNG `tIME` chunk becomes XMP `xmp:ModifyDate`.

Pixel-format chunks (gamma, chromaticities, DPI, background colour) have no
WebP equivalent and don't change the pixel values, so they aren't carried.

## Verification (every file, every time)

A WebP is written under a temporary name. Then the tool reads the metadata
of both the PNG and the WebP and checks that **every field in the PNG is in
the WebP**:

- every text chunk, byte for byte, in `TextChunks`
- every field from the table above
- every XMP and EXIF tag
- the ICC profile, byte for byte
- anything else exiftool reports in the PNG (a field it can't place fails the file)

It also decodes the WebP and checks that its dimensions match and that its
pixels are recognisably the PNG's: PSNR ≥ `--min-psnr`, default 20 dB. That
only catches a broken encode (garbled or wrong pixels score ~10–15 dB). It
does not catch ordinary lossiness, since q90 output lands around 30–50 dB.

Only after all of that does the WebP get its final name and the PNG's
modification time. If any check fails, the PNG is left alone and the file
is reported as `FAILED`. After the run, files under 32 dB PSNR are listed
as the lossiest, in case you want to look at them or re-run them with a
higher `-q`.

Running again re-verifies existing WebPs against their PNGs instead of
re-encoding them. So the safe way to replace a folder of PNGs with WebPs is:

```
png2webp --in-place DIR                       # write WebPs next to the PNGs
png2webp --in-place --delete-originals DIR    # re-check every pair, then delete the PNGs
```

The only files skipped are animated PNGs, and names whose `.webp` form would
exceed 255 bytes.

## Not handled (deferred)

- Finder's "Date Created" isn't copied, only the modification time.
- Non-sRGB gamma/chromaticity chunks are dropped (the pixel values are kept
  as they are, so such a PNG may look slightly different in viewers that
  honour gAMA). None of the Midjourney files have one.
- ComfyUI images store the workflow twice (EXIF `Make` + `TextChunks`). That
  adds a few hundred KB for big workflows.
