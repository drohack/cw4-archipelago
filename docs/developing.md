# Developing

## Repository layout

- `src/CW4Archipelago/` - the real mod. Ships in releases.
- `src/CW4Archipelago.Core/` - the mod's rules and state as pure C# with no
  Unity dependency. Everything that can be decided without the game lives here,
  which is what makes it unit-testable.
- `src/CW4Archipelago.Core.Tests/` - those tests (tier 1 below).
- `src/CW4Archipelago.Debug/` - the file-command channel and the in-loop
  measurement probes, as a plugin of their own. Ships in no release, so a
  player installation has no debug channel at all. Installing it IS
  enabling it - there is no config flag.
- `src/CW4DevTools/` - a separate cheat and survey plugin, documented below.
  Deliberately not part of the randomizer and installed separately.
- `apworld/cw4/` - the Archipelago world (Python source). Split by CONCERN, and
  the split follows the import graph rather than file size:
  - `items.py` - what items exist. The name tables, the positional id
    assignment (`_all_names` and `ITEM_NAME_TO_ID`, which must never be
    reordered), classification, and the pool.
  - `roster.py` - which twenty missions this seed drew, and what a first weapon
    opens on them.
  - `opening.py` - how wide the opening is and what the world does when that is
    too narrow: the bootstrap, the early-item forcing, and the world's own
    progression fill.
  - `locations.py`, `rules.py`, `options.py`, `groups.py`, `regions.py` -
    locations and their ids, the logic tables, the yaml, the name groups, the
    region graph.
  - `universal_tracker.py` - rebuilds a seed from its slot data when Universal
    Tracker runs the world ([universal-tracker.md](universal-tracker.md)).
  - `span_data.py` - generated, and executed standalone by three tools, so it
    must stay one file with no relative imports.

  The dependency direction is `items -> locations -> rules -> roster ->
  opening`. `items.py` carried ten function-local imports to break cycles and
  now carries one, which is documented where it sits.
- `visual-tracker/` - the pictures and check cells the Visual Tracker pack is built
  from ([visual-tracker.md](visual-tracker.md)).
- `tools/` - flat on purpose, and grouped by name prefix instead of by
  directory, because its scripts find the repo root from their own depth -
  `tools/lib.sh` on behalf of every harness, Python tools and PowerShell
  scripts directly, and instance-dump.sh, retry-interval.sh and
  span-swap-test.sh for paths of their own as well - and a subdirectory would
  break every one of them:
  - `check_*.py` - the release and documentation gates, also run by CI. Two are not
    gates and CI does not run them: `check_slotdata.py`, a harness helper that prints
    one slot_data key from a multidata, and `check_map_shots.py`, which measures new
    Visual Tracker pictures.
  - `gen_*.py` - generate a checked-in file. Each one's output declares which
    generator produced it, and `check_docs.py` enforces that.
  - `*.sh` - the in-game harnesses. All of them source `tools/lib.sh`, which
    holds the one copy of the game path (`GAME_DIR`, from `CW4_DIR`), the log
    and command-file paths, and the log helpers.
  - `build_visual_pack.py` - builds `cw4-visual-tracker.zip`.
  - `*.ps1` - release packaging and version bumping, plus `ap-sync.ps1`
    (copies the world into the Archipelago clone) and `game-key.ps1` (sends a
    keystroke to the game window).
  - `tools/audit/` - offline measurement, run with the working directory set to
    an Archipelago clone. That different execution contract is why it is a
    directory and the rest is not.
  - `tools/reflect/` - a C# console tool that searches the interop assemblies
    without launching the game.
- `docs/randomizer-design.md` - the design source of truth (items, locations,
  logic rules, campaign survey data).
- `docs/universal-tracker.md` - how Universal Tracker works, how the apworld and
  the mod support it, and what a logic change must add to keep it working.
- `docs/visual-tracker.md` - how the Visual Tracker map pack is made, and how the mod
  opens the map of the mission being played.
- `docs/research-findings.md` - proven recipes and crash rules for modding
  CW4 under IL2CPP. Read this before touching plugin code.

### Which code ships

A release holds the mod zip (`CW4Archipelago.dll`, `CW4Archipelago.Core.dll` and the
two NuGet assemblies), the `.apworld`, the player yaml and the Visual Tracker pack.
Everything else is for us.

| Ships to players | Never ships |
|---|---|
| `src/CW4Archipelago` - player features only | `src/CW4Archipelago.Debug` - every debug command, counter, readback, override and probe |
| `src/CW4Archipelago.Core` - the pure rules the mod uses | `src/CW4DevTools` - cheats and surveys |
| `apworld/cw4/*.py` and `apworld/cw4/docs/` - the world and its web pages | `src/CW4Archipelago.Core.Tests`, `apworld/cw4/test/` |
| `apworld/cw4/player.yaml`, as its own asset | `tools/` - harnesses, audits, generators |
| `visual-tracker/images/`, inside the pack | `visual-tracker/cells.json` - only the pin positions made from it ship |

**The rule: nothing in a shipped assembly or module exists for the debug
plugin, the tests or the tools.** Not a counter, not a readback property, not a
"test-only" override, not a constant only a test reads, not a field made mutable
so a command can tune it. A player never uses any of it and never should.

How each side gets what it needs instead:

- **The debug plugin attaches from outside.** Its counters and watches are its
  own Harmony patches - on game methods (mostly the ones the mod hooks), or on
  the mod's own methods - and it reads the mod's private state with `AccessTools`
  (`src/CW4Archipelago.Debug/ModHooks.cs`). It patches at Load, straight after
  the mod and before any patched method first runs. Its tuning commands pass
  values as arguments rather than writing the mod's constants
  (`DebugTraps.cs`). `InternalsVisibleTo` stays, but only for player code the
  debug plugin also calls - `AssemblyInfo.cs` lists exactly what.
- **Tests keep their helpers in the test project** - e.g.
  `src/CW4Archipelago.Core.Tests/ErnItems.cs` builds item names the mod builds
  inline. The apworld tests and the audit tools record what the World did by
  wrapping its functions, not by reading attributes the World set for them.
- **Log lines are fine** as long as they only output data and tell the player
  nothing they do not already know.

This used to be only half true. Splitting the debug channel out (2026-09-03)
moved the commands but left the counters, readbacks and tuning code they drive
in the mod, reached through `InternalsVisibleTo`, and later debug features
followed that pattern. They were moved out on 2026-10-20. `tools/check_release.py`
now holds the built zips to exact file lists and reads the shipped DLLs'
metadata for the names that were removed, so those cannot quietly return.

### Comments

Comments and docstrings follow the standard in `CLAUDE.md` "Comments". Facts
established by hand or in-game testing live once in
`docs/proven-requirements.json`, and comments cite them as `proven: <id>`.

## Build setup (C# mod)

1. Install the .NET SDK, 10 or later. The plugins and Core target net6.0, but
   the Core tests and `tools/reflect` target net10.0 (CI uses 10.0.x).
2. Install BepInEx 6.0.0-pre.2 (IL2CPP win-x64) into your Creeper World 4
   folder and launch the game once - this generates
   `BepInEx/interop/*.dll`, which the projects reference. These assemblies
   are derived from the game and must never be committed or redistributed.
3. Copy `src/GameDir.props.example` to `src/GameDir.props` and set your game
   path.
4. `dotnet build` at the repo root builds all six projects through
   `CW4Archipelago.sln` - the mod, Core, the Core tests, both dev plugins and
   `tools/reflect`. Build a single project instead (`dotnet build
   src/CW4Archipelago`) when you only want one; `src/CW4Archipelago.Debug` is
   the one to add if you want the command channel the `tools/*.sh` harnesses
   drive. Building deploys the plugin into the game's `BepInEx/plugins/`
   automatically.

   **A root build needs step 3.** Three of the six projects import
   `src/GameDir.props` for the interop assemblies, so a clone without it cannot
   build the solution - but `dotnet test src/CW4Archipelago.Core.Tests` needs no
   game at all, which is why CI builds those two projects directly rather than
   the solution.

   **The game must be closed when building** - the deploy step cannot
   overwrite a loaded DLL (MSB3021).

## apworld development

The `Archipelago/` folder (gitignored) is expected to be a clone of
https://github.com/ArchipelagoMW/Archipelago at the repo root. It serves as
the local generator/server for testing:

- `tools/ap-sync.ps1` copies `apworld/cw4/` into the clone's `worlds/`.
- Generate a test multiworld from the clone:
  `python Generate.py --player_files_path <dir with a cw4 yaml>`
