"""Does Universal Tracker show the same logic as the seed it is tracking?

    PYTHONUNBUFFERED=1 py -3.13 -u tools/ut_check.py --ap <checkout> \\
        --tracker <tracker.apworld> [--seeds 24] [--apworld <dir>]

Generates real seeds in an Archipelago checkout, hands each one's slot data to
the real TrackerCore from tracker.apworld, and compares what UT lists with two
independent answers:

  the seed    reachability in the generated multiworld itself (in logic only)
  the oracle  slot data read the way the in-game tracker reads it: the two
              requirement tables, the starters, the unlocks held and the finale
              count. It shares no code with the apworld's rules.py.

For every seed, in UT's three deferred-entrance modes ("default", "on", "off"):

  world       starters, roster order, difficulty, finale count, exclusions, and
              every region, location and event equal the seed's
  spheres     UT's list at each sphere, with the items each sphere really gives
  partial     UT's list for random inventories. Every location id of all 46
              missions is offered to UT, so one from outside the roster shows
  gate        the finale checks and Go mode against the reported beaten list:
              none, one short (plus entries that must not count), enough,
              enough with the missions locked, and withdrawn again. In "off",
              which counts completable missions, one unit kind short instead
  reuse       a cached world picked up by a new connection starts with nothing
              beaten, and another seed's report does not leak into it

Once per run: each slot data key UT needs is removed in turn and must give one
clear message; and a live check puts a real server, UT's own client and a
second client writing the beaten report as the mod does on one seed whose CW4
player is not slot 1.

The checkout must already hold the apworld under test in worlds/cw4 (a copy of
--apworld, which defaults to this repo's); anything else fails. tracker.apworld
is put in custom_worlds for the run. Afterwards that file and the two UT writes
in the checkout, host.yaml and _persistent_storage.yaml, are as they were. Do not
run two of these on one checkout.

Exit 0 when every comparison ran and none differed, 1 otherwise.
"""
import argparse
import asyncio
import contextlib
import io
import json
import logging
import os
import random
import re
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import traceback
import zipfile
import zlib
from collections import Counter
from pathlib import Path
from types import SimpleNamespace

REPO = Path(__file__).resolve().parent.parent
GAME = "Creeper World 4"
FINALE = "Founders"
FINALE_SPECIFIER = "story19"
# The Founders checks the mod holds back until enough missions are beaten.
GATED = {f"{FINALE} - Custom", f"{FINALE} - Nullify 11"}
# A counted objective slot's word in a location name, as MissionRules.InstanceKind
# and ObjectiveTypes spell it.
SLOT_WORD = {0: "Nullify", 1: "Totem", 2: "Reclaim", 4: "Cache", 5: "Custom"}
NEEDED_KEYS = ("starter_missions", "mission_roster", "logic_difficulty",
               "missions_for_finale", "exclude_locations")
DIFFICULTIES = ("standard", "casual", "easy")
PARTIALS = 12           # random inventories per seed and mode
SHOWN = 2               # differences printed per seed and kind; all are counted
MODES = ("default", "on", "off")


# --------------------------------------------------------------- results


class Results:
    def __init__(self):
        self.checks, self.seen, self.failed = Counter(), Counter(), Counter()
        self.start("setup")

    def start(self, tag):
        self.tag, self.here, self._printed = tag, 0, Counter()

    @property
    def differences(self):
        return sum(self.failed.values())

    def fail(self, text):
        """Record a difference. The words before the first colon are its kind."""
        kind = text.split(":")[0]
        self.failed[kind] += 1
        self.here += 1
        self._printed[kind] += 1
        if self._printed[kind] <= SHOWN:
            print(f"[{self.tag}] FAIL {text}", flush=True)

    @property
    def hidden(self):
        return sum(max(0, n - SHOWN) for n in self._printed.values())

    def same(self, what, got, want):
        """Compare two values, or name the members two sets disagree on."""
        self.checks[what.split(":")[0]] += 1
        if got == want:
            return
        if isinstance(got, set) and isinstance(want, set):
            self.fail(f"{what}: extra {brief(got - want)}, missing {brief(want - got)}")
        else:
            self.fail(f"{what}: got {str(got)[:160]}, want {str(want)[:160]}")


def brief(names):
    names = sorted(map(str, names))
    more = f" and {len(names) - 4} more" if len(names) > 4 else ""
    return f"{len(names)} {names[:4]}{more}"


