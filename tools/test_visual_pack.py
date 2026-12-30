"""Tests for the Visual Tracker pack: what tools/build_visual_pack.py makes from
this tree, and that tools/gen_visual_pack_cells.py refuses bad dumps.

    py -3.13 -m unittest discover -s tools -p "test_visual_pack.py"

Needs an Archipelago checkout in Archipelago/ and fails without one: the tracker
drops a misspelt location without a message, so a skipped test would hide exactly
what this is for.

problems() is written from docs/visual-tracker.md and shares no layout code with
the builder. The Mutations tests prove that it can fail.
"""
import contextlib
import copy
import io
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
import zipfile

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_visual_pack as pack  # noqa: E402
import gen_visual_pack_cells as gen  # noqa: E402

AP = os.path.join(pack.REPO, "Archipelago")
MAP_CELLS = os.path.join(pack.REPO, "src", "CW4Archipelago.Core", "MapCells.cs")
KINDS = ("Cache", "Totem", "Nullify")
SINGLES = ("Reclaim", "Custom", "Mission Complete")

# The maps where crowding takes the pin size below the formula's, and the one
# whose single checks do not fit in the top left corner.
SHRUNK = {"story4": 36, "knucracker18": 86, "knucracker20": 78}
TOP_RIGHT = ("story9",)

TABLES = None
CELLS = None
MAPPING = None


def setUpModule():
    global TABLES, CELLS, MAPPING
    TABLES = pack.load_tables(AP)
    CELLS = pack.load_cells()
    MAPPING = pack.build_mapping(TABLES, CELLS, "9.9.9")


def check_name(marker):
    """("Totem", 2) for "Home - Totem 2", ("Reclaim", None) for a single check."""
    tail = marker["locations"][0].rsplit(" - ", 1)[1]
    numbered = re.fullmatch(r"(Cache|Totem|Nullify) (\d+)", tail)
    return (numbered[1], int(numbered[2])) if numbered else (tail, None)


def box(marker, tab):
    """Left, top, right, bottom of a pin with the tracker's 5 pixel border."""
    half = marker.get("size", tab["location_size"]) / 2 + 5
    x, y = marker["x"], marker["y"]
    return x - half, y - half, x + half, y + half


def separation(a, b):
    """Pixels between two boxes on the axis that keeps them furthest apart."""
    return max(b[0] - a[2], a[0] - b[2], b[1] - a[3], a[1] - b[3])


def usual_size(width, height):
    """The pin size on a picture of this size when no pins crowd each other."""
    scale = min(520 / width, 454 / height)
    return max(32, 2 * round((20 / scale - 10) / 2))


def pair_problem(a, b, box_a, box_b):
    for (one, other) in ((a, box_b), (b, box_a)):
        if other[0] <= one["x"] <= other[2] and other[1] <= one["y"] <= other[3]:
            return "covered centre"
    across = min(box_a[2], box_b[2]) - max(box_a[0], box_b[0])
    down = min(box_a[3], box_b[3]) - max(box_a[1], box_b[1])
    smaller = min(box_a[2] - box_a[0], box_b[2] - box_b[0])
    if across > 0 and down > 0 and across * down > smaller * smaller / 4:
        return "overlap"
    return None