- Host locally: `python MultiServer.py <generated .archipelago file>`

## Testing

Four tiers, in ascending cost:

1. **Core unit tests** (no game): `dotnet test src/CW4Archipelago.Core.Tests`.
   Pure C# logic - slot state, rules, tracker colors, persistence.
2. **apworld tests** (in the Archipelago clone): `tools/ap-sync.ps1` then
   `python -m unittest discover -s worlds/cw4/test -t .` from the clone.

   **Keep the clone at `minimum_ap_version`, not on main.** It tracked main for
   a long time, which meant every local test ran against 0.6.8 while CI and every
   player ran 0.6.7 - so a local pass did not mean a CI pass, and we could have
   shipped something that only worked on an unreleased Archipelago. Two symptoms
   surfaced before the cause did: the shipped yaml carried a core option's 0.6.8
   comment text, and a CI-only failure appeared because `AP_TEST_WORLDS` exists
   on main and not in 0.6.7.

   ```
   git -C Archipelago checkout 0.6.7      # whatever archipelago.json declares
   ```

   Every Archipelago tree on this machine should report that version -
   `git -C Archipelago worktree list` shows them all. Do not leave one on main:
   a tree at a version we do not support is only useful for answering "is this
   already fixed upstream", and it is worth deleting again afterwards.
2b. **Archipelago's world compliance tests** - its own generic suite, run on
   every world, and the closest thing Archipelago has to a spec check. Nothing
   ran these until 2026-09-06, and the first run found a real violation (we
   modify the itempool during `pre_fill`). `tools/generic_suite.py` carries that
   one as a documented expected failure and fails if a NEW violation appears
   **or if the known one stops failing** - an allow-list that outlives its bug
   is rot.

   **Run it on a PRUNED checkout.** `AP_TEST_WORLDS`, which would load only our
   world, does not exist in 0.6.7; deleting the other worlds from a throwaway
   tree is the equivalent. Measured for this world:

   | | full 0.6.7 tree | pruned |
   |---|---|---|
   | tests | 322 | 208 |
   | runtime | 239 s | ~1 s |

   The 114 lost tests are other people's games; ours keep `test_fill`,
   `test_ids`, `test_reachability` and `test_world_manifest`. Keep `generic` and
   `apquest` - the suite's fixture worlds, named in
   `worlds/__init__._SUITE_FIXTURE_WORLDS` upstream - and keep `_*`, which
   spares `_bizhawk` and `_sc2common` that some worlds import.

   Pruning gets its own CI job so the deletion happens in a throwaway checkout
   and cannot leak into the apworld job's tests and seed generation, which need
   the real world list. Pruning in place next to those steps would be a
   footgun. The script detects a pruned tree and stops attributing failures by
   game name, so a NAMELESS failure counts as ours - which is the whole point,
   since an unpruned run has to discard those.

   **Do not swap it for `unittest -k "Creeper World 4"`.** It looks identical,
   runs in three seconds, and is a trap: only the manifest tests generate a
   class per world, so `-k` matches 3 tests of 322 and silently skips
   `test_fill`, `test_ids` and `test_reachability`, which loop over worlds
   inside the test body.

2c. **Universal Tracker** (no game): `tools/ut_check.py` generates real seeds,
   hands their slot data to the real tracker, and compares what it lists with the
   seed itself and with a separate reading of the slot data tables. It also runs a
   real server with UT's own client and writes the beaten report the way the mod
   does. Run it after changing the rules, the roster, the starters or slot data.
   Not in CI. It needs `tracker.apworld` from
   [UT's releases](https://github.com/FarisTheAncient/Archipelago/releases) and an
   Archipelago checkout whose `worlds/cw4` is a copy of `apworld/cw4`:

       PYTHONUNBUFFERED=1 py -3.13 -u tools/ut_check.py --ap <checkout> --tracker <tracker.apworld>

3. **The audit** (in the Archipelago clone): `python ../tools/audit/audit.py`.
   Not in CI, because it generates real seeds and takes minutes, but it is what
   answers "what does a seed actually contain" and "does every configuration
   generate". `docs/randomizer-audit.md` covers what each script measures, which
   numbers are DERIVED rather than sampled, and the measurement traps that have
   produced confidently wrong answers before.

   `tools/audit/earlysweep.py` is the one to run after touching the opening,
   the early items or our own fill. It generates through `Generate.main` and
   `Main.main` - the player's real path - across seven multiworld shapes (solo,
   two and four CW4 players, and CW4 alongside ChecksFinder, VVVVVV, Meritous
   and Timespinner), rolls the CW4 options per seed, and checks where each
   requested early item actually LANDED rather than whether it was requested.
   One shape per process, run in parallel:

       PYTHONUNBUFFERED=1 PYTHONHASHSEED=0 py -3.13 -u ../tools/audit/earlysweep.py --shape solo --seeds 10000 --out <dir>

   Most shapes take 5 to 15 minutes for 10,000 seeds; `cw4x4` takes about 25.
4. **Game integration batteries**. Read `docs/in-game-testing.md` FIRST if you
   are writing a new one - it is the setup recipe plus every way a live-game test
   has silently lied here (ghost units, a paused sim, spawning by the wrong name
   space, and measuring behind a modal nobody looked at). The existing ones:
   - `tools/apbattery.sh` - connect / live items / unit gate / location checks
     / tracker colors / mission gating / offline queue-and-flush.
   - `tools/apbattery2.sh` - goal on the finale, save-load gate decision, live
     tracker update while the page is open, retired build-limit items left
     unapplied, the Progressive ERN item, plus save archiving (saves isolated to
     the slot), the server-message receive path, and the menu-entry
     auto-connect. Both write their own hermetic BepInEx config and start a
     local server from the clone.
   - `tools/span-e2e-test.sh` - the SPAN Experiments end to end, with the
     randomizer installed and a real server: it generates a `span_missions`
     seed, asserts the level-select spiral shows THAT seed's twenty missions by
     name, that a SPAN map in the seed is gated by its unlock while one outside
     the seed stays freely playable, that launching it resolves to a real
     mission, that finishing its Nullify objective sends that map's own Nullify
     check and the server accepts it, and that its autosave lands under
     `saves/farsite` and loads back through the gate without a new check. Distinct from
     `tools/span-swap-test.sh`, which proves the swap is POSSIBLE by driving
     CW4DevTools with the randomizer DISABLED; this proves the shipped mod does
     it off a generated seed.
   - `tools/span-off-parity.sh` - answers the question a test suite cannot:
     with `span_missions` OFF, does this apworld generate the SAME seed the old
     one did? It extracts the apworld from a base commit with `git archive`,
     generates the same seed numbers from both, and diffs the real multidata -
     location ids, every placement, and slot_data row by row. "The span-off
     tests pass" and "a span-off seed is unchanged" are different claims, and a
     change that shifted every placement by one would satisfy the first and
     still hand the player a different game. `tools/parity_check.py` does the
     comparison and carries a documented allow-list of rows that changed on
     purpose. Placements have no allow-list: against the default base,
     `0fe2bef`, later rule changes (Sequence's Mission Complete, the Founders
     finale gate) can move them, so check placements against the commit that
     made those changes with `tools/refactor-parity.sh`. That script fails on
     any difference at all; for a change that adds an allow-listed slot_data
     key, run it with `CW4_PARITY_STRICT=0`. Run the negative
     control before trusting a clean result: two DIFFERENT seeds must report
     differences, and they do - 230 of 236.
   - `tools/span-data-check.sh` - boots all 26 SPAN maps and re-derives the
     frozen table in `apworld/cw4/span_data.py` from the live game: totems,
     nullify targets, caches and which objective slots each map enables. Needs
     no server and sends no checks. Every SPAN requirement is computed from
     those numbers, they were measured once and frozen with mission numbers that
     can never be reordered, and until this existed nothing re-checked them - a
     game patch moving one would have shown up as a player unable to finish a
     mission with no test failing anywhere. `tools/span_data_compare.py` does
     the comparison and can also be pointed at the original survey dump, which
     answers the weaker question of whether the GENERATOR garbled anything.
   - `tools/msgbox.sh` - the message box on its own: it builds on a
     screen-space canvas, ingests server item-receive/send lines and connection
     status lines, keeps its history across a second mission boot with one box
     per mission entry, and a full box opens at the bottom.
   - `tools/msgfilter.sh` - the Me/All filter and chat, on a 2-player seed
     (`.aptest/server2`): a real second client (`tools/ap_player2.py`) checks a
     location holding our item, a typed ItemSend that must show as relevant,
     and one holding its own, the same kind that must not; its Join is hidden
     until `showall:on`; and `say:` reaches the server.
   - `tools/energy-draw-test.sh` - whether construction draws from the energy
     store: on Home it compares the store's rise with nothing building against
     a Cannon placed through `build:` and one spawned by `energy:build`
     (proven: construction-draws-from-store).
   - `tools/totem-gameplay-test.sh` - meant to complete a totem through play
     on Home (a network to the liftic Pod and the totem, no debug totem
     command) and read the debug plugin's counters to see whether the game's
     own completion fires the setter the mod hooks. It does not complete one
     yet: docs/backlog.md "Harness checks that cannot fail".
   - `tools/offline-test.sh` - disconnects and offline play: an unreachable
     server is retried rather than given up on and is not mistaken for a
     refusal, a deliberate disconnect STAYS disconnected, a reconnect does not
     replay traps, a check made offline is queued and flushed, a goal reached
     offline is sent on reconnect, and the game comes up playable on the cached
     slot with no server. Four bugs in this area were invisible to every other
     test, three of them because they only show on a SECOND connection. It picks
     its own free ports (38401-38500) rather than using 38281, and keeps a copy
     of the log per phase under `.aptest/offline-logs/` - BepInEx truncates the
     log on each of its three launches, and without those copies a late failure
     cannot be diagnosed afterwards. It reads its seed from `.aptest/server`:
     generate one with Archipelago's `Generate.py` and copy its `.archipelago`
     into `.aptest/server` first. See
     [design/2026-09-04-offline-and-disconnects.md](design/2026-09-04-offline-and-disconnects.md).
   - `tools/current-map-test.sh` - whether the server holds the right current map while
     missions start, resume and end, for a campaign mission, a SPAN mission and a mission
     outside the seed, across a reconnect and with the server gone. Also needs
     CW4DevTools installed, and cannot return to the menu from a mission: do that once
     by hand.

