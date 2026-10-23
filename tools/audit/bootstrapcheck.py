"""Does the casual bootstrap actually ENGAGE? A structural check, not a sample.

Proving a sub-percent failure rate by sampling needs thousands of seeds (rates:
docs/randomizer-audit.md "A zero from an unverified harness is not a
measurement"). Asking whether the MECHANISM turned on costs two seeds:
bootstrap_threshold is SAFE_OPENING_MIN + 1 under casual and
SAFE_OPENING_MIN otherwise, a casual solo seed at the default two starters has
an opening_width below it, and bootstrap_opening placed something.

Run from inside an Archipelago clone:

    python ../tools/audit/bootstrapcheck.py
"""
import os
import sys

sys.argv = ["bootstrapcheck"]
os.environ.setdefault("SKIP_REQUIREMENTS_UPDATE", "1")
sys.path.insert(0, os.getcwd())

from test.general import setup_solo_multiworld  # noqa: E402
from worlds.cw4 import CW4World, items, opening  # noqa: E402
from worlds.cw4.test import recorder  # noqa: E402

recorder.install()

STEPS = ("generate_early", "create_regions", "create_items", "set_rules",
         "connect_entrances", "generate_basic", "pre_fill")

fails = 0


def check(ok, label, detail=""):
    global fails
    print(f"  {'PASS' if ok else 'FAIL'}  {label}" + (f" -- {detail}" if detail else ""),
          flush=True)
    if not ok:
        fails += 1


def build(casual):
    """A solo world with logic_difficulty set AFTER generate_early and before
    the remaining gen steps. opening_width, bootstrap_threshold and the
    pre_fill bootstrap see the option; generate_early (the mission roster,
    force_early_mission and force_early_weapon, and the needs_bootstrap they
    consult) ran on the default, standard logic."""
    mw = setup_solo_multiworld(CW4World, ("generate_early",))
    w = mw.worlds[1]
    w.options.logic_difficulty.value = 1 if casual else 0
    for step in STEPS[1:]:
        getattr(w, step)()
    return w


for casual in (False, True):
    label = "casual" if casual else "standard"
    print(f"{label} logic:", flush=True)
    w = build(casual)
    want = opening.SAFE_OPENING_MIN + (1 if casual else 0)
    got = opening.bootstrap_threshold(w)
    check(got == want, f"bootstrap_threshold is {want}", f"got {got}")

    width = opening.opening_width(w)
    print(f"        opening_width = {width}, SAFE_OPENING = {opening.SAFE_OPENING}", flush=True)

    engaged = width < got
    if casual:
        # At the default two starters the casual opening is too narrow for the
        # fill to survive a dud pick, so the world widens it itself.
        check(engaged, "the bootstrap engages for casual", f"width {width} < {got}")
        placed = recorder.of(w).bootstrapped
        check(bool(placed), "bootstrap_opening placed something",
              f"{len(placed) if placed else 0} placement(s)")
        if placed:
            for loc, item in placed:
                print(f"          {loc} <- {item}", flush=True)
    else:
        # At the default two starters standard logic must not bootstrap:
        # bootstrapping trades away the cross-game placements a narrow opening
        # makes interesting.
        check(not engaged, "standard logic is untouched", f"width {width} >= {got}")
    print("", flush=True)

print(f"{'ALL CHECKS PASSED' if not fails else str(fails) + ' CHECK(S) FAILED'}", flush=True)
raise SystemExit(1 if fails else 0)