def tab_problems(tab, mission):
    """What is wrong with one mission's tab, as "rule: detail" lines."""
    specifier = TABLES.mission_specifier(mission)
    title = TABLES.ALL_MISSION_TITLES[mission]
    width, height = (n * 8 for n in CELLS[specifier]["cells"])
    out = []

    if set(tab) != {"name", "map_page_keys", "image", "location_size", "markers"} or any(
            set(m) - {"size"} != {"x", "y", "locations"} for m in tab["markers"]):
        out.append("fields: %s has others than the design's" % title)
    if tab["location_size"] != SHRUNK.get(specifier, usual_size(width, height)):
        out.append("size: %s has %s" % (title, tab["location_size"]))
    if tab["name"] != title:
        out.append("title: %s" % tab["name"])
    if tab["map_page_keys"] != [specifier]:
        out.append("key: %s has %s" % (title, tab["map_page_keys"]))
    if tab["image"] != "images/%s.jpg" % specifier:
        out.append("image: %s has %s" % (title, tab["image"]))

    markers = tab["markers"]
    names = [m["locations"][0] for m in markers]
    if names != TABLES.LOCATIONS_PER_MISSION[mission] or any(
            len(m["locations"]) != 1 for m in markers):
        out.append("locations: %s does not hold its own, once each, in order" % title)

    boxes = [box(m, tab) for m in markers]
    for marker, edges in zip(markers, boxes):
        kind, number = check_name(marker)
        if kind in KINDS:
            cells = CELLS[specifier][kind]
            cell = cells[number - 1] if number <= len(cells) else (-1, -1)
            want = (cell[0] * 8 + 4, (CELLS[specifier]["cells"][1] - 1 - cell[1]) * 8 + 4)
            if (marker["x"], marker["y"]) != want:
                out.append("position: %s is not at %s" % (marker["locations"][0], want))
        if edges[0] < 0 or edges[1] < 0 or edges[2] > width or edges[3] > height:
            out.append("edge: %s sticks out" % marker["locations"][0])

    if len({(int(m["x"]), int(m["y"])) for m in markers}) != len(markers):
        out.append("same point: %s" % title)
    for i, marker in enumerate(markers):
        for j in range(i):
            found = pair_problem(marker, markers[j], boxes[i], boxes[j])
            if found:
                out.append("%s: %s and %s" % (found, names[i], names[j]))

    singles = [i for i, m in enumerate(markers) if check_name(m)[0] in SINGLES]
    kinds = [check_name(markers[i])[0] for i in singles]
    if kinds != [k for k in SINGLES if k in kinds]:
        out.append("single order: %s" % title)
    if singles:
        left, top, _, _ = boxes[singles[0]]
        right = boxes[singles[-1]][2]
        if top != 8 or (width - right if specifier in TOP_RIGHT else left) != 8:
            out.append("corner: %s" % title)
    for i, j in zip(singles, singles[1:]):
        if markers[i]["y"] != markers[j]["y"] or boxes[j][0] - boxes[i][2] != 8:
            out.append("single row: %s" % title)
    for i in singles:
        if any(separation(boxes[i], boxes[j]) < 8
               for j in range(len(markers)) if j not in singles):
            out.append("single clearance: %s" % names[i])
    return out


def problems(mapping):
    """Everything in a mapping.json that breaks docs/visual-tracker.md."""
    out = []
    folders = mapping["tabs"]
    if [set(f) for f in folders] != [{"name", "tabs"}] * 2:
        return ["folders: want two, with a name and tabs only"]
    if [f["name"] for f in folders] != ["Farsite Expedition", "SPAN Experiments"]:
        out.append("folders: %s" % [f["name"] for f in folders])
    missions = list(range(1, 21)), list(TABLES.SPAN_MISSION_NUMBERS)
    if [len(f["tabs"]) for f in folders] != [len(m) for m in missions]:
        return out + ["folders: wrong number of missions"]

    tabs = folders[0]["tabs"] + folders[1]["tabs"]
    placed = [name for tab in tabs for m in tab["markers"] for name in m["locations"]]
    known = set(TABLES.LOCATION_NAME_TO_ID)
    out += ["missing: %s" % n for n in sorted(known - set(placed))]
    out += ["unknown: %s" % n for n in sorted(set(placed) - known)]
    out += ["twice: %s" % n for n in sorted(set(placed)) if placed.count(n) > 1]

    # The tracker matches tab names and keys alike, ignoring case.
    words = [w.lower() for tab in tabs for w in [tab["name"]] + tab["map_page_keys"]]
    words += [f["name"].lower() for f in folders]
    if len(set(words)) != len(words):
        out.append("tab words: a title or key is not unique")

    for tab, mission in zip(tabs, missions[0] + missions[1]):
        out += tab_problems(tab, mission)
    return out


