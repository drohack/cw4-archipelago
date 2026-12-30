"""Check that new map pictures line up with the pins of the Visual Tracker pack.

    py -3.13 tools/check_map_shots.py [--shots DIR] [--limit CELLS]

For each <specifier>.png in DIR (default .aptest/map-shots, where
tools/map-shot.sh writes): the size is 8 pixels per cell, and every totem and
cache icon has its centre within the limit of the middle of its cell in
visual-tracker/cells.json. These icons are symmetric, so their centre is the
point around which the picture changes least when turned by 180 degrees.

Needs numpy and Pillow.
"""

import argparse
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image

import build_visual_pack as pack

REPO = Path(__file__).resolve().parent.parent
RADIUS = 11     # pixels around the centre that are compared, inside the icon
REACH = 7       # pixels searched in each direction
STEP = 0.5      # a centre can lie on a pixel or between two


def icon_offset(picture, x, y):
    """(dx, dy) in pixels from (x, y) to the symmetry centre next to it.

    picture must reach RADIUS + REACH pixels beyond (x, y) on every side."""
    best = None
    for dy in np.arange(-REACH, REACH + STEP, STEP):
        for dx in np.arange(-REACH, REACH + STEP, STEP):
            cx, cy = x + dx, y + dy
            x0, y0 = int(np.ceil(cx - RADIUS)), int(np.ceil(cy - RADIUS))
            x1, y1 = int(round(2 * cx - x0)), int(round(2 * cy - y0))
            part = picture[y0:y1, x0:x1]
            error = np.abs(part - part[::-1, ::-1]).mean()
            if best is None or error < best[0]:
                best = (error, float(dx), float(dy))
    return best[1:]


def check(path, mission, limit):
    """(problems, icons measured) for one picture."""
    ppc = pack.PIXELS_PER_CELL
    width, height = mission["cells"]
    with Image.open(path) as im:
        size = im.size
        pixels = np.asarray(im.convert("RGB")).astype(float)
    if size != (width * ppc, height * ppc):
        return [f"size {size[0]}x{size[1]}, expected {width * ppc}x{height * ppc}"], 0

    pad = RADIUS + REACH + 1
    pixels = np.pad(pixels, ((pad, pad), (pad, pad), (0, 0)))
    problems, measured = [], 0
    for kind in ("Cache", "Totem"):
        for n, (x, y) in enumerate(mission[kind], 1):
            px, py = x * ppc + ppc // 2, (height - 1 - y) * ppc + ppc // 2
            dx, dy = icon_offset(pixels, px + pad, py + pad)
            measured += 1
            if max(abs(dx), abs(dy)) / ppc > limit:
                problems.append(f"{kind} {n} is {dx / ppc:+.2f}, {dy / ppc:+.2f} cells off (right, down)")
    return problems, measured


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--shots", type=Path, default=REPO / ".aptest" / "map-shots")
    ap.add_argument("--limit", type=float, default=0.1, help="in cells")
    args = ap.parse_args()

    missions = pack.load_cells()
    failed = icons = 0
    shots = sorted(args.shots.glob("*.png"))
    for path in shots:
        if path.stem in missions:
            problems, measured = check(path, missions[path.stem], args.limit)
        else:
            problems, measured = ["not a mission in cells.json"], 0
        icons += measured
        failed += bool(problems)
        print(f"{'FAIL' if problems else 'ok':4} {path.stem}: {measured} icons measured"
              + "".join(f"\n       {p}" for p in problems), flush=True)
    print(f"Done: {len(shots)} pictures, {icons} icons measured, {failed} failed")
    if not icons:
        print("FAIL: nothing was measured", file=sys.stderr)
    return 1 if failed or not icons else 0


if __name__ == "__main__":
    sys.exit(main())
