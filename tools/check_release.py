"""The release must not be able to lie about itself.

    py -3.13 tools/check_release.py
    py -3.13 tools/check_release.py --apworld dist/cw4.apworld --zip dist/CW4Archipelago-v0.2.0.zip \
        --visual-pack dist/cw4-visual-tracker.zip

WHAT IT CHECKS:

  versions agree        csproj <Version>, Plugin.Version and archipelago.json
                        world_version are equal.

  ap pin matches        Every Archipelago checkout `ref:` in ci.yml equals
                        minimum_ap_version, so CI tests the version players run.

  changelog section     A `## v<version>` section exists on every push. With
                        --zip it must also have a real title (not the version
                        bump's "Unreleased" placeholder) and notes, because it
                        is pasted as the release notes.

  dev plugin versions   CW4Archipelago.Debug and CW4DevTools: a string literal
                        in [BepInPlugin] must equal the csproj <Version>. A
                        constant reference (both use Plugin.Version) is accepted
                        without comparing its value to the csproj. Neither
                        plugin ships, so this runs last of the source rules.

  artifact rules        Only with --apworld / --zip / --visual-pack: the .apworld
                        and the Visual Tracker pack declare this repo's version,
                        and the zip contains the mod
                        (proven: copy-item-empty-wildcard-is-silent
                        (docs/proven-requirements.json) - an empty zip would
                        otherwise package with a success message).

  exact file lists      The .apworld and the mod zip match an ALLOWLIST. The
                        apworld builder walks the filesystem, so any untracked
                        file in apworld/cw4 would otherwise ship. Adding a file
                        to a release means editing APWORLD_FILES or ZIP_FILES.
                        The Visual Tracker pack holds mapping.json and one
                        picture for each mission in visual-tracker/cells.json.

  visual pack pictures  Each is a whole JPG of the size its map's pins are laid
                        out for, and mapping.json shows each on one tab. What it
                        says about the pins is tools/test_visual_pack.py's job.

  no debug-only names   Names that once lived in the shipped DLLs only for the
                        debug plugin or the tests (DEBUG_ONLY_NAMES) are read
                        out of the shipped assemblies' metadata and must stay
                        absent. A regression guard for those names, not a
                        general detector - the general rule is
                        docs/developing.md, "Which code ships".

Exit 0 when everything agrees. Every failure names the file, what it found and
what it expected.
"""
import argparse
import io
import json
import os
import re
import struct
import sys
import zipfile

import build_visual_pack

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

CSPROJ = os.path.join(REPO, "src", "CW4Archipelago", "CW4Archipelago.csproj")
PLUGIN = os.path.join(REPO, "src", "CW4Archipelago", "Plugin.cs")
MANIFEST = os.path.join(REPO, "apworld", "cw4", "archipelago.json")
CHANGELOG = os.path.join(REPO, "CHANGELOG.md")
CI = os.path.join(REPO, ".github", "workflows", "ci.yml")

# Each dev plugin states its version twice; check_dev_plugins holds the pair
# together.
DEV_PLUGINS = [
    ("CW4Archipelago.Debug", os.path.join(REPO, "src", "CW4Archipelago.Debug",
                                          "CW4Archipelago.Debug.csproj"),
     os.path.join(REPO, "src", "CW4Archipelago.Debug", "Plugin.cs")),
    ("CW4DevTools", os.path.join(REPO, "src", "CW4DevTools", "CW4DevTools.csproj"),
     os.path.join(REPO, "src", "CW4DevTools", "Plugin.cs")),
]

# Everything a player's .apworld may contain. The builder writes its own
# archipelago.json; test/, player.yaml and __pycache__ are excluded by the
# world's .apignore and Archipelago's global one.
APWORLD_FILES = {
    "cw4/__init__.py",
    "cw4/archipelago.json",
    "cw4/docs/en_Creeper World 4.md",
    "cw4/docs/setup_en.md",
    "cw4/groups.py",
    "cw4/items.py",
    "cw4/locations.py",
    "cw4/opening.py",
    "cw4/options.py",
    "cw4/regions.py",
    "cw4/roster.py",
    "cw4/rules.py",
    "cw4/span_data.py",
    "cw4/universal_tracker.py",
}

# Everything the mod zip may contain: the mod, its rules library, and the two
# NuGet assemblies the client needs. Directory entries are ignored.
ZIP_DIR = "BepInEx/plugins/CW4Archipelago/"
ZIP_FILES = {ZIP_DIR + n for n in (
    "CW4Archipelago.dll",
    "CW4Archipelago.Core.dll",
    "Archipelago.MultiClient.Net.dll",
    "Newtonsoft.Json.dll",
)}