def tab_of(mapping, specifier):
    return next(tab for folder in mapping["tabs"] for tab in folder["tabs"]
                if tab["image"] == "images/%s.jpg" % specifier)


class Content(unittest.TestCase):
    maxDiff = None

    def test_the_pack_follows_every_rule(self):
        self.assertEqual(problems(MAPPING), [])

    def test_root(self):
        self.assertEqual(set(MAPPING), {"game", "pack_version", "tabs"})
        self.assertEqual(MAPPING["game"], "Creeper World 4")
        self.assertEqual(MAPPING["pack_version"], "9.9.9")

    def test_worked_example_of_the_design(self):
        """Home, from docs/visual-tracker.md."""
        self.assertEqual(tab_of(MAPPING, "story2"), {
            "name": "Home", "map_page_keys": ["story2"], "image": "images/story2.jpg",
            "location_size": 46, "markers": [
                {"x": 1164, "y": 228, "locations": ["Home - Cache 1"]},
                {"x": 1116, "y": 748, "locations": ["Home - Totem 1"]},
                {"x": 284, "y": 740, "locations": ["Home - Totem 2"]},
                {"x": 348, "y": 652, "locations": ["Home - Nullify 1"]},
                {"x": 36, "y": 36, "locations": ["Home - Mission Complete"]}]})

    def test_a_map_without_room_stops_the_build(self):
        record = {"cells": [100, 100], "Cache": [[0, 0]], "Totem": [], "Nullify": []}
        with self.assertRaisesRegex(ValueError, "somewhere"):
            pack.build_tab("T", "somewhere", ["T - Cache 1"], record)


class Cells(unittest.TestCase):
    def test_counts_and_instance_order(self):
        self.assertEqual(list(CELLS), [TABLES.mission_specifier(n)
                                       for n in TABLES.ALL_MISSION_NUMBERS])
        for mission in TABLES.ALL_MISSION_NUMBERS:
            record = CELLS[TABLES.mission_specifier(mission)]
            self.assertEqual(tuple(len(record[k]) for k in KINDS),
                             tuple(TABLES.ALL_INSTANCE_COUNTS[mission]), mission)
            for kind in KINDS:
                self.assertEqual(record[kind],
                                 sorted(record[kind], key=lambda c: (c[1], c[0])))

    def test_caches_equal_the_mods_own_table(self):
        with open(MAP_CELLS, encoding="utf-8") as f:
            rows = re.findall(r"\[(\d+)\] = new\[\] \{ (.*?) \}", f.read())
        listed = {int(n): [[int(v) for v in cell.split(",")]
                           for cell in re.findall(r'"(.*?)"', cells)] for n, cells in rows}
        self.assertEqual(listed, {n: CELLS["story%d" % n]["Cache"] for n in range(1, 21)
                                  if CELLS["story%d" % n]["Cache"]})


