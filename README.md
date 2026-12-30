# Creeper World 4 Archipelago

An [Archipelago](https://archipelago.gg) multiworld randomizer for
[Creeper World 4](https://knucklecracker.com/creeperworld4/cw4.php)'s
Farsite Expedition campaign.

Mission access, unit unlocks (cannon, mortar, terp, and the rest), ERNs, energy
and storage upgrades, and optional traps are shuffled into the multiworld item
pool. Completing objectives and missions sends checks to other players; their
checks send you your units.

Missions are open: any mission whose unlock you hold is playable in any order.
The goal is to beat **Founders**, and it takes more than reaching it - the finale
is unwinnable until you have beaten a configurable number of other missions
(12 of 19 by default). Ever After is a twentieth mission the campaign parks off
the visible level select; the mod moves the mission in that twentieth slot onto
the map beside slot 18 (Ever After beside Wallis on a campaign-only seed), as an
ordinary mission.

## Install

1. **BepInEx**: unzip
   [BepInEx-Unity.IL2CPP-win-x64-6.0.0-pre.2.zip](https://github.com/BepInEx/BepInEx/releases/tag/v6.0.0-pre.2)
   into the Creeper World 4 install folder (the one containing `CW4.exe`).
2. **First launch**: start the game, wait for the main menu, quit. The first
   launch is slow - BepInEx is generating interop assemblies.
3. **Mod**: unzip `CW4Archipelago-vX.Y.Z.zip` from the
   [releases page](../../releases) into the same game folder.
4. **Archipelago host** (only if you are generating the multiworld): install
   [Archipelago](https://github.com/ArchipelagoMW/Archipelago/releases/latest)
   0.6.7 or newer, put `cw4.apworld` (same release) into its `custom_worlds/`
   folder, and `Creeper World 4.yaml` into `Players/`.

Details, the yaml options, and troubleshooting:
[docs/installation.md](docs/installation.md).

**If the game starts and nothing has changed**, the usual cause is the BepInEx
console closing just before the game window appears: the mod loaded, and Steam
then replaced the process it loaded into. Adding a `steam_appid.txt` file fixes
it - see [Troubleshooting](docs/installation.md#troubleshooting).

## Connect

Launch the game and use the Archipelago panel on the main menu: server
address and port, slot name, password. Mission availability follows your
received items.

## Trackers (optional)

The mission map in the game already shows which checks you can reach. Two trackers show
more, each in a window of its own beside the game. Both need Archipelago installed on
that PC, and a seed, mod and `cw4.apworld` from the same release, v0.2.4 or later.

**Universal Tracker** lists every check you can reach.

1. Put `tracker.apworld`, from
   [Universal Tracker's releases](https://github.com/FarisTheAncient/Archipelago/releases)
   (tested with v0.3.10), and `cw4.apworld`, from this project's
   [releases page](../../releases), into Archipelago's `custom_worlds/` folder. Replace
   older copies.
2. Restart the Archipelago Launcher and start **Universal Tracker**.
3. Connect with the same server address, slot name and password as in the game.

**Visual Tracker** shows a map of each mission with a coloured square on every check, and
opens the map of the mission you are playing.

1. Do step 1 above; Visual Tracker needs Universal Tracker.
2. Put `visualtracker.apworld`, from
   [Visual Tracker's releases](https://github.com/Wakamu/Archipelago/releases) (tested with
   0.4.1), into `custom_worlds/` too, and restart the Launcher.
3. Start **Archipelago Visual Tracker** and press **Open Folder**. Put
   `cw4-visual-tracker.zip`, from this project's [releases page](../../releases), there
   without unzipping it, and press **Refresh**.
4. Connect with the same server address, slot name and password as in the game.
5. Under **Visual Packs** choose **Creeper World 4**, then open the **Mapping** tab. Do this
   each time you start the tracker.

What the colours mean, and what to do when a map is missing:
[Universal Tracker](docs/installation.md#universal-tracker),
[Visual Tracker](docs/installation.md#visual-tracker).

## What gets randomized

- **236 locations**: every cache, totem and nullify target is its own check
  (203 of those), plus reclaim, custom objectives and mission completions. A
  check belongs to the structure you completed rather than to how many you have
  completed, so nullifying the far target first sends that target's check
- Items applied live: unit unlocks, mission unlocks, progressive ERNs, energy
  storage and base generation, ten one-shot boons, and six optional traps
- Per-mission logic derived from a manual playthrough, with casual and easy
  tiers that bring snipers and missiles forward in the spheres (easy also asks
  for both a cannon and a mortar from The Experiment onward)
- Randomized starter missions - any mission with a cache you can take holding
  nothing (rift lab and one tower) can open the game, not just Farsite
- Mission gating: locked missions cannot be launched or save-loaded
- Finale gate: the last mission is genuinely unwinnable until the count is met -
  its objective panel says so, and its final objective's marker on the map
  reads red
- Mission map tracker: each objective marker on an unlocked planet is coloured
  by the best check left for that objective - green if any is in logic, yellow
  if none is but one can be reached out of logic, red only when nothing left
  can be reached, and grey once all its checks are done. Locked planets keep
  the native "?" (which cannot be clicked into a dead popup). Objective icons
  are corrected to match the checks that actually exist
- Connect / auto-connect / reconnect with a per-slot offline cache, offline play
  from that cache when no server is reachable (see
  [docs/design/2026-09-04-offline-and-disconnects.md](docs/design/2026-09-04-offline-and-disconnects.md)),
  and a re-sync of checks made offline on the next connection
- Per-slot save isolation (a save from one seed never appears in another)
- **SPAN Experiments, experimental and off by default** (`span_missions`): mixes
  the game's 26 SPAN maps into the level select alongside the campaign. The
  spiral still holds 20 missions, the goal is still Founders, and locked slots
  still show the native "?". A SPAN map is beaten by completing any one of its
  objectives in full. The logic for those 26 maps was DERIVED from the
  game data rather than played, so it is a floor: a SPAN map may need more than
  its logic says -
  see [what is measured and what is not](docs/design/span-requirements-worksheet.md)
  if you play them, and report what a map really needed
- Main menu slimmed to Farsite (SPAN hidden behind a config toggle) with the
  connection panel shown only on the menu
- Server messages (item sends/receives, chat) appear in a scrollable,
  semi-transparent message box in the bottom-left during a mission, colored
  with the Archipelago palette; it scales with the UI Scale setting. Filtered
  to messages relevant to you by default, with a Me/All toggle to show every
  player's activity, plus an input row to chat and run !commands in-game,
  hidden only while the box is collapsed (the game ignores its hotkeys and map
  zoom while you type in the box or the pointer is over it)

What each mission and check requires:
[docs/randomizer-logic.md](docs/randomizer-logic.md) (generated from the rules).

## Status

In development, and functional end to end. Everything above is verified in
slices - unit tests, in-game batteries, and hands-on checks of individual
mechanisms - and seeds have been played, with the bugs those runs turned up
fixed in [CHANGELOG.md](CHANGELOG.md).

Not yet proven: a **100 percent run**. No seed has had all 236 of its checks
collected, so trap frequency, energy-item pacing and how early the casual logic
tier lands are still judged from measurement rather than from play.

**The SPAN Experiments are experimental**, which is a stronger caveat than the
rest of this page carries - and it is a caveat about the LOGIC, not about the
plumbing. The plumbing is tested: 50,000 seeds, 30,000 of them with SPAN on,
generated with zero failures
([measured here](docs/design/2026-09-14-fill-reliability.md)), and
`tools/span-e2e-test.sh` drives a real seed in the real game through the level
select, the unlock gate, launching a SPAN map, sending its checks, its autosave
and loading that save back.

What is untested is what those 26 maps actually REQUIRE. Nobody has played one to
find out, and three whole classes of requirement - creep advance, reach that is
not about terrain, environmental hazards - are invisible to every measurement
behind them. So the logic is a floor rather than the full picture: expect that a
SPAN map may need more than its logic says, and
[report what you find](docs/design/span-requirements-worksheet.md) - it is a
four-question form.

## The other two plugins (build them yourself)

The repo holds three BepInEx plugins. Only the randomizer is in a release; the
other two are built locally. CW4DevTools shares no code with the randomizer and
runs with it or without it. CW4Archipelago.Debug is built on the randomizer and
loads only alongside it.

| Plugin | What it does | Ships? |
|---|---|---|
| `CW4Archipelago` | the randomizer | yes, in releases |
| `CW4DevTools` | cheats and survey tools for looking at a mission | no - build it |
| `CW4Archipelago.Debug` | file-command channel for driving the game from scripts | no, by design |

### Why you have to build them

They compile against the IL2CPP interop assemblies that BepInEx generates from
YOUR copy of the game. Those are derived from Creeper World 4 itself, so they
cannot be committed here or shipped - which is also why CI cannot build any
plugin in this repo.

### Building

1. Install the [.NET SDK](https://dotnet.microsoft.com/download), 10 or later:
   the plugins target net6.0, but the Core tests target net10.0 (see
   [docs/developing.md](docs/developing.md), "Build setup").
2. Do steps 1 and 2 of the player install above: BepInEx into the game folder,
   then launch the game once so the interop assemblies exist.
3. Copy `src/GameDir.props.example` to `src/GameDir.props` and point it at your
   game folder.
4. **The game must be CLOSED** - the build deploys straight into
   `BepInEx/plugins/` and cannot overwrite a loaded DLL.

```
dotnet build src/CW4DevTools              # cheats and survey tools
dotnet build src/CW4Archipelago.Debug     # scripted-testing channel
```

Each deploys to its own folder (`BepInEx/plugins/CW4DevTools`,
`BepInEx/plugins/CW4ApDebug`). Add `-p:SkipDeploy=true` to compile without
installing. To remove one, delete its folder - renaming it does not work,
BepInEx scans subfolders recursively, so move it out of `plugins/` entirely.

### Using CW4DevTools

Cheats are hotkeys held with a modifier (Left Ctrl by default) and are also
config entries in `BepInEx/config/com.droha.cw4devtools.cfg`. The file is read
at launch, so edit it with the game closed; mid-mission, use the hotkeys. An
on-screen strip lists what is active, so a mission played with
cheats cannot be mistaken for a vanilla one.

| Key | Does |
|---|---|
| Ctrl+F5 | instant build, no cost |
| Ctrl+F6 | every building available, ignoring the campaign unlock schedule |
| Ctrl+F7 | infinite energy, ammo and wares |
| Ctrl+F8 | your units cannot be destroyed |
| Ctrl+F9 | freeze creeper - it stops flowing, so a map can be inspected |
| Ctrl+F10 | cycle forced game speed: off, 2, 4, 8, 16 |
| Ctrl+F11 | reveal the whole map on fog missions |
| Ctrl+End | mark every mission objective complete, to leave a mission early |
| Ctrl+Home | dump the game's unit-name registry to the log |

It is a research and debugging aid, not a companion to the randomizer: it will
happily hand you buildings the randomizer has locked.

### Using CW4Archipelago.Debug

Its presence IS the switch - there is no config flag. Installed, it watches
`BepInEx/cw4ap-commands.txt` and runs every command line in it each time the
file is written, logging results to
`BepInEx/LogOutput.log`. That is how the `tools/*.sh` batteries drive the game
unattended:

```
echo "boot:story2"     > "$CW4_DIR/BepInEx/cw4ap-commands.txt"
echo "item:Cannon"     > "$CW4_DIR/BepInEx/cw4ap-commands.txt"
echo "glyphs:dump Home" > "$CW4_DIR/BepInEx/cw4ap-commands.txt"
```

Commands cover connecting, granting items, sending checks, booting missions,
loading saves, and dumping tracker, objective, unit and UI state. See
[docs/developing.md](docs/developing.md) for the full list.

## Repository layout

- `src/CW4Archipelago/` - the BepInEx mod (ships in releases)
- `src/CW4Archipelago.Core/` - the mod's rules and state, pure C# with no Unity
  dependency, so all of it is unit-testable
- `src/CW4Archipelago.Core.Tests/` - those unit tests
- `src/CW4DevTools/` - a separate cheat and survey plugin used to research the
  game. Deliberately not part of the randomizer, and installed separately
- `src/CW4Archipelago.Debug/` - the file-command test channel and measurement
  probes, as their own plugin so no release contains them
- `apworld/cw4/` - the Archipelago world (Python)
- `visual-tracker/` - the map pictures and check positions of the Visual Tracker pack
- `docs/` - design and research documentation
- `tools/` - one directory, grouped by name prefix: `check_*` are the release
  and documentation gates (except `check_slotdata.py`, a harness helper, and
  `check_map_shots.py`, which measures new map pictures),
  `gen_*` generate a checked-in file, `*-test.sh` and the batteries drive the
  live game, and `tools/audit/` holds the offline measurement scripts that run
  inside an Archipelago clone

Building needs `src/GameDir.props` (copy the `.example` beside it); the shell
harnesses and `tools/reflect` read the same game path from `CW4_DIR`.

Contributing and building: [docs/developing.md](docs/developing.md).
Randomizer design: [docs/randomizer-design.md](docs/randomizer-design.md).

## License

MIT - see [LICENSE](LICENSE). It does not cover the pictures in `visual-tracker/`, which
show Creeper World 4 by Knuckle Cracker.
