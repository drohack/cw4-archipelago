"""Reproduce one casual-logic FillError seed by pinning it rather than sampling.

The default seed is the one from a CI failure of TestCasualLogic.test_fill on
Archipelago 0.6.7 ("No more spots to place 28 items"). Casual's extra opening
slack is opening.bootstrap_threshold's +1.

For a seed that came out of a sweep rather than out of CI, use repro.py: it
sets options the generator's way, so the RNG stream matches and the seed
actually reproduces. This script trades that away to pin the CI case exactly.

Run from inside the Archipelago clone:

    python ../tools/audit/repro_casual.py [seed]
"""
import os
import sys

# Read the seed BEFORE clearing argv for Archipelago's own argument parsing.
ARGS = sys.argv[1:]
sys.argv = ["repro_casual"]
os.environ.setdefault("SKIP_REQUIREMENTS_UPDATE", "1")
sys.path.insert(0, os.getcwd())

from test.general import setup_solo_multiworld  # noqa: E402
from worlds.cw4 import CW4World  # noqa: E402
from Fill import distribute_items_restrictive, FillError  # noqa: E402

SEED = int(ARGS[0]) if ARGS else 47184655139301313347

STEPS = ("generate_early", "create_regions", "create_items", "set_rules",
         "connect_entrances", "generate_basic", "pre_fill")

print(f"Archipelago at: {os.getcwd()}", flush=True)
try:
    import Utils
    print(f"Archipelago version: {Utils.version_tuple}", flush=True)
except Exception:                                    # noqa: BLE001
    pass
print(f"Seed: {SEED}", flush=True)
print("", flush=True)

# NOTE: setup_solo_multiworld applies DEFAULT options, so this reproduces the
# default configuration at that seed. TestCasualLogic sets
# logic_difficulty: casual; here it is forced in two stages instead - after
# generate_early, before every later step - which is NOT how the test base
# applies it and moves the RNG stream (see repro.py's docstring).
mw = setup_solo_multiworld(CW4World, ("generate_early",), SEED)
world = mw.worlds[1]
opt = world.options.logic_difficulty
try:
    opt.value = 1                                    # casual
    print(f"logic_difficulty forced to casual (value={opt.value})", flush=True)
except Exception as e:                               # noqa: BLE001
    print(f"could not force casual: {e}", flush=True)

for step in STEPS[1:]:
    getattr(world, step)() if hasattr(world, step) else None

try:
    distribute_items_restrictive(mw)
    print("", flush=True)
    print("FILL SUCCEEDED at this seed.", flush=True)
    print("So the CI failure is not reproducible on this Archipelago; the", flush=True)
    print("difference is the pinned 0.6.7 in .github/workflows/ci.yml.", flush=True)
except FillError as e:
    print("", flush=True)
    print("FILL FAILED - reproduced.", flush=True)
    print(str(e)[:400], flush=True)
except Exception as e:                               # noqa: BLE001
    print("", flush=True)
    print(f"Unexpected {type(e).__name__}: {e}", flush=True)
    print("(the two-stage construction above may not match the test base;", flush=True)
    print(" prefer running the unittest itself if this is unreliable)", flush=True)