class Mutations(unittest.TestCase):
    """Each mistake the tracker would not report must be reported by problems()."""

    def report(self, change):
        mapping = copy.deepcopy(MAPPING)
        change(mapping)
        return {line.split(":")[0] for line in problems(mapping)}

    def test_a_moved_pin(self):
        def change(mapping):
            tab_of(mapping, "story4")["markers"][0]["x"] += 8
        self.assertEqual(self.report(change), {"position"})

    def test_two_swapped_totems(self):
        def change(mapping):
            a, b = tab_of(mapping, "story2")["markers"][1:3]
            a["x"], a["y"], b["x"], b["y"] = b["x"], b["y"], a["x"], a["y"]
        self.assertEqual(self.report(change), {"position"})

    def test_a_misspelt_name(self):
        def change(mapping):
            tab_of(mapping, "story4")["markers"][0]["locations"][0] += "x"
        self.assertEqual(self.report(change), {"missing", "unknown", "locations"})

    def test_a_repeated_point(self):
        def change(mapping):
            markers = tab_of(mapping, "story4")["markers"]
            markers[-1].update(x=markers[0]["x"], y=markers[0]["y"])
        self.assertIn("same point", self.report(change))

    def test_a_pin_in_the_wrong_mission(self):
        def change(mapping):
            marker = tab_of(mapping, "story4")["markers"].pop()
            tab_of(mapping, "story5")["markers"].append(marker)
        reported = self.report(change)
        self.assertIn("locations", reported)
        self.assertNotIn("missing", reported)

    def test_pins_that_are_too_large(self):
        def change(mapping):
            tab_of(mapping, "story4")["location_size"] = 60
        self.assertIn("covered centre", self.report(change))

    def test_pins_that_overlap_too_much(self):
        def change(mapping):
            tab_of(mapping, "story6")["location_size"] += 4
        self.assertIn("overlap", self.report(change))

    def test_a_pin_over_the_edge(self):
        def change(mapping):
            for marker in tab_of(mapping, "knucracker16")["markers"]:
                marker.pop("size", None)
        self.assertIn("edge", self.report(change))

    def test_pins_of_another_size(self):
        for size in (44, 48):
            def change(mapping):
                tab_of(mapping, "story2")["location_size"] = size
            with self.subTest(size):
                self.assertIn("size", self.report(change))

    def test_single_checks_elsewhere(self):
        def change(mapping):
            tab_of(mapping, "story2")["markers"][-1].update(x=1400, y=900)
        self.assertEqual(self.report(change), {"corner"})

    def test_a_field_that_makes_a_map_a_folder(self):
        def change(mapping):
            tab_of(mapping, "story2")["tabs"] = []
        self.assertEqual(self.report(change), {"fields"})

    def test_a_wrong_key(self):
        def change(mapping):
            tab_of(mapping, "story4")["map_page_keys"] = ["Story4 "]
        self.assertEqual(self.report(change), {"key"})

    def test_a_missing_location(self):
        def change(mapping):
            tab_of(mapping, "story4")["markers"].pop()
        self.assertEqual(self.report(change), {"missing", "locations"})


class Files(unittest.TestCase):
    """The zip and the two command lines, in a folder of their own."""

    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.tmp = folder.name

    def refused(self, main, *argv):
        """The message a command line stops with."""
        with self.assertRaises(SystemExit) as stopped:
            main(list(argv))
        self.assertIsInstance(stopped.exception.code, str)
        return stopped.exception.code

    def point_at(self, module, name, value):
        self.addCleanup(setattr, module, name, getattr(module, name))
        setattr(module, name, value)

    def read(self, path):
        with open(path, "rb") as f:
            return f.read()


class Zip(Files):
    def test_the_command_builds_the_pack_the_same_every_time(self):
        built = os.path.join(self.tmp, "new folder", "a.zip")
        run = subprocess.run(
            [sys.executable, os.path.join(pack.REPO, "tools", "build_visual_pack.py"),
             "--ap", AP, "--out", built], capture_output=True, text=True)
        self.assertEqual(run.returncode, 0, run.stderr)
        pins = len(TABLES.LOCATION_NAME_TO_ID)
        self.assertIn("Done: %d maps, %d pins, %d bytes" % (
            len(CELLS), pins, os.path.getsize(built)), run.stdout)

        again = os.path.join(self.tmp, "b.zip")
        mapping = pack.build_mapping(TABLES, CELLS, pack.world_version())
        pack.write_pack(again, mapping)
        self.assertTrue(self.read(built) == self.read(again), "two builds differ")

        with zipfile.ZipFile(built) as z:
            self.assertEqual(json.loads(z.read("mapping.json")), mapping)
            self.assertEqual(z.namelist(), ["mapping.json"] + [
                "images/%s.jpg" % s for s in CELLS])
            for info in z.infolist():
                self.assertEqual((info.date_time, info.create_system, info.external_attr,
                                  info.compress_type),
                                 ((1980, 1, 1, 0, 0, 0), 3, 0o644 << 16, zipfile.ZIP_STORED))
            for specifier, record in CELLS.items():
                data = z.read("images/%s.jpg" % specifier)
                self.assertEqual(pack.jpeg_size(data), tuple(n * 8 for n in record["cells"]))

    def test_every_picture_belongs_to_a_mission(self):
        self.assertEqual(set(os.listdir(pack.IMAGES)), {s + ".jpg" for s in CELLS})

    def test_a_failed_build_leaves_no_pack(self):
        images = os.path.join(self.tmp, "images")
        os.mkdir(images)
        out = os.path.join(self.tmp, "pack.zip")
        real = pack.IMAGES
        self.point_at(pack, "IMAGES", images)
        first = os.path.join(images, "story1.jpg")
        wrong_size = os.path.join(real, "story4.jpg")
        for prepare, message in (
                (lambda: None, "story1.jpg"),
                (lambda: shutil.copy(wrong_size, first), "its map needs"),
                (lambda: shutil.copy(pack.CELLS, first), "story1.jpg: no end of a JPG")):
            prepare()
            with open(out, "wb") as f:
                f.write(b"an older pack")
            self.assertIn(message, self.refused(pack.main, "--ap", AP, "--out", out))
            self.assertFalse(os.path.exists(out))

    def test_no_archipelago_is_an_error(self):
        out = os.path.join(self.tmp, "pack.zip")
        self.assertIn("no Archipelago checkout",
                      self.refused(pack.main, "--ap", self.tmp, "--out", out))