## CW4 Dev Tools (separate plugin)

`src/CW4DevTools/` is a SEPARATE BepInEx plugin for surveying missions (see
[the requirements worksheet](design/mission-requirements-worksheet.md)). It
shares no code with the randomizer in either direction, has its own GUID,
config and plugin folder, and ships in no release. Run either, both, or
neither.

Cheats, all hot-toggleable. The unit cheats (InstantBuild, InfiniteResources,
Indestructible) touch only the PLAYER's units, never map content or enemies.
FreezeCreeper, GameSpeed and AllBuildings are global, and the two one-shots
write the fog and the objectives:

| Setting | Key | Effect |
|---|---|---|
| `InstantBuild` | F5 | Buildings finish on placement, free |
| `AllBuildings` | F6 | Every building placeable; restores the mission's own set when switched off |
| `InfiniteResources` | F7 | Rift lab's `MAX_AMMO` raised to 100,000 and its ammo (the energy store) held there; each unit's `AMMO_WARES` slots filled to what they ask for, and ammo to `MAX_AMMO` |
| `Indestructible` | F8 | `impervious` set, `DESTROY_ON_UNEVEN_TERRAIN` lifted, health held at MAX_HEALTH; the two flags restored on release, health left as granted |
| `FreezeCreeper` | F9 | `SetCreeperTransferMultiplier(0)` - nothing flows |
| `GameSpeed` | F10 | Forces `GameSpace.GAME_SPEED`; cycles off/2/4/8/16. The in-game buttons cap at 4x, this does not |
| reveal fog | F11 | One-shot defog of the whole map |
| complete objectives | End | One-shot `AcquireMissionObjective` on every slot, to leave early |

`ShowOverlay` draws a three-row strip at the bottom centre listing EVERY option
with the key that toggles it, green when on and grey when off, plus a dim row of
one-shots. Always visible: all-grey reads as "vanilla" just as clearly as a
hidden panel and additionally shows what is available.

Two earlier designs were worse and the reasons are worth keeping. A vertical
list at top-left covered the GEN/USE/STORE readout and the build buttons.
Replacing it with "only the active cheats, plus a shared F5-F10 label" fixed the
overlap but was unreadable - no per-key mapping, no way to see the other
options, and off was indistinguishable from absent. Legibility and staying clear
of the HUD are both requirements, not a trade-off. Geometry is measured against
the 1920-wide HUD: the creeper readout ends near x=670 and the minimap starts
near x=1480. The panel is anchored at the bottom centre, offset by `OverlayX`
(default 0, so centred at x=960).

The background is sized to the text (`FitPanel`), not fixed. It used to be a
constant 780x78 measured against the longest row, so every shorter row trailed a
wide band of empty black across the map. Use `TMP_Text.GetPreferredValues`
rather than the `preferredWidth`/`preferredHeight` properties: those measure
against the CURRENT rect, so on the first pass they report against the
provisional size and the last row renders outside the box.

Its position is `OverlayX` / `OverlayY` in the config rather than a constant.
That is not gold-plating: "the bottom centre is free" is only true of the
PERMANENT HUD, and tool-specific panels appear there too. The terraform bar was
the one that caught it - measured at 74 reference units tall, which is where the
default `OverlayY = 80` comes from.

Edit them with the game closed: nothing reloads the .cfg while the game runs,
and no hotkey or `set:` command writes either value. The overlay re-applies the
position on every `ConfigFile.SettingChanged` (see the event-driven section
below), which only hotkeys and `set:` commands raise.

### Checking the overlay against a HUD mode

The terraform bar only exists while terraform mode is open, so a log cannot show
the collision and neither can a screenshot taken from the default view. The loop
that works:

    powershell -File tools/game-key.ps1 -vk 76     # 76 = 'L' = Terraform
    echo "shot:C:\temp\shot.png" > "$GAME/BepInEx/cw4dev-commands.txt"

CW4's own keybinds are in `~/Documents/My Games/creeperworld4/settings/controls.xml`
as decimal keycodes - `<Terraform>` is 108 (`l`). `game-key.ps1` needs its
AttachThreadInput dance because Windows refuses `SetForegroundWindow` from a
background process: without it the call silently fails, focus stays where it was
and the keystroke lands in the wrong window (it went to VS Code the first time).
The script now checks the foreground process and reports FAILED rather than
pretending it sent the key.

Take the shot with the in-engine `shot:` command, not a desktop capture: the
game renders at 3840x2160 here while the canvas is authored against 1920x1080,
so measurements off the PNG need halving to get reference units.

Two traps in that one line, both of which cost a round trip. Give `shot:` a
WINDOWS path - a git-bash `/c/Users/...` path is not absolute to the game and
the file lands somewhere else entirely. And never put the path in a `printf`
FORMAT string: `printf 'shot:%s\path\to.png'` turns the backslash-t into a tab
and the game writes a file with a tab in its name. Pass it as an argument
(`printf '%s' "shot:$P"`) or use `echo`.

