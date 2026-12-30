"""Turn the map dumps into visual-tracker/cells.json.

    bash tools/map-dump.sh "story1 ..."             # writes .aptest/maps/
    SPAN=1 bash tools/map-dump.sh "knucracker1 ..."
    py -3.13 tools/gen_visual_pack_cells.py --game-version X.Y.Z [--maps DIR] [--ap DIR]

cells.json holds each map's size and the cell of every Cache, Totem and Nullify
check, in instance order: cell y, then cell x, as InstanceIndex.Assign numbers
them. It is committed because the dumps are not.

--game-version is the "Game Version" line of the Player.log from the session that
made the dumps; a dump does not hold it.

Writes nothing if a dump is missing, is of another mission, or disagrees with the
apworld's ALL_INSTANCE_COUNTS.
"""
import argparse
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_visual_pack as pack  # noqa: E402

OUT = pack.CELLS

UNIT = re.compile(r"^unit (\S+) (\d+),(\d+) .*\bnullifiable=(True|False)\b", re.M)


def read_dump(path, specifier):
    """One mission's record. ValueError if the file is not that mission's dump."""
    with open(path, encoding="utf-8") as f:
        text = f.read()
    head = re.match(r"mission=(\S+)\ncells=(\d+)x(\d+)\n", text)
    if not head or head.group(1) != specifier:
        raise ValueError("%s is not a dump of %s" % (path, specifier))
    found = {kind: [] for kind in pack.INSTANCE_KINDS}
    for unit, x, y, nullifiable in UNIT.findall(text):
        cell = [int(x), int(y)]
        if unit == "InfoCache":
            found["Cache"].append(cell)
        if unit == "Totem":
            found["Totem"].append(cell)
        if nullifiable == "True":
            found["Nullify"].append(cell)
    record = {"cells": [int(head.group(2)), int(head.group(3))]}
    for kind, cells in found.items():
        record[kind] = sorted(cells, key=lambda c: (c[1], c[0]))
    return record


def cells_text(tables, maps, game_version):
    """The whole of cells.json, one mission per line."""
    lines = []
    for mission in tables.ALL_MISSION_NUMBERS:
        specifier = tables.mission_specifier(mission)
        record = read_dump(os.path.join(maps, specifier + ".map"), specifier)
        counts = tuple(len(record[kind]) for kind in pack.INSTANCE_KINDS)
        want = tuple(tables.ALL_INSTANCE_COUNTS[mission])
        if counts != want:
            raise ValueError("%s: the dump has %s of %s, the apworld %s"
                             % (specifier, counts, "/".join(pack.INSTANCE_KINDS), want))
        lines.append("  %s: %s" % (json.dumps(specifier), json.dumps(record)))
    return ('{\n "generator": "tools/gen_visual_pack_cells.py",\n "game_version": %s,\n'
            ' "missions": {\n%s\n }\n}\n' % (json.dumps(game_version), ",\n".join(lines)))


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--game-version", required=True)
    parser.add_argument("--maps", default=os.path.join(pack.REPO, ".aptest", "maps"))
    parser.add_argument("--ap", default=os.path.join(pack.REPO, "Archipelago"),
                        help="Archipelago checkout (default: Archipelago/ in this repo)")
    args = parser.parse_args(argv)
    try:
        text = cells_text(pack.load_tables(args.ap), args.maps, args.game_version)
    except (OSError, ValueError) as e:
        sys.exit("FAIL: %s" % e)
    with open(OUT, "w", encoding="ascii", newline="\n") as f:
        f.write(text)
    print("Done: %d missions -> %s" % (len(json.loads(text)["missions"]), OUT), flush=True)


if __name__ == "__main__":
    main()