class Generator(Files):
    """gen_visual_pack_cells.py on dumps written back from cells.json."""

    def setUp(self):
        super().setUp()
        self.maps = os.path.join(self.tmp, "maps")
        os.mkdir(self.maps)
        for specifier, record in CELLS.items():
            units = [("InfoCache", c, False) for c in record["Cache"]]
            units += [("Totem", c, False) for c in record["Totem"]]
            units += [("Emitter", c, True) for c in record["Nullify"]]
            units += [("Miner", [1, 1], False)]
            lines = ["mission=" + specifier, "cells=%dx%d" % tuple(record["cells"])]
            lines += ["unit %s %d,%d connect=12 nullifiable=%s worldY=1.00" % (
                kind, x, y, nullifiable) for kind, (x, y), nullifiable in reversed(units)]
            self.write(specifier, lines)
        self.point_at(gen, "OUT", os.path.join(self.tmp, "cells.json"))
        shutil.copy(pack.CELLS, gen.OUT)
        self.before = self.read(gen.OUT)
        with open(pack.CELLS, encoding="utf-8") as f:
            self.version = json.load(f)["game_version"]

    def dump(self, specifier):
        return os.path.join(self.maps, specifier + ".map")

    def write(self, specifier, lines):
        with open(self.dump(specifier), "w", encoding="utf-8") as f:
            f.write("\n".join(lines) + "\n")

    def lines(self, specifier):
        with open(self.dump(specifier), encoding="utf-8") as f:
            return f.read().splitlines()

    def refuses(self, message):
        self.assertIn(message, self.refused(gen.main, "--game-version", "0", "--ap", AP,
                                            "--maps", self.maps))
        self.assertEqual(self.read(gen.OUT), self.before)

    def test_it_writes_the_committed_file(self):
        os.remove(gen.OUT)
        with contextlib.redirect_stdout(io.StringIO()):
            gen.main(["--game-version", self.version, "--ap", AP, "--maps", self.maps])
        self.assertEqual(self.read(gen.OUT).decode("ascii").splitlines(),
                         self.before.decode("ascii").splitlines())

    def test_a_missing_unit_stops_it(self):
        self.write("demobonus4", [line for line in self.lines("demobonus4")
                                  if not line.startswith("unit Emitter")][:-1])
        self.refuses("demobonus4: the dump has")

    def test_another_missions_dump_stops_it(self):
        self.write("story3", self.lines("story2"))
        self.refuses("is not a dump of story3")

    def test_a_missing_dump_stops_it(self):
        os.remove(self.dump("story20"))
        self.refuses("story20.map")


if __name__ == "__main__":
    unittest.main()