CW4DevTools has its OWN file-command channel at
`<game>/BepInEx/cw4dev-commands.txt`: `boot:storyN`, `ada:close`,
`sim:run [speed]` / `sim:pause`, `spawn:<RealUnitName> [n]`, `shot:<path>`,
`build:[unit] <x> <y>` (places through the game's own build ghost, so the
unit is real; also `build:scan` and `build:chain`), `dump`, `story:open`,
`planets:dump`, `obj:dump`, `buildings:dump`, `map:dump <path>`,
`map:shot <path.png>` (the straight-down picture of the whole map for the Visual
Tracker pack, [visual-tracker.md](visual-tracker.md#taking-the-pictures)),
`totems:dump`, `wares:names`, `save:auto`, `overlay:dump`,
`span:goto <guid>`, `set:<cheat>=on|off`, the SPAN family
(`span:open`, `span:list`, `span:boot <guid>`, `span:play <guid>`,
`span:swap`, `span:icons`), plus two families worth knowing:
`null:<list|protect|allow|targets|kill>` for nullification experiments (the
finale lock's docstring points here) and `energy:<...>` for the energy model.

`story:open` invokes the Farsite button's own `onClick`, and it exists because
synthetic mouse input does NOT reach CW4's UI - `SetCursorPos` plus `mouse_event`
moves the cursor and the game ignores the click, so the menus cannot be driven
from outside the process. `planets:dump` then reports every planet with its
unlock state AND its world/screen position, because "active and unlocked" does
not mean visible: that is how story20 was found parked off the map (see
docs/research-findings.md). `span:goto <guid>` then pans the level-select camera
to centre a planet, which is how "is it reachable?" gets answered separately
from "does it have a position?" - it moves `Camera.main`, because the Farsite
view is panned by `Span`. `SpanMissionNetwork` carries drag clamps, which
`planets:dump` reports (`DEVSPANNET`); whether they bound this screen is not
settled.

The SPAN family answers the questions that came before any of that. `span:open`
presses the SPAN Experiments button (the randomizer hides it by default via
`ModConfig.ShowSpan`, and a click on an inactive object reports nothing, so the
command checks and says so). `span:list` enumerates the 26 maps from the MENU -
`SpanTile` carries the grid position and objective indicators, `GalaxyMissionPanel.gmd`
carries the title, specifier and guid - which is what made a roster readable
without booting 26 maps, since `data.unity3d` is compressed and nothing can be
extracted offline. `span:boot <guid>` then loads one directly, and
`span:play <guid>` launches it through the level-select click path instead, which
is the difference that matters when testing a swapped planet. It exists so survey work never has to enable the
randomizer just to boot a mission or take a screenshot - doing that repeatedly
is how the Archipelago layer kept getting left switched on. No AP commands here
by design.

All three plugin csprojs (the mod, the debug plugin and the dev tools) accept `-p:SkipDeploy=true` to compile without installing into the
game. Without it, every build re-creates the plugin folder, which silently
re-enabled the randomizer in the middle of a vanilla test session.

### Per-frame work: audit, then events, 2026-08-31

CW4 recomputes a lot of state every tick, so it is tempting to answer everything
with a per-frame write. Most of the time that is the wrong tool, and the audit
found four places where it was.

The audit's first pass THROTTLED and CACHED those four. That cut the cost and
left the architecture polling, which was the wrong answer to the right question:
the question is not how cheap a poll is, it is whether the work belongs in a
frame at all. A second pass replaced the polling with the game's own lifecycle
events, and the tables below record both passes - the throttles are gone.

One honest limit: Unity offers no way to run main-thread code without a frame
hook, so a per-frame CHECK cannot be removed. The goal is that the check is a
single bool test and the per-frame WORK is zero.

**Genuinely per-frame** (leave alone):

| Work | Why |
|---|---|
| Adding energy to the rift lab | "Energy per second" is added to the rift lab's ammo every frame, scaled by frame time - EnergyGranter |
| The storage ceiling | One float compare per frame; it writes only when base + bonus has changed (an item arrived, or the bonus went away and the mission's own ceiling is restored) - EnergyGranter |
| Instant build / indestructible unit pass | The player expects both to act immediately |

**Fixed, and what each one became:**

- **The mission map was a full scene scan per frame.** `TrackerView.ApplyTints`
  ran `FindObjectsOfType<SpanNetworkPlanet>()` in LateUpdate - a whole-scene
  search every frame for twenty-one objects that never change
  while the map is open - and then a `GetComponentsInChildren` per planet and a
  material write per marker.
  It polled for two reasons, and both turned out to have hooks. The planets
  appear when a PANEL opens, not on a scene change: `Span.Start` is that moment,
  so a postfix there says "the map is open" instead of searching to find out. And
  the game's own `SpanNetworkPlanet.Refresh` overwrites our visuals: a postfix
  on `Refresh` re-applies them, to the whole map rather than only the refreshed
  planet (see "The flashing planet: one hook was not enough" below).
  `ApplyTints` is now `if (!_dirty) return;`.
- **The finale lock allocated nineteen strings a frame.** It called
  `MissionsBeaten`, which builds a location name per mission to test it, and
  parsed the mission specifier, both every frame - for an answer that changes
  when a mission is completed. Now recomputed on `ApClient.StateChanged`. One
  pointer compare remains, to notice a mission change; that has no event the mod
  already consumes, and it is a single integer comparison.
- **Location progress walked three sets a frame.** Nullify, totem and cache
  progress each iterate one of the game's sets. Two of the three now have hooks:
  postfixes on `Totem.set_totemComplete` and `InfoCache.DestroyUnit` mark the
  watcher dirty. (The cache hook was `InfoCache.Retrieved` first. It was applied,
  it was on a real method with a plausible name, and a real pickup proved it never
  fired once - collecting a cache destroys the unit and never calls Retrieved.
  See [research-findings.md](research-findings.md).) **A once-a-second poll of
  all three stays, deliberately.** A Harmony patch can apply cleanly and still
  never fire (the Retrieved hook above did: the pickup path never calls it), and
  checks that stop firing entirely would be far worse than checks that arrive a
  second late. The patches give the response; the poll guarantees the
  correctness. Nullification has no hook at all - nothing on
  `UnitManager` or `GameSpace` is named for it, and `Nullifier.FireAtUnit` is
  private and fires repeatedly while the beam is up rather than once on success -
  so it rides the poll.
- **The dev overlay built its string every frame** just to discover it had not
  changed. The first pass compared an integer signature of the toggles instead;
  that was cheap but had to be updated by hand whenever a displayed option was
  added, and forgetting would silently stop the strip updating. It now subscribes
  to BepInEx's `ConfigFile.SettingChanged`, which cannot drift out of step.
  Hotkey handling stays per frame: Unity input has no event model.

**The hooks, and one that does not exist:**

| Hook | Kind | Replaced |
|---|---|---|
| `Span.Start` | public | Polling to notice the mission map opened |
| `SpanNetworkPlanet.Refresh` | public | Re-asserting visuals every frame after the game repaints |
| `Totem.set_totemComplete` | property setter | Polling `gs.totems` |
| `InfoCache.DestroyUnit` | public | Polling `gs.mustCollect` |
| `ApClient.StateChanged` | the mod's own | Recomputing tracker/gate state every frame |
| `ConfigFile.SettingChanged` | BepInEx | The dev overlay's hand-maintained signature |
| `SpanNetworkPlanet.unlocked` setter | property setter | Nothing - it is diagnostic only, counting how often the game writes that property (`diag:span`). The debug plugin's, not the mod's, since 2026-10-20 |

A constraint worth recording: `ApClient` REPLACES the `SlotState` object on
connect, so subscribing once to `State.ItemsChanged` would leave a dead
subscription. `State` is a property whose setter re-wires the events and forwards
them to `StateChanged`, so one client-level subscription serves every consumer.

**Removed rather than optimised:** the dev tools' per-frame `CAN_NULLIFY` hold.
It worked, but it permanently removed the unit from `nullifiableUnits` for the
rest of the mission - a soft-lock waiting to happen, and it made the per-instance
nullify counter register a phantom nullification. The randomizer does the same
job with a Harmony filter on `Nullifier.GetNullifierTargets`, which mutates
nothing and lifts instantly.

### The audit was measured, not just reasoned

Worth recording, because the static audit got one of its own claims wrong.

`TrackerView` now logs `TRACKER: scanned the map` whenever a scene search
FINDS planets (an empty search is not logged), and the debug channel's `perf`
command reports how many recolour passes have run. That turned "the caching
should help" into a number:

| | Scene scans | Recolour passes |
|---|---|---|
| 20s on the main menu, polling | 2256 | - |
| 20s on the main menu, throttled | ~10/sec | - |
| 20s on the main menu, event-driven | **0** | - |
| opening the map, event-driven | **1** | 11 |
| after the finale gate opened | 0 | 13 |

The caching worked for the map, but the first measurement showed 2256 scans in
twenty seconds and nearly all of them returned NOTHING: the Galaxy scene is both
the main menu and the mission map, and the planets only exist once the map is
open. So an empty result is the normal state on the menu, and retrying every
frame there was a whole-scene search about a hundred times a second while the
player read the menu. That is pre-existing behaviour the code review missed and
only the measurement found.

With `Span.Start` driving it instead, the menu never searches per frame - only
when something invalidates the tracker (entering the scene, an Archipelago state
change, a level-select retarget), and those empty searches are not logged - and
opening the map produces exactly one logged scan. The recolour counts prove the
cache does not go stale: they advance when Archipelago state changes and not
otherwise, and the finale's glyph still flips red to green when the gate opens.

**The refactor's own bug, and why it was nearly invisible.** Making the tracker
repaint on `ApClient.StateChanged` broke the colouring, because `StateChanged`
was raised only when an ITEM arrived or the connection status moved - never when
a location was CHECKED. So the finale's glyph stayed red after twelve missions
were beaten. The per-frame poll had covered that gap for as long as it existed,
by rebuilding a signature that happened to include `CheckedLocations.Count`.

Two things came out of that. `ApClient.State` became a property that forwards the
state's own `ItemsChanged` and `LocationsChanged` to `StateChanged`, so every
received item and every checked location, including checks the server reports,
propagates rather than the two that were remembered. And the colouring
became ASSERTABLE: `glyphs:dump` reads the colour back off each glyph's material
and names it, because the only previous way to check it was a screenshot and a
human eye. The colouring had by then broken silently twice - once when locations
became per-instance and `ColorGlyphs` started building names that matched
nothing, and once here. `tools/eventdriven-test.sh` covers both.

**The general rule this settles.** If the game recomputes a value, do not fight
it with a per-frame write - patch the thing that recomputes it. Two cases in the
finale lock make the point: `MissionObjectiveData.customName` accepted a write
that never reached the screen because `ObjectiveRow` rebuilds its label every
frame, and `CAN_NULLIFY` accepted a write the sim undid within a tick. Both
became Harmony postfixes on the game's own code: `ObjectiveRow.LateUpdate`, and
the nullifier's target query `Nullifier.GetNullifierTargets`.

**And the corollary the refactor added, which then caught a real bug.** A patch
being APPLIED is not the same as a patch FIRING. A postfix can attach to a method
IL2CPP never calls, or to a method that is simply not on the path you think it is,
and a safety poll will then cover for it silently forever. So `perf` reports
`totemPokes` and `cachePokes`, and `tools/eventdriven-test.sh` asserts both are
non-zero. The counters are the debug plugin's own postfixes on the same two game
methods (`ModHooks.cs`), so a player's install carries none of them. The totem
count has a limit: the harness completes totems with `totem:complete`, which
calls `Totem.set_totemComplete` itself, so it proves the hook fires on that
setter, not that the game's own totem completion calls it (docs/backlog.md
"Harness checks that cannot fail").

That is not hypothetical: `cachePokes` was **0 after a human collected a cache**.
The cache hook was on `InfoCache.Retrieved`, which is never called on the pickup
path - the poll had been doing all the work since the hook was written. Without
the counter the feature looked fine, because it WAS fine, just for a different
reason than the code claimed. The hook is now on `InfoCache.DestroyUnit`.

The rule: every event hook gets a fired-counter - in the debug plugin, patched
on the same method, never in the mod - and something has to trigger the real
event at least once. "The patch applied" proves very little on its own.

### The flashing planet: one hook was not enough

Reported from play: "Not My Mars" alternating between its planet sphere and its
locked "?". The diagnostic (`diag:watch`, which samples in Update - before our own
LateUpdate can correct anything, so it sees what the player saw) caught it:

    DIAG FLASH: frame=812 story4 'Ruins Repurposed' wantUnlocked=False
                sphereOn=True forceUnlocked=False unlocked=True refreshes=22
    ... twenty-plus consecutive frames, refreshes=22 throughout ...

The Refresh counter never moved during the wrong frames, which rules out "the
game refreshed that planet and we lost the race". The cause is that refreshing
one planet changes its NEIGHBOURS - the map reveals connected planets - so
unlocking "Not My Mars" turned on the sphere of "Ruins Repurposed", whose own
Refresh was never called. A per-instance repaint could not see it, and it stayed
wrong until some unrelated state change happened to trigger a full repaint.

Fix: a Refresh postfix repaints the whole map, not just `__instance`. It
terminates because Paint calls Refresh only when a planet's forceUnlocked
actually changes: the recursion guard swallows a Refresh made inside the
postfix, and a Refresh made by the sweep schedules at most one more sweep,
which finds nothing left to change. Measured: 41 wrong frames before, 2 single
non-consecutive frames after, 0 on a still map.

The general lesson, and it is a correction to the section above: "hook the thing
that overwrites you" is right, but the thing that overwrites you is not always
the object you are looking at.

### Icons that were not ours: the map's marker set can disagree with the mission

Also reported from play: planets showing up with icons that were not one of the
four tracker colours. `glyphs:dump` named the colour as `OTHER(0.00,1.00,0.00)` -
the game's own bright green, which the mod had left alone.

Farsite is the case. Its map marker is objective type 1 (Totems), and the mission
has no totems at all - measured live, `totems=0 infoCaches=2` with only objective
slot 5 (Custom) enabled. So that marker maps to no Archipelago location,
`ColorGlyphs` skipped it, and it kept vanilla's green - which in this map's
language now means "reachable and in logic". A confident green icon for something
that is not a check.

The location table is not the problem: `counts:dump` on story1, story3 and story7
matched `INSTANCE_COUNTS` exactly (2/0/0, 1/4/2, 1/3/4 caches/totems/nullify).
Vanilla's marker set is simply not the mission's objective set.

An unmatched marker takes the MISSION's overall status, so every visible icon is
one of the four colours and none of them lies about reachability. The icon set
itself is now rebuilt from the checks - next section.

### The icon set, not just its colour

The map draws one icon per objective in the MAP FILE's authored list, and that is
not always the mission's real objective set. Tabulated across all twenty planets:
19 agree, Farsite does not. It draws a Totems icon on a mission with no totems,
while its two caches and its custom objective got no icon at all - so their
status could not be read off the map. Vanilla does the same, confirmed by
screenshotting the base game with the randomizer parked, so this is the game's
data rather than a regression.

`TrackerView.ReconcileGlyphs` now makes the set follow the LOCATIONS, via
`MissionRules.ExpectedObjectiveIndices`. Generic rather than a special case for
mission 1: a no-op wherever the game already agrees, and self-correcting if a
game update changes the map data. One cosmetic exception: Farsite's Custom check
is drawn with the Totems icon on purpose (`ObjectiveIcons.IconAlias`, the
designer's call), because what that objective asks is to light two totems after
taking the second cache; the colouring pass maps it back to `Farsite - Custom`.

**It does not require a connection, and the first version wrongly did.** Driving
the icons purely from the AP location list meant that opening the game
unconnected showed vanilla's wrong icon, because that list is empty until a
server sends one - and the map still displays Farsite, since it is the default
starter. Which objectives are CHECKS is a per-seed question; which objectives a
mission HAS is not. `MissionRules.MissionObjectives` is the measured answer to
the second, used as the fallback; locations win once known, because a seed may
exclude some. `MissionObjectivesTests` pins that table against what the game's
own markers draw, so 19 agreeing and Farsite disagreeing is asserted rather than
remembered.

Three measurements made it cheap (details in
[research-findings.md](research-findings.md)): writing `objective` re-textures
the marker, so re-pointing an icon needs no donor and no prefab hunt; the layout
is `x = 0.55 * ordinal` with nothing else varying, so an added icon goes exactly
where the game would have put it; and a clone keeps the SOURCE's position, so the
position must always be written.

It also absorbed a bug nobody had noticed: **Refresh appends markers without
clearing the container**, so every `forceUnlocked` flip left another exact copy
stacked on the previous one. Invisible, because they overlap perfectly. The
reconcile hides the surplus.

Idle cost is zero: 1,250 frames on an open map with the Refresh, paint and
recolour counters unmoved, and one reconcile per planet.

### Screenshots are part of verifying the map

Both of the above were invisible to every log-reading test and were reported by a
player, not caught here. `tools/map-visual-check.sh` puts the map into a known
state - three planets unlocked with a deliberate mix of done and open checks -
screenshots it, and documents the expected result icon by icon so the picture has
a right answer to be compared against.

### Two invariants the cheats must keep

Both were learned the hard way and both are covered by the battery:

1. **Toggling a cheat off undoes it.** Anything that CHANGES a game parameter
   snapshots the original on first apply and restores it on release -
   AllBuildings, GameSpeed, Indestructible's two unit flags, and the rift lab's
   energy ceiling (`MAX_AMMO`). FreezeCreeper cannot snapshot - `World` has a
   setter for the creeper transfer multiplier and no getter - so release writes
   1.0, assumed to be the game's default. Snapshots are dropped on mission
   change so one mission's values are never restored into another.
   Cheats that GRANT something are one-way and are NOT undone: a finished
   building, a healed unit, a filled magazine, stored energy. You cannot un-build a tower, and
   reverting a player's ammo mid-fight would read as a bug. That is acceptable
   only because what they grant is VALID - which it was not once, when ware slots
   were filled with an invented 1000 instead of the unit's own capacity, leaving
   sprayers convinced they were full so they ignored porter deliveries. Switching
   the cheat off did not help, because the bad value was already in the units.
   **Grant the game's own values, never plausible-looking constants.**

2. **Only touch units the player created this mission.** The name list cannot
   distinguish a player's SuperTower or Stash from one the MAP placed - both
   dumped as "MINE" - and an indestructible map object can make a mission
   unwinnable. So the unit pointers present ~2s after mission load are recorded
   as map content and skipped by every cheat; anything appearing later is the
   player's. This closes the whole class rather than patching names one by one.

Hotkeys require a held modifier (default `Ctrl`) because F5-F12 are Creeper World
hotkeys too - bare keys made every toggle also fire a game action.

Four bugs worth remembering, all found by playtest rather than by reading code:

- **Health is not the only way a unit dies.** Indestructible originally just
  held `health` at `MAX_HEALTH`, which looks complete and is not: CW4 has
  destroy paths that never reduce health. `UnitManager.DESTROY_ON_UNEVEN_TERRAIN`
  removes a unit outright when the ground under it stops being flat, and
  `Platform` overrides `DestroyUnit`, so platforms kept dying at full health with
  the cheat on. The game has its own switch for this - the per-unit
  `impervious` bool - and using it is both simpler and complete. The clamp is
  still applied on top, because `impervious` only stops NEW damage; a unit
  already hurt when the cheat went on would otherwise stay hurt and read as the
  cheat not working. The general lesson: when the game already models the thing
  a cheat wants, drive its model instead of simulating the symptom.

- **The energy fields are not the energy.** InfiniteResources wrote
  `energyStore` and `energyProduction`, which showed millions of GEN and
  delivered no energy: both are summaries the sim recomputes, and the store IS
  the rift lab's ammo, capped by its `MAX_AMMO`. The cheat now raises the rift
  lab's `MAX_AMMO` and keeps its ammo there, restoring the ceiling on release.
  See [research-findings.md](research-findings.md), "Energy: the store is the
  rift lab's ammo".
- **A forced flag must be un-forced.** `AllBuildings` wrote all 26 availability
  flags true; switching it off merely stopped writing, leaving every building in
  the sidebar. It now snapshots the mission's values on the first force, restores
  them on release, and calls `LeftPane.RefreshUnitBuildPanes()` so the strip
  actually re-renders. The snapshot is dropped on mission change so one mission's
  flags never leak into another.
- **Filling only non-empty slots fills nothing.** Ware top-up originally skipped
  slots holding 0, so an empty factory never received bluite/redon/liftic - the
  entire point of the cheat.

**Regression battery: `tools/devtools-test.sh`** (game closed; optional mission
arg, default story7). It pins a KNOWN config before launching, boots, builds a
fixture and asserts on log output - 25 checks covering plugin load, randomizer
absence, boot, spawn-by-real-name (a cannon and the rift lab), the map-content
snapshot, the state line, instant build,
weapon ammo, energy, health, the impervious and terrain-destroy flags and their
release, the AllBuildings save/restore pair, freeze creeper, the cheat strip's
redraw count and content, and a zero-error log. One check is reported as SKIP rather than failing,
because the fixture genuinely cannot exercise it.

It exists because ad-hoc checking kept passing while something else broke. In its
first two runs it caught three things eyeballing had missed: instant build
silently off (an earlier `set:instantbuild=off` had persisted into the config),
an assertion on `energyProduction` that the sim recomputes after our write, and
the ware/ammo interaction below. Any change to the cheats should re-run it.

One check reports SKIP: ware filling. A factory spawned by `CreateUnitAtPosition`
is never wired into the packet network, so the fixture now builds a real rift
lab and sprayer through the game's own build ghost (`build:`) - and still
nothing is filled, which rules the network out and leaves the cheat's own
condition (the sprayer's `AMMO_WARES` looks empty on story7). The check passes
if a run ever fills a ware. It is verified by hand instead. Reported rather than deleted -
a false FAIL trains you to ignore the battery, and a silent deletion hides a gap.

The ware/ammo interaction took four attempts and is worth reading in
`TopUpUnit`: every rule that fixed factories broke weapons or vice versa, because
weapon ammo is ware-backed AND a factory's storage is registered in its
`AMMO_WARES`. The working version fills each slot its `AMMO_WARES` asks for and
then sets `u.ammo` LAST,
so it needs no rule distinguishing the two at all.

Deliberately NOT included: "place anywhere" (`UnitBuildGhost.alwaysLegal`).
Whether a location is reachable without air or a porter is exactly what the
survey is trying to establish, so that cheat would corrupt the findings.

`DumpUnits` (Home, or `DumpUnitsOnStart`) logs the game's unit-name registry
and, per unit on the map, its type, data name and whether the cheats consider it
yours. That diagnostic found the cause of pylons and miners ignoring
`InstantBuild`: **the build-pane keys are not unit names**, so those units failed
the player filter and every cheat skipped them. See "Unit names" in
[randomizer-design.md](randomizer-design.md) for the mapping - the same bug was
present in the randomizer's `GameUtil.IsPlayerUnit` and is fixed there too.

`isBuilding` is the correct and only build signal. A "does it have a build bar"
fallback was tried and removed: `HasBuildBar`/`BuildBarCubes` describe the BAR
(5 cubes on everything), not remaining progress, so it flagged every finished
building - including ones instant-built a frame earlier. `FinishBuild` instead
logs one line per unit type it completes, which is how the pylon/miner fix was
proven: `instant-built 'towerbridge'` and `'collector'` now appear where before
the name fix they never did.

**Disabling a plugin: move its folder out of `BepInEx/plugins/`.** Renaming the
folder to `.disabled` does NOT work - BepInEx scans subfolders recursively and
loads the DLL anyway. `BepInEx/plugins-disabled/` is outside the scanned tree.
(Renaming a loose `.dll` to `.dll.disabled` does work, since only `.dll` is
scanned.)

## The debug plugin's command channel

The file-command channel lives in a separate plugin,
`src/CW4Archipelago.Debug`, which deploys to `BepInEx/plugins/CW4ApDebug` on
build and is in no release. Its PRESENCE is the switch - build it and the
channel is live; delete the folder and it is gone. (It used to be a
`DebugCommands` config flag inside the mod, which meant every player installed
a few thousand lines of scaffolding - the exact figure at the split is in
the CHANGELOG, and is deliberately not restated here, because two copies of
one measurement is how they came to disagree. The harnesses still write that
key into the .cfg
and it now does nothing; BepInEx ignores an unknown key, so they were left
alone deliberately - unedited harnesses are the regression test for the split.)
Write commands to `<game>/BepInEx/cw4ap-commands.txt`, read results from
`LogOutput.log`. Commands: connect, disconnect, dump, units, item:<name>,
check:<location>, boot:<storyN>, objective:<n>, win, ada:close, tracker:dump,
story:open, clickplanet:<storyN>, limit:<unit>, ern:status, ware:ids, gatecheck:<storyN>,
say:<text>, showall:on|off, shot:<path>, msgbox:dump, canvas:dump,
hud:dump, minimap:dump, menu:dump, toast:<text>, finale:need <n>, finale:beat
<n>, loc:add <location>, perf, glyphs:dump [planet title], fake:dump [planet
title], totem:complete,
cache:destroy, counts:dump, totems:dump, pane:dump, resources:dump,
resources:zonetest, diag:span, diag:watch [seconds], diag:refresh <planet title>,
grant:<unit key>, items:clear, loadsave:[storyN] (with no argument, or a
number, it loads the first load row), obj:dump, null:dump,
inst:dump, ui:input, ui:keys [off], msgbox:fill [n], spawnat:<key> <x> <y>,
measure:ware|move|build|energy, ada:clear, ui:text [filter], ui:hide <text>,
upgrade:units [filter], the `ern:` family (dump, erns, stats, ui, resources,
dumpall, free, cap [v|off], assign <i>, release <i>), the `boon:` family (ammo,
shield, cache <ware|all> [amount] [create], surge <i>, energy [fraction]),
plus `sim:`, `spawn:` and `trap:` described below.

Six of those exist for the event-driven work and are worth knowing:
`glyphs:dump` reads each objective glyph back off the live object - colour named
RED/YELLOW/GREEN/GREY, plus name, activeSelf, localPosition, material and
`_MainTexture` - so both the colouring AND the icon set can be asserted from a
log instead of eyeballed in a screenshot, and a HIDDEN marker can be told from an
ABSENT one; `fake:dump` calls each planet's `FakeIsMissionObjectiveComplete`
for every objective slot - the map's own completion query, which
`FakeCompletePatch` answers from the multiworld - so a fall-through to the local
save shows up as a wrong True or False; `diag:refresh` calls the game's Refresh on one planet and reports its
objective child count either side, which is how "Refresh appends markers" was
measured (and it adds markers as a side effect, so it is a measurement, not
something to leave running); `perf` reports recolour passes plus how
many times each location patch has fired; `totem:complete` drives
`Totem.totemComplete` on one live totem, which really completes it and really
goes through the patched setter; `cache:destroy` destroys one info cache, which is
the effect a pickup has. A real pickup is scripted too, by
`tools/cache_autotest.sh`: mouse input does not reach CW4's UI, but the dev
tools' `build:` drives the game's own build ghost, so it builds a real network
to the cache. `tools/cache-handtest.sh` is the hand route, kept as a check that
the automated one measures the same thing.

The dev tools have `overlay:dump`, which reports the cheat strip's text and how
many times it has been redrawn - the strip is event-driven now, and a lost
subscription would otherwise leave it quietly showing stale cheat state.

Test scaffolding and the traps spike (see
[traps spike](design/2026-08-26-traps-spike.md)):
`sim:run [speed]` clears every `GameSpace.pauseOwner` entry so a
battery can run the sim without a human pressing play (`sim:hold on|off` keeps
clearing them every frame, `sim:pause` pauses again); `spawn:<unitKey> [n]`
places units beside the rift lab (or at map centre before it exists) so
unit-targeting effects have targets (the debug channel's `spawn:` lowercases its
argument and passes it straight through, so it takes the lowercased unit name -
`spawn:commandbase`, `spawn:erninterface` - and a build-pane key like `riftlab`
places nothing; `spawnat:` alone maps the four aliases. See
[in-game-testing.md](in-game-testing.md));
`trap:<name> [args]` fires one trap effect - `scatter` (spores at random
points), `building` (spores at random player buildings), `spore` (whichever is
configured), `creep`, `energy`, `emit`, `stun`, `drain` - plus `status` for a readback (including the
player/non-player unit histogram that catches a trap silently affecting
nothing), `set k=v` for live tuning in depth units, and the diagnostics `aim`
(where spores actually aim) and `coord` (cell/world mapping). Omitted or zero
arguments use the `trap:set` override if there is one, else the tuned
constants in `TrapEffects.cs`; `trap:set` never changes what a received trap
fires. Everything but the six player effects lives in
`src/CW4Archipelago.Debug/DebugTraps.cs`.

**These are no longer dormant.** All seven have real AP item names in
`TRAP_ITEMS` (`apworld/cw4/items.py`) and SIX of them are generated:
`POOL_TRAP_ITEMS` holds Emitter Overdrive out, because it does nothing on a
mission with no emitters - roughly a quarter to a third of the campaign (see the
traps spike). The mod does not apply it either; `trap:emit` in the debug
plugin is the only way to fire that effect. The six are drawn from the filler pool at `trap_percentage`
(default **50**), fired on receipt by `Appliers/TrapApplier.cs` off a persisted high-water
mark, with the item-name table in `Core/TrapRules.cs` and per-trap frequency
weights in the yaml. The `trap:` commands remain the way to exercise one without
a server.

Two oracles that LOOK authoritative and are not - both cost time before being
caught, so they are worth knowing about before reaching for them:

- **The build-ghost dump** (`DEVTOOLS build ghosts`) reads ghost -> prefab ->
  `GetDataName()`, but every one of the ~60 ghosts reports `(no UnitManager)`.
  The ghost NAMES are still useful - they are registry names, and the absence
  of a `PorterBuildGhost` was itself the clue that "porter" is not a unit name.
- **`pane:dump`'s `=ON`/`=off`** reads `activeInHierarchy`, which on the struct tab
  reflects PAGING, not availability: all six buttons read `=ON` with zero items
  granted. `DEBUG UNITS: structButtons=N` is the count that actually tracks the
  availability flags - watching it go 1 -> 2 -> 3 while granting one item at a
  time is what mapped the buttons to their flags.

`resources:zonetest` is the pattern to copy for any "the count reads zero"
question: two independent readers, a bounds check, and a POSITIVE CONTROL that
writes a known value and reads it back. It closed the power-zone question that a
uniform zero on all 20 missions could not, and the reason it was needed is in
[research-findings.md](research-findings.md) - the fog scan once reported "no fog
cells" on a mission with 7845 of them.

The research probe that produced these findings was deleted on 2026-09-03:
its file-command protocol, unit whitelist, `boot:`, pane refresh and `dump`
capabilities all exist in the mod's own debug channel and in
`src/CW4DevTools/`, and it re-implemented four helpers that now live in
`GameUtil`. Git history keeps it. The three batteries that DROVE it -
`battery2.sh`, `erntest.sh` and `survey.sh`, named here by basename because
they are gone and these are not paths to open - went with it the same day: each wrote to `BepInEx/probe-unlocks.txt`, a file nothing reads any
more, so leaving them would have left three harnesses that look runnable and
cannot run.

`tools/names-probe.sh` dumps the game's naming: the 88-entry registry, the build
ghosts, the CMOD GUIDs, and a `spawn:` pass over candidate names (spawn is a name
oracle - it says outright when a name is not real). `tools/story15-handtest.sh`
sets up a hands-on test with EXACTLY one mission's logic requirements granted and
nothing else, which is how a "is this mission possible without X" question gets
asked faithfully - `UnitGate` enforces the list, so the tester cannot cheat by
accident.

## The harness library (`tools/lib.sh`)

Scripts read the game location from `CW4_DIR` (defaults to the maintainer's
path) and write outputs under the gitignored `.aptest/` in the repo, except
that `names-probe.sh` and the server logs of `apbattery.sh`, `apbattery2.sh`,
`instance-identity.sh`, `msgbox.sh` and `msgfilter.sh` go under `$TEMP`, and
`map-visual-check.sh` writes its screenshot into the game folder.

**`tools/lib.sh` holds that resolution, and every harness sources it.** It sets
`GAME_DIR` from `CW4_DIR`, `GAME_LOG`, the two command-file paths and the two
config paths, plus `REPO`, `AP`, `PLUGINS`, `PARKED`, the `mark`/`since` log
helpers, `MOD_ERROR_RE` (the one pattern for a mod error line - BepInEx pads
the level, so it is `[Error  :` with two spaces, which three harnesses once got
wrong), the `listening`/`find_free_port` port helpers and `require_game`. A new harness needs two lines:

```sh
set -u
. "$(dirname "${BASH_SOURCE[0]}")/lib.sh" \
  || { echo "FATAL: cannot source tools/lib.sh" >&2; exit 1; }
require_game
CMD="$AP_CMD"        # or "$DEV_CMD" - say which channel you mean
```

Three things are deliberately NOT in the library, and the reasons are worth
knowing before adding a fourth:

- **`CMD` and `CFG`.** Some harnesses post to `cw4ap-commands.txt`, some to
  `cw4dev-commands.txt`, and some use BOTH channels in one run. A
  shared `CMD` would post commands to the file the wrong plugin reads and the
  harness would wait for a reply that never comes. Each harness says which it
  means. `CFG` has the same split.
- **`send`.** Each harness has its own, with four behaviours: a fixed 2s sleep,
  an optional argument defaulting to 2 or to 3, and `cmod-traptest.sh`, which
  waits for a log acknowledgement when given one to look for (and otherwise
  sleeps 3s) because an earlier version slept 2s per command and lost five of
  six - the debug channel polls every 30 FRAMES. Unifying it would silently
  retime every harness.
- **`verdict`.** Several definitions with different label prefixes, all of it output a
  human reads to judge a game run.

`CW4_DIR` itself is unchanged - it is the override you set. `GAME_DIR` is what
the resolution produces. The game directory used to be spelled `G` in five
harnesses and `CW4` in seventeen, and the log `LOG` in five and `L` in
seventeen; `G` was the worst of them, because the default path happens to sit on
the `G:` drive and the name read as if it were a drive letter rather than "the
game".

## Releases

### Follow Archipelago's documentation, not intuition

Where Archipelago defines something, use its definition and cite it. Its
`docs/adding games.md` lists the hard requirements and the encouraged features
for a world, and `docs/world api.md` and `docs/apworld specification.md` cover
the rest; naming rules live in the code that does the naming. Two of the rules
below were reverse-engineered from the source rather than assumed, after a guess
went the wrong way.

Where Archipelago defines nothing - what a RELEASE PAGE should contain, for
instance - the next best thing is what shipped mods actually do, surveyed below
rather than invented.

### What a release contains, and why

Surveyed from BepInEx-based Archipelago mods that ship both halves, since there
is no written standard:

| Project | Assets |
|---|---|
| unbeatAP `v0.7.2-alpha` | `unbeatAP.zip` + `unbeatable_arcade.apworld` |
| R.E.P.O. `0.4.3` | `RepoAP.zip` + `repo.apworld` + `R.E.P.O.yaml` |
| Here Comes Niko `0.8.7` | one mod zip; its apworld lives in a separate repo |
| Cuphead `alpha03g.3` | one mod zip, platform-suffixed |

We own the mod AND the world, so we follow the R.E.P.O. shape - one release with the
mod, the world and the yaml - and add the map pack:

- `CW4Archipelago-vX.Y.Z.zip` - the mod. Unzips into the game folder, adding
  `BepInEx/plugins/CW4Archipelago/`. This is the only file most players touch.
- `cw4.apworld` - for whoever GENERATES the multiworld, which is often not the
  same person or machine.
- `Creeper World 4.yaml` - a ready-to-use options file, so a player does not
  have to install Archipelago and generate a template before they can play.

  **Hand-written since v0.2.1: `apworld/cw4/player.yaml`, copied as it is.**
  It used to be the template Archipelago generates from the option docstrings
  (built in a worktree of `minimum_ap_version`, because the dev clone then
  tracked main and once shipped a core option's text from an unreleased
  version). That
  template ran to 635 lines, most of them Archipelago's own boilerplate and
  maintainer notes in the docstrings. The hand-written file is about 120: each
  option at its default, a short comment ending with the values it accepts, in
  the same order as the website's option groups - the arrangement
  alttl-archipelago uses. `TestPlayerYaml` pins it to `CW4Options` in both
  directions, to the defaults and to that order, and CI generates a two-player
  seed from it, so it cannot drift the way a hand-written file otherwise would.
  `.apignore` keeps it out of the built `.apworld`.

  Adding an option therefore means adding it to a group in `option_groups` and
  to `player.yaml` in the same place; the test says which one was missed.

  **The filename is Archipelago's convention, and must not be "tidied".**
  `Options.generate_yaml_templates` writes `get_file_safe_name(game_name) +
  ".yaml"`, and `Utils.get_file_safe_name` strips only the characters a
  filesystem forbids - `<>:"/\|?*`. Spaces are kept. So the correct name is
  literally the game name: `Creeper World 4.yaml`. GitHub displays the download
  as `Creeper.World.4.yaml` because IT rewrites spaces in release assets; that is
  GitHub's doing and is not a reason to rename the file. Presets follow the same
  rule as `<Game> - <Preset>.yaml`.

- `cw4-visual-tracker.zip` - the map pack for Visual Tracker, for players who want it.
  No version in the name: [visual-tracker.md](visual-tracker.md#what-ships).

Versions are semantic and the plugin and world share one number: a release is a
matched pair. Tag as `vX.Y.Z`. Public numbering starts at v0.1.0.

Every release needs notes saying what changed. `CHANGELOG.md` is the source; the
release notes are its section for that version, plus three things the surveyed
mods all include and which only make sense on the release page:

- **A download table** saying which of the files each person needs and
  where it goes. Most players will never read the docs; the release page is the
  documentation they actually see.
- **A compatibility statement.** The mod and the apworld ship as separate files
  and players WILL mix versions - unbeatAP spells out exactly which client and
  apworld versions work together, and R.E.P.O. says "will work with multiworlds
  from 0.4.0 and above". Ours share a version and must match, so say so.
- **Somewhere to send feedback.** unbeatAP points at its Archipelago Discord
  thread; we point at GitHub issues. The convention worth copying from
Here Comes Niko is a Known Issues section - for us that is mainly "no full
playthrough yet", which a player deserves to know before spending an evening.

### Releases are built locally, and cannot be built in CI

CI cannot produce the mod zip. `CW4Archipelago.csproj` references
`$(GameDir)/BepInEx/interop/Assembly-CSharp.dll` and eight more - interop
assemblies BepInEx generates from Creeper World 4's own IL2CPP code. They are
derived from the game, so a public runner cannot legitimately have them and they
must never be committed here. `.github/workflows/ci.yml` therefore cannot build
the shipping plugin at all. What it does cover is six jobs: `version` (the three
version files agree, and main is not sitting past a shipped tag still claiming
its version), `core`,
`apworld`, `compliance` (Archipelago's own world suite on a pruned tree),
`ascii` and `docs` (`tools/check_docs.py`, plus every harness parsing and
sourcing `tools/lib.sh`, and `MOD_ERROR_RE` matching real-format error lines
and being the only copy).

So: run `tools/package-release.ps1` on a machine with the game, then attach the
files from `dist/` with `gh release create`. The only route to a fully
automated plugin build is a self-hosted runner on a machine that owns the game.

## Release checklist

1. Game closed; `dotnet build` clean for all projects.
2. The test tiers, in order: `dotnet test src/CW4Archipelago.Core.Tests` and the
   apworld suite. These are tiers 1 and 2 above and the checklist used to skip
   both. **No count is quoted here on purpose** - this step said "(104 tests)"
   and "(108)" for long enough that both drifted to roughly half the real
   figures, and a stale number that IS the pass criterion is worse than none:
   it reads as a broken suite. Both runners fail loudly on their own.
3. `tools/apbattery.sh` and `tools/apbattery2.sh` - the mod's own end-to-end
   batteries against a real server.
4. `tools/current-map-test.sh` reports no failures, and
   `tools/eventdriven-test.sh` and `tools/devtools-test.sh` both report no
   failures - between them they cover the event hooks, which fail silently.
   (This said "22/22"; the script has 23 verdicts - 17 fixed plus a
   six-iteration loop - and prints no denominator, so a run that silently
   skipped one and printed 22 would have read as correct.)
5. `tools/map-visual-check.sh` and READ the screenshot against the expected
   result in its header. Two map bugs reached a player because every check here
   read the log instead of looking. `tools/objective-complete-test.sh` covers
   the half a screenshot cannot: the map's own per-objective completion answer,
   read back through `fake:dump`, must follow the multiworld rather than the
   local save.
6. Manual smoke: launch, main menu shows the AP panel and slimmed buttons,
   boot two missions, verify unit whitelist and mission locks.
7. **Do not bump here.** The version is bumped in the commit AFTER a release,
   not before it - `tools/package-release.ps1` refuses to package a version that
   has already shipped, so bumping first would package the next number and burn
   this one. The mod's version line is `public const string Version` in
   `src/CW4Archipelago/Plugin.cs`; `[BepInPlugin]` reads `Plugin.Version`
   rather than holding a literal.
8. Write the version's section in `CHANGELOG.md`. The post-release bump opened
   it as `## vX.Y.Z - Unreleased`; give it the release's title and its notes.
   The release notes ARE that section, so it has to be written before step 9 -
   `package-release.ps1` refuses the placeholder title and an empty section.
9. `tools/package-release.ps1` - writes the assets into `dist/`:
   `CW4Archipelago-vX.Y.Z.zip`, `cw4.apworld`, `Creeper World 4.yaml` and
   `cw4-visual-tracker.zip`.
10. Sanity-check the yaml asset by generating from it, solo and multiworld. It is
   the file players start from, so "the defaults generate" is worth proving
   rather than assuming.
11. Test-install the zip into a clean game folder; check
   `BepInEx/LogOutput.log` for the mod + MultiClient.Net load lines.
12. Create the GitHub release with **all** the assets step 9 names. `dist/` also keeps
   the mod zips of earlier versions; leave those out.
13. **Check the version bumped.** `.github/workflows/post-release-bump.yml`
   rewrites all three files and opens the next CHANGELOG section on
   `release: published`, and pushes to main - for a
   pre-release too, since publishing under a `vX.Y.Z` tag consumes that number
   however the release is flagged. It pushes with `GITHUB_TOKEN`, which starts
   no workflow run, so **nothing re-checks that commit**: pull main and look.
   If it did not fire, run `tools/bump-version.ps1 -Commit -Push` by hand. Left
   undone, CI's `version` job fails every subsequent push, because main is then
   sitting past a shipped tag still claiming that tag's number.

## Decompiling game code for reference

Interop assemblies are stubs (signatures only). To inspect them:
`ilspycmd -t <TypeName> "<game>/BepInEx/interop/Assembly-CSharp.dll"`
(`dotnet tool install -g ilspycmd`). Do not commit decompiled output.