# Names that existed in the shipped assemblies only for the debug plugin or the
# tests. Each is distinctive enough not to collide with a game or library name;
# generic ones (Status, Set, Aim) are left out on purpose rather than risk a
# false alarm.
DEBUG_ONLY_NAMES = {
    "TrackerDiag", "PlanetUnlockedSetPatch", "TrackerRecolours", "SetShowAll",
    "TotemPokes", "CachePokes", "CeilingOverride", "RaiseLocationsChanged",
    "SporeTargeting", "RiftLab", "AllItemNames", "UsefulCopies", "ForMission",
    "MaxRateMultiplier", "StepPerCopy", "LimitIncrements", "TryParseLimitItem",
    "MissionTitles", "ErnPerItem", "RenderedLines",
}

FAILURES = []


def fail(rule, detail):
    FAILURES.append((rule, detail))
    print("  FAIL  %-22s %s" % (rule, detail), flush=True)


def ok(rule, detail):
    print("  PASS  %-22s %s" % (rule, detail), flush=True)


def read(path):
    return io.open(path, encoding="utf-8").read()


def csproj_version(path):
    m = re.search(r"<Version>([^<]+)</Version>", read(path))
    return m.group(1) if m else None


def repo_version():
    """The one version, read the way every other tool reads it."""
    csproj = csproj_version(CSPROJ)
    m = re.search(r'const string Version = "([^"]+)"', read(PLUGIN))
    plugin = m.group(1) if m else None
    world = json.loads(read(MANIFEST)).get("world_version")
    return csproj, plugin, world


def check_versions_agree():
    csproj, plugin, world = repo_version()
    if None in (csproj, plugin, world):
        fail("versions agree", "could not read one of them: csproj=%s plugin=%s world=%s"
             % (csproj, plugin, world))
        return None
    if not (csproj == plugin == world):
        fail("versions agree",
             "csproj %s, Plugin.cs %s, archipelago.json %s" % (csproj, plugin, world))
        return None
    ok("versions agree", csproj)
    return csproj


def check_ap_pin():
    """ci.yml must test against the Archipelago the world declares.

    The pins are `ref: <version>` on the Archipelago checkout steps. Any other
    `ref:` in the file belongs to a different action and is ignored, so this
    looks only at the ones that follow a checkout of ArchipelagoMW/Archipelago.
    """
    declared = json.loads(read(MANIFEST)).get("minimum_ap_version")
    if not declared:
        fail("ap pin matches", "minimum_ap_version missing from archipelago.json")
        return
    text = read(CI)
    pins = re.findall(r"repository:\s*ArchipelagoMW/Archipelago\s*\n\s*ref:\s*([0-9.]+)", text)
    if not pins:
        fail("ap pin matches", "found no Archipelago checkout pins in ci.yml to compare")
        return
    wrong = [p for p in pins if p != declared]
    if wrong:
        fail("ap pin matches",
             "archipelago.json declares %s, ci.yml pins %s" % (declared, ", ".join(sorted(set(pins)))))
    else:
        ok("ap pin matches", "%s in archipelago.json and all %d ci.yml pin(s)" % (declared, len(pins)))


def check_changelog(version, releasing=False):
    """A section for the version must exist on every push. When RELEASING it
    must also be written: not the bump's "Unreleased" placeholder, and not
    empty, because it is pasted as the release notes."""
    if version is None:
        return
    text = read(CHANGELOG)
    m = re.search(r"^##\s+v%s\b(.*)$" % re.escape(version), text, re.M)
    if not m:
        fail("changelog section",
             "no '## v%s' heading in CHANGELOG.md - the release notes are that section"
             % version)
        return
    if not releasing:
        ok("changelog section", "## v%s present" % version)
        return
    title = m.group(1).strip().strip("-").strip()
    rest = text[m.end():]
    nxt = re.search(r"^## ", rest, re.M)
    body = (rest[:nxt.start()] if nxt else rest).strip()
    if not title or title.lower() == "unreleased":
        fail("changelog section",
             "## v%s is still titled '%s' - give the release its title" % (version, title or ""))
    elif not body:
        fail("changelog section", "## v%s has no notes under it - they are the release notes" % version)
    else:
        ok("changelog section", "## v%s - %s (%d lines of notes)" % (version, title, len(body.splitlines())))


def check_dev_plugins():
    for name, csproj, plugin in DEV_PLUGINS:
        if not (os.path.exists(csproj) and os.path.exists(plugin)):
            fail("dev plugin versions", "%s: missing csproj or Plugin.cs" % name)
            continue
        declared = csproj_version(csproj)
        m = re.search(r"\[BepInPlugin\(\s*\"[^\"]*\"\s*,\s*\"[^\"]*\"\s*,\s*([^)]+)\)\]",
                      read(plugin))
        if not m:
            fail("dev plugin versions", "%s: no [BepInPlugin] found" % name)
            continue
        third = m.group(1).strip()
        # A bare literal must equal the csproj. A reference (e.g. Plugin.Version)
        # is accepted as-is: its value is NOT compared with the csproj.
        if third.startswith('"'):
            literal = third.strip('"')
            if literal != declared:
                fail("dev plugin versions",
                     "%s: csproj %s but [BepInPlugin] literal %s" % (name, declared, literal))
            else:
                ok("dev plugin versions", "%s %s (literal, agrees)" % (name, declared))
        else:
            ok("dev plugin versions", "%s uses %s - a reference, not compared with the csproj" % (name, third))


