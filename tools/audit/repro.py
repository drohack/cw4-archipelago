"""Reproduce one failing seed and print the FillError's unplaced items,
already-placed block and placements (each truncated), rather than its first line.

The faithful one for funnel.py seeds: it runs Generate.py on a solo yaml that
sets only starter_missions, the same options funnel.py uses, so a seed that
failed there reproduces here. A seed from a run that set or rolled other
options, or had other players, does not. repro_casual.py beside it pins ONE historical casual
seed instead and forces casual after generate_early, which moves the RNG
stream - casualrate.py says so where it prints the command. They are kept
apart rather than merged because that difference is the whole point of each.

    python ../tools/audit/repro.py <seed> [starter_missions]

Pass starter_missions explicitly: the default, 1, is below StarterMissions'
floor of 2 and fails option validation.
"""
import io
import os
import shutil
import sys

AP = os.getcwd()
SEED = int(sys.argv[1])
STARTERS = sys.argv[2] if len(sys.argv) > 2 else "1"
os.environ.setdefault("SKIP_REQUIREMENTS_UPDATE", "1")
sys.path.insert(0, AP)

import Generate  # noqa: E402
from Main import main as ERmain  # noqa: E402

pd = os.path.join(AP, "_rp_p")
od = os.path.join(AP, "_rp_o")
for d in (pd, od):
    shutil.rmtree(d, ignore_errors=True)
    os.makedirs(d, exist_ok=True)
with io.open(os.path.join(pd, "p.yaml"), "w", encoding="utf-8") as f:
    f.write("name: R1\ngame: Creeper World 4\nCreeper World 4:\n"
            f"  starter_missions: {STARTERS}\n")

sys.argv = ["Generate.py", "--player_files_path", pd, "--outputpath", od,
            "--seed", str(SEED), "--log_level", "error"]
try:
    erargs, seed = Generate.main()
    ERmain(erargs, seed)
    print("generated fine")
except Exception as e:  # noqa: BLE001
    text = str(e)
    print(f"{type(e).__name__}")
    for section in ("Unplaced items:", "Unfilled locations:", "Already placed"):
        if section in text:
            head, _, tail = text.partition(section)
            if section == "Unplaced items:":
                print("  UNPLACED:", tail.split("Unfilled locations:")[0].strip()[:900])
            elif section == "Already placed":
                block = tail.split("All Placements:")[0]
                print("  ALREADY PLACED:", block.strip()[:1200])
    # The full placement list says what the fill actually managed.
    if "All Placements:" in text:
        pl = text.split("All Placements:")[1].strip()
        print("  PLACEMENTS:", pl[:1500])
finally:
    shutil.rmtree(pd, ignore_errors=True)
    shutil.rmtree(od, ignore_errors=True)