# --------------------------------------------------------------- the seeds


def configs(count):
    """`count` option mixes. The first 12 cover difficulty x SPAN x shape."""
    out = []
    for i in range(count):
        out.append(SimpleNamespace(
            seed=1000 + i,
            difficulty=DIFFICULTIES[i % 3],
            span=bool((i // 3) % 2),
            multi=bool((i // 6) % 2),
            starters=2 + i % 5,
            finale=(12, 0, 19, 1)[i % 4],
            exclude=(i + i // 4) % 2 == 0,
            local=("none", "same", "decoy")[(i + i // 3) % 3]))
    return out


def label(cfg):
    return (f"{cfg.difficulty}, span {'on' if cfg.span else 'off'}, "
            f"{cfg.starters} starters, finale {cfg.finale}, "
            f"{'excl' if cfg.exclude else 'no excl'}, "
            f"{'slot 2 of 3' if cfg.multi else 'solo'}, local yaml {cfg.local}")


def write_yaml(folder, file, name, game, options):
    folder.mkdir(parents=True, exist_ok=True)
    # JSON is valid yaml.
    (folder / file).write_text(json.dumps(
        {"name": name, "game": game, game: options}), encoding="utf-8")


class Seed:
    """One generated multiworld and the CW4 slot of it that UT will track."""

    def __init__(self, ap, cfg, work):
        self.cfg, self.name = cfg, "UtChecked"
        rng = random.Random(cfg.seed)
        options = {"logic_difficulty": cfg.difficulty, "span_missions": cfg.span,
                   "starter_missions": cfg.starters, "missions_for_finale": cfg.finale}
        if cfg.exclude:
            # Names from all 46 missions, so some may lie outside the roster.
            options["exclude_locations"] = sorted(
                rng.sample(sorted(ap.cls.location_name_to_id), 10)) + sorted(GATED)
        players, out = work / "players", work / "out"
        write_yaml(players, "b.yaml", self.name, GAME, options)
        if cfg.multi:
            write_yaml(players, "a.yaml", "OtherGame", "APQuest", {})
            write_yaml(players, "c.yaml", "OtherCW4", GAME,
                       {"logic_difficulty": "easy", "span_missions": not cfg.span,
                        "missions_for_finale": 5})
        args = ap.generate.mystery_argparse(
            ["--player_files_path", str(players), "--outputpath", str(out),
             "--seed", str(cfg.seed), "--spoiler", "0"])
        self.mw = ap.main(*ap.generate.main(args))
        self.zip = next(out.glob("AP_*.zip"))
        with zipfile.ZipFile(self.zip) as z:
            raw = z.read(next(n for n in z.namelist() if n.endswith(".archipelago")))
        data = ap.utils.restricted_loads(zlib.decompress(raw[1:]))
        self.slot = next(s for s, info in data["slot_info"].items()
                         if info.name == self.name)
        assert self.slot == (2 if cfg.multi else 1), self.slot
        # As a client receives it.
        self.slot_data = json.loads(json.dumps(data["slot_data"][self.slot]))
        self.ap, self.world = ap, self.mw.worlds[self.slot]
        self.ids = set(data["locations"][self.slot])
        self.names = {ap.cls.location_id_to_name[i] for i in self.ids}
        self.events = [l for l in self.mw.get_locations(self.slot) if l.address is None]
        self.pre = [i for i in self.mw.precollected_items[self.slot] if i.code is not None]
        self.items = [l.item for l in self.mw.get_filled_locations()
                      if l.item.player == self.slot and l.item.code is not None]
        self.oracle = Oracle(self)

        self.local = work / "local"     # what UT finds in its Players folder
        self.local.mkdir()
        if cfg.local == "same":
            shutil.copy(players / "b.yaml", self.local)
        elif cfg.local == "decoy":
            write_yaml(self.local, "d.yaml", self.name, GAME, {
                "logic_difficulty": "standard" if cfg.difficulty == "easy" else "easy",
                "span_missions": not cfg.span, "missions_for_finale": 7,
                "exclude_locations": ["Founders - Cache 1", "Founders - Totem 1"]})

    def reach(self, items):
        """What the generated multiworld itself puts in logic for this inventory."""
        state = self.ap.state(self.mw)
        for item in items:
            state.collect(item, True)
        state.sweep_for_advancements(locations=self.events)
        names = {l.name for l in self.mw.get_reachable_locations(state, self.slot)
                 if l.address is not None}
        return names, self.mw.has_beaten_game(state, self.slot)


class Oracle:
    """The in-game tracker's reading of slot data, plus the finale count."""

    def __init__(self, seed):
        sd = seed.slot_data
        self.titles = {s: seed.ap.titles[s] for s in sd["mission_roster"]}
        self.logic = sd["location_requirements"]
        self.strict = sd["strict_location_requirements"]
        self.need = sd["missions_for_finale"]
        self.names = seed.names
        self.starters = {self.titles[s] for s in sd["starter_missions"]}
        self.mission = {n: t for t in self.titles.values() for n in seed.names
                        if n.startswith(t + " - ")}
        words = [SLOT_WORD[s] for s in sd["required_objectives"][FINALE_SPECIFIER]]
        self.winning = [n for n in seed.names
                        if any(n.startswith(f"{FINALE} - {w}") for w in words)]

    def beaten(self, report):
        """How many reported missions count: rostered, never the finale."""
        return len({s for s in report or () if s in self.titles} - {FINALE_SPECIFIER})

    def completable(self, names):
        return [s for s, t in self.titles.items() if f"{t} - Mission Complete" in names]

    def judge(self, held, beaten):
        """(green names, yellow names, Go mode as green, yellow or None)."""
        met = lambda table, n: all(any(i in held for i in group)
                                   for group in table.get(n, ()))
        color = {}
        for n in self.names:
            mission = self.mission[n]
            if mission not in self.starters and f"Mission Unlock: {mission}" not in held:
                continue
            if n in GATED and beaten < self.need:
                continue
            if met(self.strict, n):
                color[n] = "green" if met(self.logic, n) else "yellow"
        won = {color.get(n) for n in self.winning}
        go = None if None in won or beaten < self.need else (
            "yellow" if "yellow" in won else "green")
        return ({n for n, c in color.items() if c == "green"},
                {n for n, c in color.items() if c == "yellow"}, go)


# --------------------------------------------------------------- driving UT


class Tracker:
    """One TrackerCore, used the way TrackerClient uses it."""

    def __init__(self, ap, res, seed, mode):
        self.ap, self.res, self.mode = ap, res, mode
        self.core = ap.core.TrackerCore(ap.log, False, False)
        self.core.enforce_deferred_connections = ap.modes(mode)
        self.core.run_generator(None, None, str(seed.local))
        self.world = None

    def connect(self, seed, slot_data=None):
        self.core.disconnect()
        self.core.set_slot_params(GAME, seed.slot, seed.name, 0)
        with contextlib.redirect_stdout(io.StringIO()):     # UT prints on a cache hit
            self.core.initalize_tracker_core(
                self.ap.cls, seed.slot_data if slot_data is None else slot_data)
        self.seed, self.world = seed, self.core.get_current_world()
        return self.world

    def report(self, value):
        """What TrackerClient does when the data storage key arrives."""
        callback = getattr(self.world, "reconnect_found_entrances", None)
        if callback is None:
            self.res.fail("callback: the world has no reconnect_found_entrances")
        else:
            callback(f"cw4_beaten_0_{self.seed.slot}", value)

    def update(self, items, missing):
        self.core.set_missing_locations(set(missing))
        self.core.set_items_received(
            [self.ap.network_item(i.code, -2, self.seed.slot, i.flags) for i in items])
        return self.core.updateTracker()

    def check(self, what, items, beaten, missing=None):
        """Compare UT with the oracle for one inventory and beaten count.
        Without `missing`, UT is offered every location id the game has."""
        res, seed = self.res, self.seed
        held = {i.name for i in seed.pre + items}
        asked = set(self.ap.cls.location_id_to_name) if missing is None else missing
        offered = {self.ap.cls.location_id_to_name[i] for i in asked}
        green, yellow, go = seed.oracle.judge(held, beaten)
        green, yellow = green & offered, yellow & offered
        got = self.update(seed.pre + items, asked)
        if got.state is None:
            res.fail(f"no answer: {self.mode} {what}: {last(self.core.gen_error)}")
            return None
        shown, glitched = set(got.in_logic_locations), set(got.glitched_locations)
        res.same(f"in logic: {self.mode} {what}", shown, green)
        res.same(f"glitched: {self.mode} {what}", glitched, yellow)

        won = lambda state: state is not None and self.core.multiworld.has_beaten_game(
            state, self.core.player_id)
        ut_go = ("green" if won(got.state) else
                 "yellow" if won(got.glitches_state) else None)
        res.same(f"Go mode: {self.mode} {what}", ut_go, go)

        excluded = set(seed.world.options.exclude_locations.value)
        want = {n: "excluded" if n in excluded else "default" for n in green}
        want |= {n: "excluded_glitched" if n in excluded else "glitched" for n in yellow}
        labels = {line.location_label: line.group.value
                  for lines in self.core.log_lines.values() for line in lines}
        res.same(f"label: {self.mode} {what}", set(labels.items()), set(want.items()))

        for kind in set(want.values()):
            res.seen[kind] += 1
        res.seen["Go mode"] += go is not None
        if seed.oracle.need > 0 and any(GATED <= group for group in (green, yellow)):
            res.seen["finale open"] += 1
        return shown


def last(text):
    lines = str(text).strip().splitlines()
    return lines[-1] if lines else "no error recorded"


# --------------------------------------------------------------- the checks


def check_slot_data(res, seed):
    sd, options = seed.slot_data, seed.world.options
    for key in NEEDED_KEYS:
        if key not in sd:
            res.fail(f"slot data: no {key}")
    if "logic_difficulty" in sd:
        res.same("slot data: logic_difficulty", sd["logic_difficulty"],
                 options.logic_difficulty.value)
    if "exclude_locations" in sd:
        res.same("slot data: exclude_locations", sd["exclude_locations"],
                 sorted(options.exclude_locations.value))


def check_world(res, seed, tracker):
    ours, theirs, mode = seed.world, tracker.world, tracker.mode
    for name in ("starter_missions", "mission_roster"):
        res.same(f"world: {mode} {name}", list(getattr(theirs, name)),
                 list(getattr(ours, name)))
    for name in ("logic_difficulty", "missions_for_finale", "exclude_locations"):
        res.same(f"world: {mode} option {name}", getattr(theirs.options, name).value,
                 getattr(ours.options, name).value)
    res.same(f"world: {mode} regions", {r.name for r in theirs.get_regions()},
             {r.name for r in ours.get_regions()})
    res.same(f"world: {mode} locations and events",
             {(l.name, l.address) for l in theirs.get_locations()},
             {(l.name, l.address) for l in ours.get_locations()})


def check_spheres(res, seed, tracker):
    """Walk the seed as it plays out. The mod reports a mission once its Mission
    Complete is checked; reporting every completable one instead must give
    exactly the seed's own reachability."""
    got, checked, steps = [], set(), 0
    for number, sphere in enumerate(seed.mw.get_sendable_spheres()):
        own = {l.name for l in sphere if l.player == seed.slot and l.address is not None}
        reach, go = seed.reach(got)
        res.same(f"seed: sphere {number}", reach - checked, own)
        green, _, oracle_go = seed.oracle.judge(
            {i.name for i in seed.pre + got}, len(seed.oracle.completable(reach)))
        res.same(f"oracle against seed: sphere {number}", green, reach)
        res.same(f"oracle against seed: sphere {number} goal", oracle_go == "green", go)
        left = {i for i in seed.ids
                if tracker.ap.cls.location_id_to_name[i] not in checked}
        completable = seed.oracle.completable(reach)
        if tracker.mode != "off":
            report = seed.oracle.completable(checked)
            tracker.report(report)
            tracker.check(f"sphere {number}", got, seed.oracle.beaten(report), left)
            tracker.report(completable)
        shown = tracker.check(f"sphere {number} all completable beaten", got,
                              len(completable), left)
        if shown is not None:
            res.same(f"seed in logic: {tracker.mode} sphere {number}", shown, own)
        steps += 1
        got += [l.item for l in sphere
                if l.item.player == seed.slot and l.item.code is not None]
        checked |= own
    return steps


def inventories(seed, rng):
    """Random part-way inventories: some by density, some holding all but a few
    kinds of item, which is where logic and physical requirements part."""
    kinds = sorted({i.name for i in seed.items if i.advancement})
    for n in range(PARTIALS):
        if n % 2:
            gone = set(rng.sample(kinds, min(len(kinds), 1 + n // 2)))
            yield [i for i in seed.items if i.name not in gone]
        else:
            share = rng.choice((0.1, 0.25, 0.4, 0.6, 0.8))
            yield [i for i in seed.items if rng.random() < share]


def check_partial(res, seed, tracker):
    rng = random.Random(f"{seed.cfg.seed} {tracker.mode}")
    specs = list(seed.oracle.titles)
    for n, items in enumerate(inventories(seed, rng)):
        reach, go = seed.reach(items)
        completable = seed.oracle.completable(reach)
        green, _, oracle_go = seed.oracle.judge(
            {i.name for i in seed.pre + items}, len(completable))
        res.same(f"oracle against seed: inventory {n}", green, reach)
        res.same(f"oracle against seed: inventory {n} goal", oracle_go == "green", go)
        if tracker.mode != "off":
            report = rng.sample(specs, rng.randint(0, len(specs)))
            tracker.report(report)
            tracker.check(f"inventory {n}", items, seed.oracle.beaten(report))
            tracker.report(completable)
        shown = tracker.check(f"inventory {n} all completable beaten", items,
                              len(completable))
        if shown is not None:
            res.same(f"seed in logic: {tracker.mode} inventory {n}", shown, reach)


def check_gate(res, seed, tracker):
    """The finale count with everything held, so only the report can close it."""
    need, everything = seed.oracle.need, seed.items
    specs = [s for s in seed.oracle.titles if s != FINALE_SPECIFIER]
    short = specs[:max(0, need - 1)]
    # None of these may add to the count: a repeat, the finale, unseeded missions.
    junk = short[:1] + [FINALE_SPECIFIER] + [
        s for s in seed.ap.titles if s not in seed.oracle.titles][:2]
    # Everything but the unlocks of the missions reported as beaten.
    locked = [i for i in everything if not i.name.startswith("Mission Unlock: ")
              or i.name.endswith(": " + FINALE)]
    for what, report, items in (
            ("no report", None, everything),
            ("one short", short + junk, everything),
            ("enough", specs[:need], everything),
            ("enough, those missions locked", specs[-need:] if need else [], locked),
            ("withdrawn to an empty list", [], everything),
            ("enough again", specs[:need], everything),
            ("withdrawn to nothing", None, everything)):
        tracker.report(report)
        beaten = seed.oracle.beaten(report)
        res.seen["finale held"] += beaten < need
        tracker.check(f"gate, {what}", items, beaten)


def check_completable_gate(res, seed, tracker):
    """Mode "off": all but one kind of unit held, so a mission can be winnable
    out of logic only. Such a mission must not add to the finale count."""
    for kind in sorted({i.name for i in seed.items if i.advancement
                        and not i.name.startswith("Mission Unlock: ")}):
        items = [i for i in seed.items if i.name != kind]
        completable = seed.oracle.completable(seed.reach(items)[0])
        res.seen["finale held"] += len(completable) < seed.oracle.need
        tracker.check(f"all but {kind}", items, len(completable))


def check_reuse(res, seed, previous, tracker):
    """Leave with a full report, visit another seed, come back to the cached
    world: neither connection may start with the other's missions."""
    tracker.report(list(seed.oracle.titles))
    world = tracker.core.multiworld
    if previous is not None:
        if tracker.connect(previous) is None:
            res.fail(f"reuse: no world for the other seed: {last(tracker.core.gen_error)}")
            return
        tracker.check("another seed before its report", previous.items, 0)
    if tracker.connect(seed) is None:
        res.fail(f"reuse: no world on reconnect: {last(tracker.core.gen_error)}")
        return
    res.same("reuse: UT took its cached world", tracker.core.multiworld is world, True)
    tracker.report(None)
    tracker.check("cached world, no report", seed.items, 0)


def check_missing_keys(ap, res, seed):
    for key in NEEDED_KEYS:
        forget_cached(ap)
        old = {k: v for k, v in seed.slot_data.items() if k != key}
        tracker = Tracker(ap, res, seed, "default")
        tracker.core.gen_error = ""
        world = tracker.connect(seed, old)
        error = tracker.core.gen_error
        good = (world is None and tracker.core.tracker_disabled
                and key in error and "Traceback" not in error)
        res.same(f"missing key: {key} gives one clear message",
                 "clear message" if good else
                 f"world {world is not None}, disabled {tracker.core.tracker_disabled}, "
                 f"error {last(error)}", "clear message")


def forget_cached(ap):
    ap.core.TrackerCore.cached_multiworlds.clear()
    ap.core.TrackerCore.cached_slot_data.clear()


def check_seed(ap, res, seed, previous, tag):
    """Every check on one seed. Returns whether UT could build its world at all."""
    check_slot_data(res, seed)
    built = False
    for mode in MODES:
        before = res.here
        forget_cached(ap)
        tracker = Tracker(ap, res, seed, mode)
        if tracker.connect(seed) is None:
            why = last(tracker.core.gen_error)
            if tracker.core.log_lines:
                why = next(iter(tracker.core.log_lines.values()))[0].location_label
            res.fail(f"no world: {mode}: {why}")
            continue
        built = True
        check_world(res, seed, tracker)
        if mode != "off":
            tracker.report(None)
        steps = check_spheres(res, seed, tracker)
        check_partial(res, seed, tracker)
        if mode != "off":
            check_gate(res, seed, tracker)
            check_reuse(res, seed, previous, tracker)
        else:
            check_completable_gate(res, seed, tracker)
        print(f"[{tag}] mode {mode}: {steps} spheres, {PARTIALS} inventories, "
              f"{res.here - before} differences", flush=True)
    return built


# --------------------------------------------------------------- live


def mod_key(res, slot):
    """The key the mod writes, read from its own source."""
    source = (REPO / "src/CW4Archipelago.Core/MissionRules.cs").read_text("utf-8")
    found = re.search(r'BeatenReportKey\(int team, int slot\)\s*=>\s*\$"([^"]+)"', source)
    if not found:
        res.fail("live: no BeatenReportKey template in MissionRules.cs")
        return f"cw4_beaten_0_{slot}"
    return found.group(1).format(team=0, slot=slot)


async def until(condition, seconds=15.0):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if condition():
            return True
        await asyncio.sleep(0.05)
    return False


async def write_report(port, seed, key, value):
    """Connect as the game does and replace the beaten list."""
    import websockets
    async with websockets.connect(f"ws://127.0.0.1:{port}", max_size=None) as ws:
        await ws.recv()
        await ws.send(json.dumps([{
            "cmd": "Connect", "game": GAME, "name": seed.name, "uuid": "ut-check",
            "version": {"major": 0, "minor": 6, "build": 7, "class": "Version"},
            "items_handling": 7, "tags": [], "slot_data": False, "password": None}]))
        await ws.send(json.dumps([{
            "cmd": "Set", "key": key, "default": [], "want_reply": True,
            "operations": [{"operation": "replace", "value": value}]}]))
        while True:
            for packet in json.loads(await asyncio.wait_for(ws.recv(), 15)):
                if packet["cmd"] == "SetReply":
                    return
                if packet["cmd"] == "ConnectionRefused":
                    raise RuntimeError(f"the server refused: {packet}")


async def live(ap, res, seed, work):
    from CommonClient import server_loop
    from worlds.tracker.TrackerClient import TrackerGameContext

    forget_cached(ap)
    key = mod_key(res, seed.slot)
    template = getattr(ap.cls, "found_entrances_datastorage_key", None)
    res.same("live: mod and apworld name one key",
             isinstance(template, str) and template.format(team=0, player=seed.slot), key)
    need = seed.oracle.need
    specs = [s for s in seed.oracle.titles if s != FINALE_SPECIFIER]
    with socket.socket() as s:
        s.bind(("127.0.0.1", 0))
        port = s.getsockname()[1]

    log = open(work / "server.log", "w", encoding="utf-8")
    server = subprocess.Popen(
        [sys.executable, "MultiServer.py", str(seed.zip), "--host", "127.0.0.1",
         "--port", str(port), "--disable_save"],
        cwd=ap.root, stdin=subprocess.PIPE, stdout=log, stderr=subprocess.STDOUT, text=True)
    ctx = None
    try:
        def listening():
            with socket.socket() as probe:
                return probe.connect_ex(("127.0.0.1", port)) == 0
        if not await until(lambda: server.poll() is not None or listening(), 180) \
                or server.poll() is not None:
            res.fail("live: the server did not start")
            return
        print(f"[live] step 1/6: server up on port {port}", flush=True)

        ctx = TrackerGameContext(f"ws://127.0.0.1:{port}", None)
        ctx.auth = ctx.username = seed.name
        ctx.server_task = asyncio.create_task(server_loop(ctx), name="server loop")
        ctx.run_generator()
        core = ctx.tracker_core
        if not await until(lambda: core.get_current_world() is not None, 30):
            res.fail(f"live: UT's client built no world: {last(core.gen_error)}")
            return
        res.same("live: UT asked the server for the report",
                 await until(lambda: key in ctx.stored_data), True)
        print("[live] step 2/6: UT connected, no report on the server", flush=True)

        # Everything the player can be sent, so only the report decides.
        for item in seed.items:
            server.stdin.write(f"/send {seed.name} {item.name}\n")
        server.stdin.flush()
        total = len(seed.pre) + len(seed.items)
        if not await until(lambda: len(ctx.items_received) >= total, 60):
            res.fail(f"live: {len(ctx.items_received)} of {total} items arrived")
            return
        await asyncio.sleep(0.5)            # UT's watcher redraws on a timer
        print(f"[live] step 3/6: {total} items received", flush=True)

        async def shows(what, beaten):
            held = {i.name for i in seed.pre + seed.items}
            green, _, _ = seed.oracle.judge(held, beaten)
            names = lambda: {ap.cls.location_id_to_name[i] for i in core.locations_available}
            await until(lambda: names() == green, 10)
            res.same(f"live: {what}", names(), green)

        await shows("no report", 0)
        for step, what, report in ((4, "one short", specs[:need - 1]),
                                   (5, "enough", specs[:need]),
                                   (5, "replaced by an empty list", [])):
            await write_report(port, seed, key, report)
            res.same(f"live: {what} reaches UT",
                     await until(lambda: ctx.stored_data.get(key) == report), True)
            await shows(what, len(report))
            print(f"[live] step {step}/6: report of {len(report)}, {what}", flush=True)

        await ctx.disconnect()
        await write_report(port, seed, key, specs[:need])
        ctx.username = seed.name
        await ctx.connect(f"ws://127.0.0.1:{port}")
        if not await until(lambda: core.get_current_world() is not None
                           and len(ctx.items_received) >= total, 30):
            res.fail("live: UT did not reconnect")
            return
        await shows("written while UT was away", need)
        print("[live] step 6/6: reconnected and read the stored report", flush=True)
    finally:
        if ctx is not None:
            ctx.exit_event.set()
            await ctx.shutdown()
        server.terminate()
        server.wait(30)
        log.close()
        if res.here:
            tail = (work / "server.log").read_text("utf-8", "replace").splitlines()[-5:]
            for line in tail:
                print(f"[live] server log: {line.encode('ascii', 'replace').decode()}",
                      flush=True)


# --------------------------------------------------------------- set-up


def files_of(folder):
    return {p.relative_to(folder).as_posix(): p.read_bytes()
            for p in folder.rglob("*") if p.is_file() and "__pycache__" not in p.parts}


def load_archipelago(root):
    """Import the checkout with the tracker installed in it."""
    os.environ["SKIP_REQUIREMENTS_UPDATE"] = "1"
    sys.path[0] = str(root)         # the checkout, not this script's folder
    sys.argv = [sys.argv[0], "--nogui"]
    os.chdir(root)
    import settings
    settings.skip_autosave = True   # keep UT's settings out of host.yaml
    import worlds                   # noqa: F401 - registers custom_worlds first
    import Generate
    import Main
    import Utils
    from BaseClasses import CollectionState
    from NetUtils import NetworkItem
    from worlds.AutoWorld import AutoWorldRegister
    from worlds.tracker import UT_VERSION, DeferredEntranceMode, TrackerCore
    cls = AutoWorldRegister.world_types[GAME]
    items = sys.modules[cls.__module__ + ".items"]
    locations = sys.modules[cls.__module__ + ".locations"]
    log = logging.getLogger("ut_check")
    log.setLevel(logging.CRITICAL + 1)      # UT's errors are read from gen_error
    print(f"[setup] Archipelago {Utils.__version__}, Universal Tracker {UT_VERSION}",
          flush=True)
    return SimpleNamespace(
        root=root, cls=cls, core=TrackerCore, modes=DeferredEntranceMode, log=log,
        generate=Generate, main=Main.main, utils=Utils, state=CollectionState,
        network_item=NetworkItem,
        titles={locations.mission_specifier(n): t
                for n, t in items.ALL_MISSION_TITLES.items()})


def run(root, count, work):
    ap, res = load_archipelago(root), Results()
    previous, compared, excluding = None, 0, False
    for n, cfg in enumerate(configs(count), 1):
        tag = f"{n}/{count} {label(cfg)}"
        res.start(tag)
        folder = work / str(n)
        try:
            seed = Seed(ap, cfg, folder)
            print(f"[{tag}] seed {cfg.seed} generated, {len(seed.ids)} locations", flush=True)
            compared += check_seed(ap, res, seed, previous, tag)
            if n == 1:
                check_missing_keys(ap, res, seed)
        except Exception:
            res.fail("stopped: " + traceback.format_exc())
            continue
        previous = seed
        excluding |= cfg.exclude
        if res.hidden:
            print(f"[{tag}] {res.hidden} more differences not shown", flush=True)

    res.start("live")
    try:
        cfg = SimpleNamespace(**vars(configs(1)[0]) | {
            "seed": 999, "multi": True, "finale": 3, "local": "none"})
        asyncio.run(live(ap, res, Seed(ap, cfg, work / "live"), work))
    except Exception:
        res.fail("stopped: " + traceback.format_exc())

    # A check that never met its case proved nothing.
    res.start("coverage")
    for what in ["default", "glitched", "Go mode", "finale held", "finale open"] + (
            ["excluded"] if excluding else []):
        if not res.seen[what]:
            res.fail(f"coverage: no case met {what}")
    if not compared:
        res.fail("coverage: no seed was compared")
    print("[summary] checks: " + ", ".join(f"{k} {v}" for k, v in sorted(res.checks.items())),
          flush=True)
    if res.failed:
        print("[summary] DIFFERENCES by kind: " + ", ".join(
            f"{k} {v}" for k, v in sorted(res.failed.items())), flush=True)
    print("[summary] cases met: " + ", ".join(
        f"{k} {v}" for k, v in sorted(res.seen.items())), flush=True)
    print(f"Done: {compared} of {count} seeds compared, {sum(res.checks.values())} "
          f"checks, {res.differences} differences", flush=True)
    return 1 if res.differences else 0


@contextlib.contextmanager
def tracker_installed(root, tracker):
    """The checkout with this tracker.apworld in custom_worlds, and every file the
    run changes put back afterwards. `tracker` may be the installed file itself."""
    content = tracker.read_bytes()
    installed = root / "custom_worlds" / "tracker.apworld"
    before = {path: path.read_bytes() if path.exists() else None
              for path in (installed, root / "host.yaml", root / "_persistent_storage.yaml")}
    # UT opens a folder picker on screen when its default Players folder is missing.
    (root / "Players").mkdir(exist_ok=True)
    installed.parent.mkdir(exist_ok=True)
    try:
        installed.write_bytes(content)
        yield
    finally:
        for path, old in before.items():
            if old is None:
                path.unlink(missing_ok=True)
            else:
                path.write_bytes(old)


def main():
    parser = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    parser.add_argument("--ap", required=True, type=Path, help="Archipelago checkout")
    parser.add_argument("--tracker", required=True, type=Path, help="tracker.apworld")
    parser.add_argument("--seeds", type=int, default=24, help="seeds to compare")
    parser.add_argument("--apworld", type=Path, default=REPO / "apworld" / "cw4",
                        help="what the checkout's worlds/cw4 must equal")
    a = parser.parse_args()
    root = a.ap.resolve()
    if files_of(a.apworld) != files_of(root / "worlds" / "cw4"):
        print(f"FAIL: {root / 'worlds' / 'cw4'} is not a copy of {a.apworld}; sync it first")
        return 1

    work = Path(tempfile.mkdtemp(prefix="ut-check-"))
    try:
        with tracker_installed(root, a.tracker.resolve()):
            code = run(root, a.seeds, work)
        print("[cleanup] tracker.apworld, host.yaml and _persistent_storage.yaml "
              "are as they were", flush=True)
        return code
    finally:
        os.chdir(REPO)
        shutil.rmtree(work, ignore_errors=True)


if __name__ == "__main__":
    sys.exit(main())
