"""Build cw4-visual-tracker.zip, the map pack for Archipelago's Visual Tracker.

    py -3.13 tools/build_visual_pack.py [--ap DIR] [--out FILE]

Inputs are visual-tracker/ (pictures and check cells) and the apworld's own
location tables, which need an Archipelago checkout (--ap) for BaseClasses. The
pack version is the apworld's world_version.

The layout rules and the reasons for them are in docs/visual-tracker.md, "How
CW4 maps onto it". The same inputs always give the same bytes.

Importing this module needs only the standard library and no Archipelago.
"""
import argparse
import importlib
import json
import os
import sys
import types
import zipfile

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
IMAGES = os.path.join(REPO, "visual-tracker", "images")
CELLS = os.path.join(REPO, "visual-tracker", "cells.json")
WORLD = os.path.join(REPO, "apworld", "cw4")

GAME = "Creeper World 4"
CAMPAIGN_FOLDER = "Farsite Expedition"
SPAN_FOLDER = "SPAN Experiments"
INSTANCE_KINDS = ("Cache", "Totem", "Nullify")

# All in image pixels unless said otherwise.
PIXELS_PER_CELL = 8
BORDER = 5              # the tracker draws this much outside every pin
GAP = 8                 # kept clear around the single checks
SIZE_STEP = 2           # even sizes keep half a pin whole
PREFERRED_MIN_SIZE = 32
SMALLEST_SIZE = 16      # a map that needs less stops the build
VIEW = (520, 454)       # screen pixels: the map area in the tracker's default window
SCREEN_PIN = 20         # screen pixels: a pin with its border in that window


def load_cells():
    """{specifier: {"cells": [W, H], "Cache": [[x, y], ...], "Totem", "Nullify"}}"""
    with open(CELLS, encoding="utf-8") as f:
        return json.load(f)["missions"]


def load_tables(ap):
    """The module cw4.locations, without running the world's __init__."""
    if not os.path.isfile(os.path.join(ap, "BaseClasses.py")):
        raise FileNotFoundError("no Archipelago checkout at %s" % ap)
    sys.path.insert(0, os.path.abspath(ap))
    world = types.ModuleType("cw4")
    world.__path__ = [WORLD]
    sys.modules["cw4"] = world
    return importlib.import_module("cw4.locations")


def world_version():
    with open(os.path.join(WORLD, "archipelago.json"), encoding="utf-8") as f:
        return json.load(f)["world_version"]


def jpeg_size(data):
    """Width and height from a JPG's frame header. ValueError if there is none,
    or if the file is cut off."""
    if not data.endswith(b"\xff\xd9"):
        raise ValueError("no end of a JPG: not one, or cut off")
    i = 2
    while data[:2] == b"\xff\xd8" and data[i:i + 1] == b"\xff" and i + 9 <= len(data):
        if data[i + 1] in (0xC0, 0xC1, 0xC2):
            return int.from_bytes(data[i + 7:i + 9], "big"), int.from_bytes(data[i + 5:i + 7], "big")
        i += 2 + int.from_bytes(data[i + 2:i + 4], "big")
    raise ValueError("not a JPG with a frame header")


# ------------------------------------------------------------------- layout
# A pin is (x, y, size): its centre and its size without the border.

def preferred_size(width, height):
    scale = min(VIEW[0] / width, VIEW[1] / height)
    size = SIZE_STEP * round((SCREEN_PIN / scale - 2 * BORDER) / SIZE_STEP)
    return max(PREFERRED_MIN_SIZE, size)


def crowded(a, b):
    """Whether two pins, borders included, cover a centre or overlap by more
    than a quarter of the smaller one."""
    half_a, half_b = a[2] // 2 + BORDER, b[2] // 2 + BORDER
    dx, dy = abs(a[0] - b[0]), abs(a[1] - b[1])
    if max(dx, dy) <= max(half_a, half_b):
        return True
    small = 2 * min(half_a, half_b)
    across = max(0, min(half_a + half_b - dx, small))
    down = max(0, min(half_a + half_b - dy, small))
    return 4 * across * down > small * small


def clear(a, b):
    """Whether GAP pixels or more separate two pins, borders included."""
    distance = max(abs(a[0] - b[0]), abs(a[1] - b[1]))
    return distance >= a[2] // 2 + b[2] // 2 + 2 * BORDER + GAP


def corner_rows(count, width, height, size):
    """A row of pins in each corner: top left, top right, bottom left, bottom right."""
    half = size // 2 + BORDER
    first, step = GAP + half, 2 * half + GAP
    for y in (first, height - first):
        yield [(first + i * step, y, size) for i in range(count)]
        yield [(width - first - (count - 1 - i) * step, y, size) for i in range(count)]