def check_apworld(path, version):
    """The .apworld a player installs: exact file set and declared version."""
    if not os.path.exists(path):
        fail("apworld contents", "no such file: %s" % path)
        return
    with zipfile.ZipFile(path) as zf:
        names = zf.namelist()
        files = {n for n in names if not n.endswith("/")}
        extra = sorted(files - APWORLD_FILES)
        missing = sorted(APWORLD_FILES - files)
        if extra:
            fail("apworld contents",
                 "%d file(s) not on the allowlist, e.g. %s - exclude it in "
                 "apworld/cw4/.apignore, or add it to APWORLD_FILES if it "
                 "really ships" % (len(extra), extra[0]))
        if missing:
            fail("apworld contents", "missing from the artifact: %s" % ", ".join(missing))
        if not extra and not missing:
            ok("apworld contents", "exactly the %d allowed files" % len(files))

        manifest = [n for n in names if n.endswith("archipelago.json")]
        if not manifest:
            fail("apworld manifest", "no archipelago.json inside the artifact")
            return
        data = json.loads(zf.read(manifest[0]))
        shipped = data.get("world_version")
        if version and shipped != version:
            fail("apworld manifest",
                 "artifact declares world_version %s, repo declares %s - the "
                 "artifact is stale" % (shipped, version))
        else:
            ok("apworld manifest", "world_version %s" % shipped)


def check_zip(path):
    """The zip must contain exactly the mod - not merely lack the debug
    assembly - and the mod must carry none of the debug-only names."""
    if not os.path.exists(path):
        fail("zip contents", "no such file: %s" % path)
        return
    with zipfile.ZipFile(path) as zf:
        names = zf.namelist()
        files = {n for n in names if not n.endswith("/")}
        extra = sorted(files - ZIP_FILES)
        missing = sorted(ZIP_FILES - files)
        if extra:
            fail("zip contents", "not on the allowlist: %s" % ", ".join(extra))
        if missing:
            fail("zip contents", "missing from the zip: %s" % ", ".join(missing))
        if not extra and not missing:
            ok("zip contents", "exactly the %d allowed assemblies" % len(files))

        for dll in ("CW4Archipelago.dll", "CW4Archipelago.Core.dll"):
            entry = ZIP_DIR + dll
            if entry in files:
                check_assembly_names(dll, zf.read(entry))


def check_visual_pack(path, version):
    """The Visual Tracker pack: exact file set, game, version and picture sizes."""
    if not os.path.exists(path):
        fail("visual pack contents", "no such file: %s" % path)
        return
    try:
        with zipfile.ZipFile(path) as zf:
            files = {n: zf.read(n) for n in zf.namelist()}
            repeated = len(zf.namelist()) - len(files)
    except zipfile.BadZipFile as e:
        fail("visual pack contents", "not a readable zip: %s" % e)
        return

    cells = build_visual_pack.load_cells()
    pictures = {"images/%s.jpg" % spec: mission["cells"] for spec, mission in cells.items()}
    expected = {"mapping.json", *pictures}
    extra = sorted(set(files) - expected)
    missing = sorted(expected - set(files))
    if extra:
        fail("visual pack contents", "not a pack file: %s" % ", ".join(extra))
    if missing:
        fail("visual pack contents", "missing from the pack: %s" % ", ".join(missing))
    if repeated:
        fail("visual pack contents", "%d file(s) are in the zip more than once" % repeated)
    if not (extra or missing or repeated):
        ok("visual pack contents", "mapping.json and %d pictures" % len(pictures))

    if "mapping.json" in files:
        check_visual_manifest(files["mapping.json"], version, pictures)

    wrong = []
    for name, (w, h) in pictures.items():
        if name not in files:
            continue
        want = (w * build_visual_pack.PIXELS_PER_CELL, h * build_visual_pack.PIXELS_PER_CELL)
        try:
            size = build_visual_pack.jpeg_size(files[name])
        except ValueError as e:
            wrong.append("%s: %s" % (name, e))
            continue
        if size != want:
            wrong.append("%s is %dx%d, its map needs %dx%d" % ((name,) + size + want))
    if wrong:
        fail("visual pack pictures", "; ".join(wrong))
    elif not missing:
        ok("visual pack pictures", "all %d fit their maps" % len(pictures))


