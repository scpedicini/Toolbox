# Toolbox

Small personal command-line tools, one folder each.

| Tool | What it does |
|---|---|
| [png2webp](png2webp/) | Convert PNGs to lossy WebP (q90), carrying and verifying all of their metadata. |
| [dotnet/](dotnet/) | The original contents of this repo: a .NET helper library (`Toolbox.sln`). Kept for reference. |

## Adding a tool

1. Make a folder: `mytool/mytool.py`.
2. Give it uv's inline-script header, so the script brings its own dependencies:

   ```python
   #!/usr/bin/env -S uv run --script
   # /// script
   # requires-python = ">=3.12"
   # dependencies = ["pillow"]
   # ///
   ```

3. `chmod +x mytool/mytool.py`
4. `ln -s ~/dev/Toolbox/mytool/mytool.py ~/bin/mytool`

uv caches the environment, edits to the script take effect on the next run,
and it works from any directory. If a tool outgrows one file, give its
folder a `pyproject.toml` and point the `~/bin` symlink at a small wrapper
that runs `uv run --project <folder> ...`.