def lay_out(centres, singles, width, height):
    """(map size, instance pins, single pins) for the largest size that fits."""
    for size in range(preferred_size(width, height), SMALLEST_SIZE - 1, -SIZE_STEP):
        # A pin that would stick out of the picture gets a smaller size of its own.
        pins = [(x, y, min(size, 2 * (min(x, y, width - x, height - y) - BORDER)))
                for x, y in centres]
        if any(pin[2] < SMALLEST_SIZE for pin in pins):
            break
        if any(crowded(a, b) for i, a in enumerate(pins) for b in pins[:i]):
            continue
        for row in corner_rows(singles, width, height, size):
            if all(clear(a, b) for a in row for b in pins):
                return size, pins, row
    raise ValueError("no pin size of %d or more fits" % SMALLEST_SIZE)


# --------------------------------------------------------------------- pack

def build_tab(title, specifier, names, record):
    """One mission's tab. `names` are its locations in table order, which puts
    the instance checks before the single ones."""
    columns, rows = record["cells"]
    centres = []
    for name in names:
        kind, _, number = name.rsplit(" - ", 1)[1].partition(" ")
        if kind in INSTANCE_KINDS:
            x, y = record[kind][int(number) - 1]
            centres.append((x * PIXELS_PER_CELL + PIXELS_PER_CELL // 2,
                            (rows - 1 - y) * PIXELS_PER_CELL + PIXELS_PER_CELL // 2))
    try:
        size, pins, row = lay_out(centres, len(names) - len(centres),
                                  columns * PIXELS_PER_CELL, rows * PIXELS_PER_CELL)
    except ValueError as e:
        raise ValueError("%s: %s" % (specifier, e)) from e

    markers = []
    for name, (x, y, own_size) in zip(names, pins + row):
        marker = {"x": x, "y": y, "locations": [name]}
        if own_size != size:
            marker["size"] = own_size
        markers.append(marker)
    return {"name": title, "map_page_keys": [specifier],
            "image": "images/%s.jpg" % specifier, "location_size": size,
            "markers": markers}


def build_mapping(tables, cells, version):
    """The mapping.json object. `tables` is what load_tables returns."""
    folders = {CAMPAIGN_FOLDER: [], SPAN_FOLDER: []}
    for mission in tables.ALL_MISSION_NUMBERS:
        specifier = tables.mission_specifier(mission)
        folder = SPAN_FOLDER if mission in tables.SPAN_MISSION_NUMBERS else CAMPAIGN_FOLDER
        folders[folder].append(build_tab(
            tables.ALL_MISSION_TITLES[mission], specifier,
            tables.LOCATIONS_PER_MISSION[mission], cells[specifier]))
    return {"game": GAME, "pack_version": version,
            "tabs": [{"name": name, "tabs": tabs} for name, tabs in folders.items()]}


def check_pictures(cells):
    """ValueError unless every mission's picture has the size its map needs."""
    for specifier, record in cells.items():
        with open(os.path.join(IMAGES, specifier + ".jpg"), "rb") as f:
            data = f.read()
        want = tuple(n * PIXELS_PER_CELL for n in record["cells"])
        try:
            size = jpeg_size(data)
        except ValueError as e:
            raise ValueError("%s.jpg: %s" % (specifier, e)) from e
        if size != want:
            raise ValueError("%s.jpg is %dx%d, its map needs %dx%d" % ((specifier,) + size + want))


def write_pack(path, mapping):
    """Write the zip. Everything that could vary between two builds or two
    systems is fixed, and nothing is compressed: JPGs do not shrink."""
    entries = [("mapping.json", json.dumps(mapping, indent=1).encode("ascii"))]
    for folder in mapping["tabs"]:
        for tab in folder["tabs"]:
            with open(os.path.join(IMAGES, os.path.basename(tab["image"])), "rb") as f:
                entries.append((tab["image"], f.read()))
    try:
        with zipfile.ZipFile(path, "w", zipfile.ZIP_STORED) as z:
            for name, data in entries:
                info = zipfile.ZipInfo(name, (1980, 1, 1, 0, 0, 0))
                info.create_system = 3
                info.external_attr = 0o644 << 16
                z.writestr(info, data)
    except BaseException:
        if os.path.exists(path):
            os.remove(path)
        raise


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--ap", default=os.path.join(REPO, "Archipelago"),
                        help="Archipelago checkout (default: Archipelago/ in this repo)")
    parser.add_argument("--out", default=os.path.join(REPO, "dist", "cw4-visual-tracker.zip"))
    args = parser.parse_args(argv)
    try:
        # A failed build must not leave an older pack that looks like its result.
        if os.path.exists(args.out):
            os.remove(args.out)
        cells = load_cells()
        mapping = build_mapping(load_tables(args.ap), cells, world_version())
        check_pictures(cells)
        os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
        write_pack(args.out, mapping)
    except (OSError, ValueError) as e:
        sys.exit("FAIL: %s" % e)
    tabs = [tab for folder in mapping["tabs"] for tab in folder["tabs"]]
    print("Done: %d maps, %d pins, %d bytes -> %s"
          % (len(tabs), sum(len(tab["markers"]) for tab in tabs),
             os.path.getsize(args.out), args.out), flush=True)


if __name__ == "__main__":
    main()