def check_visual_manifest(data, version, pictures):
    try:
        mapping = json.loads(data)
        game, shipped = mapping["game"], mapping["pack_version"]
        shown = sorted(tab["image"] for folder in mapping["tabs"] for tab in folder["tabs"])
    except (ValueError, KeyError, TypeError) as e:
        fail("visual pack manifest", "mapping.json is not a pack manifest: %r" % e)
        return
    if game != build_visual_pack.GAME:
        fail("visual pack manifest",
             "game is %r, expected %r" % (game, build_visual_pack.GAME))
    elif version and shipped != version:
        fail("visual pack manifest",
             "the pack declares pack_version %s, repo declares %s - the pack is "
             "stale" % (shipped, version))
    elif shown != sorted(pictures):
        fail("visual pack manifest", "the tabs do not show each mission's picture once")
    else:
        ok("visual pack manifest", "%s, pack_version %s" % (game, shipped))


def metadata_strings(data):
    """Every identifier in a .NET assembly's #Strings heap: type, member,
    namespace and assembly-reference names.

    Read straight from the PE file, so it needs no .NET runtime and runs the
    same in CI as on Windows. Raises ValueError for anything that is not a
    managed assembly."""
    def u16(o):
        return struct.unpack_from("<H", data, o)[0]

    def u32(o):
        return struct.unpack_from("<I", data, o)[0]

    if data[:2] != b"MZ":
        raise ValueError("not a PE file")
    pe = u32(0x3C)
    if data[pe:pe + 4] != b"PE\0\0":
        raise ValueError("no PE signature")
    coff = pe + 4
    sections, opt_size = u16(coff + 2), u16(coff + 16)
    opt = coff + 20
    dirs = opt + (96 if u16(opt) == 0x10B else 112)
    cli_rva = u32(dirs + 14 * 8)
    if not cli_rva:
        raise ValueError("no CLI header - not a managed assembly")

    spans = []
    for i in range(sections):
        sh = opt + opt_size + i * 40
        spans.append((u32(sh + 12), u32(sh + 8), u32(sh + 20)))

    def offset(rva):
        for va, size, raw in spans:
            if va <= rva < va + size:
                return raw + rva - va
        raise ValueError("RVA 0x%x is in no section" % rva)

    root = offset(u32(offset(cli_rva) + 8))
    if u32(root) != 0x424A5342:
        raise ValueError("bad metadata signature")
    p = root + 16 + u32(root + 12) + 2
    streams = u16(p)
    p += 2
    for _ in range(streams):
        off, size = u32(p), u32(p + 4)
        end = data.index(b"\0", p + 8)
        name = data[p + 8:end].decode("ascii")
        p = (end + 4) & ~3
        if name == "#Strings":
            heap = data[root + off:root + off + size]
            return {s.decode("utf-8", "replace") for s in heap.split(b"\0") if s}
    raise ValueError("no #Strings heap")


def check_assembly_names(label, data):
    try:
        names = metadata_strings(data)
    except ValueError as e:
        fail("no debug-only names", "%s: cannot read metadata (%s)" % (label, e))
        return
    # Whole-word, not whole-string: the compiler merges a string into the tail
    # of a longer one, so a property's own name can exist only as the end of
    # its getter's ("get_RenderedLines"), and a generated name wraps it
    # ("<AllItemNames>d__12").
    found = sorted(n for n in DEBUG_ONLY_NAMES
                   if any(re.search(r"(?<![A-Za-z0-9])%s(?![A-Za-z0-9])" % re.escape(n), s)
                          for s in names))
    if found:
        fail("no debug-only names",
             "%s carries %s - debug and test code belongs in "
             "src/CW4Archipelago.Debug or the test projects" % (label, ", ".join(found)))
    else:
        ok("no debug-only names", "%s (%d names read)" % (label, len(names)))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--apworld", help="built cw4.apworld to inspect")
    ap.add_argument("--zip", dest="zip_path", help="built mod zip to inspect")
    ap.add_argument("--visual-pack", help="built cw4-visual-tracker.zip to inspect")
    args = ap.parse_args()

    print("check-release: source rules", flush=True)
    version = check_versions_agree()
    check_ap_pin()
    check_changelog(version, releasing=bool(args.zip_path))
    check_dev_plugins()

    if args.apworld or args.zip_path or args.visual_pack:
        print("check-release: artifact rules", flush=True)
        if args.apworld:
            check_apworld(args.apworld, version)
        if args.zip_path:
            check_zip(args.zip_path)
        if args.visual_pack:
            check_visual_pack(args.visual_pack, version)
    else:
        print("  NOTE  artifact rules skipped - pass --apworld, --zip or --visual-pack", flush=True)

    print("Done: %d failure(s)" % len(FAILURES), flush=True)
    return 1 if FAILURES else 0


if __name__ == "__main__":
    sys.exit(main())
