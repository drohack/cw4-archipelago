# Installation

## What to download

Every step below says which file it needs. The last one is optional.

| file | where |
|---|---|
| `BepInEx-Unity.IL2CPP-win-x64-6.0.0-pre.2.zip` | [BepInEx 6.0.0-pre.2 release](https://github.com/BepInEx/BepInEx/releases/tag/v6.0.0-pre.2) |
| `CW4Archipelago-vX.Y.Z.zip` (the mod) | [this project's releases](https://github.com/drohack/cw4-archipelago/releases/latest) |
| `cw4.apworld` and `Creeper World 4.yaml` | same release as the mod |
| `cw4-visual-tracker.zip`, only for [Visual Tracker](#visual-tracker) | same release as the mod |

Plus [Archipelago](https://github.com/ArchipelagoMW/Archipelago/releases/latest)
itself, **0.6.7 or newer**, if you are the one generating the multiworld. A
player who is only joining someone else's game does not need it.

## Requirements

- Creeper World 4 (Steam, Windows). Tested against the current Steam build
  (Unity 2019.4.23f1, IL2CPP).
- BepInEx **6**, IL2CPP, win-x64, version 6.0.0-pre.2.

  **Why 6 and not 5:** Creeper World 4 is an IL2CPP build of Unity, and
  BepInEx 5 only supports Mono games. IL2CPP support arrives in the BepInEx 6
  pre-releases, so 5 will not load at all here - it is not a matter of
  preferring the newer one.

  **Why that exact pre-release:** 6.0.0-pre.2 is what the mod is developed and
  crash-tested against. Later pre-releases change the Il2CppInterop surface the
  mod compiles against, so mixing versions tends to fail at load with a type
  error rather than anything self-explanatory.

## Step 1: Install BepInEx

Unzip the BepInEx archive directly into the Creeper World 4 install folder -
the folder containing `CW4.exe`. For Steam:
right-click the game -> Manage -> Browse local files.

After unzipping, the game folder contains `winhttp.dll`,
`doorstop_config.ini`, and a `BepInEx` folder next to `CW4.exe`.

## Step 2: First launch

Start the game - from the Steam library or by running `CW4.exe`, either loads
BepInEx - and wait until the main menu appears, then quit.

The first launch takes noticeably longer than usual (up to a few minutes):
BepInEx is generating interop assemblies for the game. This happens once.

## Step 3: Install the mod

Unzip `CW4Archipelago-vX.Y.Z.zip` - from
[this project's releases](https://github.com/drohack/cw4-archipelago/releases/latest) -
into the same game folder. It adds `BepInEx/plugins/CW4Archipelago/` with the mod and its
libraries.

Launch the game. The main menu now shows the Archipelago connection panel;
menus not relevant to the randomizer (Chronom, Mark V, Colonies, editor, and
SPAN Experiments unless ShowSpan is on - see "Configuration") are hidden while
the mod is active.

## Step 4: Archipelago host setup

This step is only for whoever GENERATES the multiworld. If you are joining a
game someone else generated, skip to "Connecting".

1. Install [Archipelago](https://github.com/ArchipelagoMW/Archipelago/releases/latest)
   **0.6.7 or newer** - that is the version the world is tested against in CI,
   and the one its `archipelago.json` declares as its minimum.
2. Put `cw4.apworld` (from the same release as the mod) into the Archipelago
   installation's `custom_worlds/` folder. Create it if it is not there.

   **Which folder is that?** On Windows it is always the Archipelago install
   folder itself: Archipelago has no per-user data folder there. Rather than
   guess: the folder holding `Players/` is the one that also wants
   `custom_worlds/`.
3. Put `Creeper World 4.yaml` (same release) into `Players/`, and edit `name:`
   to your slot name. Every option has a default, so you can change nothing
   else and it will generate.
4. Run `ArchipelagoGenerate.exe` (or `python Generate.py`). It writes a seed
   archive to `output/` containing a `.archipelago` multidata file - that is
   what gets hosted.

To check the world loaded, the generator prints a line per game; look for
`Creeper World 4` with its version and location count.

## Yaml options

Every option has a default, so a yaml that names none of them generates a
sensible seed. All 21 are listed below, followed by the four removed in 0.2.2.
The yaml shipped with the release lists all 21, each with a short description,
grouped and ordered as in the template Archipelago generates from the world's
option groups. The Options Creator in the Archipelago Launcher shows each
option's full description.

**The ones most worth setting:**

| Option | Default | Range | What it does |
|---|---|---|---|
| `missions_for_finale` | 12 | 0 to 19 | How many other missions you must beat before the finale, Founders, can be won. 0 disables the gate |
| `logic_difficulty` | standard | standard, casual, easy | `standard` assumes only what is needed to WIN. `casual` also assumes a sniper or missile launcher from We Were Never Alone (mission 6) onward, so anti-air arrives earlier. `easy` is casual until The Experiment (mission 13), where the campaign starts to get harder, and from there assumes both a sniper and a missile launcher and both a cannon and a mortar |
| `starter_missions` | 2 | 2 to 6 | How many missions start unlocked, drawn from those whose cache needs no item at all (with `span_missions` on, one of them may instead be the SPAN map Far York Farm). The minimum was 1 until 2026-09-03: one starter is a one-location opening, and about one seed in 400 failed to generate from it, so the floor is now 2 |
| `span_missions` | off | on, off | **Experimental.** Mixes the game's 26 SPAN Experiment maps in with the campaign, so the 19 missions behind the goal are drawn from all 45. The level select still holds 20 planets and the goal is still Founders. Their requirements were derived from the game data rather than played, and no one has finished a seed with them yet, so a SPAN mission may need more than its logic says. A SPAN map is beaten by completing any one of its objectives in full (on Chanson, the game also marks its Custom objective required) |
| `early_weapon` | random | mortar, cannon, random | Which of Cannon and Mortar you usually get first: it is placed in one of the checks you can reach with nothing. `mortar` is the slower opening, `cannon` the brisk one. Two exceptions. In a multiworld with other games, if only one check is reachable at the start (about 1 seed in 10 with SPAN on at 2 starters), the mission unlock gets it and the weapon may not come first. And when every player is Creeper World 4 and the opening is narrow (casual or easy logic at 2 starters, or that same SPAN draw), the world places the opening itself: the chosen weapon still arrives before the other one in 99.9 percent of seeds on casual, and 99.3 to 99.7 percent on easy. It barely changes when the OTHER weapon arrives - about two thirds of the way in either way (docs/randomizer-design.md "Which weapon opens the seed"). Before v0.2.1 this was ignored on seeds where every player was Creeper World 4 |
| `trap_percentage` | 50 | 0 to 100 | Share of the filler slots - those left after every unlock, unit, ERN and upgrade item is placed - that are traps. **50 is a lot in a solo game** - lower it if they grate. 0 removes them |
| `progressive_erns` | 4 | 0 to 40 | How many Progressive ERN items go in the pool. ERNs are never required, so this is purely pool budget |

**ERN port upgrades.** Percentages are whole percents. What the upgrades do
at these settings was measured in game, not guessed - see
`docs/ern-upgrade-measurements.md`.

| Option | Default | Range | What it does |
|---|---|---|---|
| `ern_upgrade_copies` | 2 | 0 to 4 | Copies of each of the twelve ERN port upgrade items (a Rate and a Cap for each of six upgrades), so the default puts 24 in the pool. Whatever the count, the last copy lands exactly on the maximum. The default is 2 because 45 percent of these were arriving before the ERN Portal that makes them work |
| `ern_rate_max` | 400 | 100 to 800 | What a full set of Rate copies is worth as a percent of the game's own fill speed. 400 turns 3600 ticks to full efficiency into 900 |
| `ern_cap_max` | 200 | 100 to 400 | How far a full set of Cap copies raises an upgrade's ceiling. 200 is double the game's own |
| `ern_cap_max_build_speed` | 150 | 100 to 400 | The Cap maximum for BUILD SPEED only, which needs its own value because the game shortens build time steeply and non-linearly |

**Energy upgrades.** Both curves are capped, so the copy count IS the number
generated - there is no spare copy, because the per-copy step is the maximum
divided by the count.

| Option | Default | Range | What it does |
|---|---|---|---|
| `energy_storage_max` | 200 | 0 to 900 | How much the rift lab's energy STORE grows at full stack. The lab's own store is about 100, so 900 is roughly 1000 total |
| `energy_storage_copies` | 20 | 0 to 36 | Progressive Energy Storage items in the pool. 200 over 20 is 10 each |
| `base_generation_max` | 10 | 0 to 100 | Extra energy per second the rift lab GENERATES at full stack - income, not store. The game's own production was measured at about 1/sec with the HUD showing GEN 1, so 10 is a large boost |
| `base_generation_copies` | 20 | 0 to 36 | Progressive Base Generation items in the pool. 10 over 20 is 0.5 each |

**Trap weights.** Six options, `0 to 100`, all defaulting to 100, setting the
relative frequency of each trap within the `trap_percentage` share:
`trap_weight_spore_strike`, `trap_weight_spore_scatter`,
`trap_weight_creeper_surge` (the Rift Breach Trap - the option keeps the
old name so existing yamls stay valid), `trap_weight_energy_drain`,
`trap_weight_unit_stun` and `trap_weight_ammo_drain`.

**Removed options.** `trap_weight_emitter_overdrive`,
`filler_energy_storage_weight`, `filler_base_generation_weight` and
`filler_build_limit_weight` did nothing and were removed in 0.2.2. A yaml that
still names one generates normally; Archipelago logs a warning that the option
is not valid and ignores it.

## Connecting

Use the panel on the main menu: server address and port
(e.g. `archipelago.gg:38281`), slot name, password if the room has one.
On connect, mission availability and unit unlocks update to match your
received items. Progress made while playing is sent live. The panel appears
only on the main menu; the level-select screen shows a small connection line.

## Universal Tracker

Optional. The mission map in the game already shows which checks you can reach.
[Universal Tracker](https://github.com/FarisTheAncient/Archipelago/releases) shows
the same thing as a list, in a window of its own.

**The seed must have been made with v0.2.4 or later**, and the mod and
`cw4.apworld` must be from the same release as the seed.

1. Install Archipelago on the PC that will run the tracker, if it is not there.
2. Put two files into Archipelago's `custom_worlds/` folder: `tracker.apworld`, from
   Universal Tracker's releases page (tested with v0.3.10), and `cw4.apworld`, from
   [this project's releases](https://github.com/drohack/cw4-archipelago/releases/latest).
   Replace older copies, and restart the Launcher if it is open. You do not need the
   yaml.
3. Open the Archipelago Launcher and start **Universal Tracker**.
4. Connect with the same server address, slot name and password as in the game. The
   game and the tracker can be connected at the same time.

With Universal Tracker's default colours:

| In the tracker | Meaning |
|---|---|
| white | in logic - green on the game's map |
| yellow | possible, but logic does not promise it - yellow on the game's map |
| light grey | in logic, but you excluded it in your yaml |
| orange | out of logic and excluded |
| not listed | already done, or you cannot reach it yet |

Hinted checks have colours of their own. The tracker lists every check, while a marker
on the game's map takes the best colour among its objective's remaining checks, so a
yellow check can sit behind a green marker.

`Founders - Custom` and `Founders - Nullify 11` stay out of the list, and "Go mode" at
the top does not turn on, until you have beaten enough missions
(`missions_for_finale`). The game reports your
beaten missions when it connects, so if the tracker seems behind, connect the game.

## Visual Tracker

Optional. [Visual Tracker](https://github.com/Wakamu/Archipelago/releases) shows a map of each
mission with a coloured square on every check. While you play, it opens the map of the
mission you are in by itself.

1. Set up [Universal Tracker](#universal-tracker) first. Visual Tracker needs it, so
   the seed must have been made with v0.2.4 or later here too.
2. Put `visualtracker.apworld`, from
   [Visual Tracker's releases](https://github.com/Wakamu/Archipelago/releases) (tested
   with 0.4.1), into Archipelago's `custom_worlds/` folder and restart the Launcher.
3. Start **Archipelago Visual Tracker** from the Launcher and press **Open Folder**. Put
   `cw4-visual-tracker.zip`, from
   [this project's releases](https://github.com/drohack/cw4-archipelago/releases/latest),
   into the folder that opens. Do not unzip it. Then press **Refresh**.
4. Connect with the same server address, slot name and password as in the game.
5. Under **Visual Packs** choose **Creeper World 4**, then open the **Mapping** tab. Do
   this each time you start the tracker or disconnect by hand.

When you update the mod, replace `cw4-visual-tracker.zip` too. Keep only one in the
folder.

| Square | Meaning |
|---|---|
| green | in logic |
| yellow | possible, but logic does not promise it |
| red | you cannot reach it yet, or the mission is still locked |
| dark grey | done |
| cyan, orange, purple | hinted: in logic, possible, out of reach |

The squares in a row in one corner are the checks without a place on the map: Reclaim,
Custom and Mission Complete, in that order. A mission shows only the ones it has.

**A mission is missing from the list?** Only maps with a check you can reach are listed.
Tick **Show out-of-logic tabs** to see all of them. That also lists missions your seed
does not use; their maps have no squares, and there is nothing to do on them.

**The map does not follow the game?** The game must be connected to the same slot. If you
opened another map by hand, the tracker stays there until you start a different mission.

## Configuration

Settings live in `BepInEx/config/com.droha.cw4archipelago.cfg` (created on
first launch):

- `[Connection]` Host, Port, Slot, Password, AutoConnect - connection details;
  AutoConnect joins automatically at the main menu. All five are also editable
  from the in-game panel.
- `[Missions]` ShowSpan - show the SPAN Experiments button (off by default, and
  set only in the file;
  every mission in a seed is on the Farsite level select, including SPAN maps
  that `span_missions` mixes in).

## If the server goes away

Short version: keep playing. Nothing you do offline is lost, and nothing is
rolled back.

Your received items and checked locations are cached per slot under
`Documents/My Games/creeperworld4/archipelago/`.

- **The game starts but there is no Archipelago panel, and the BepInEx console
  flashed up and closed.** The mod is loading into a process the game then
  throws away. Add `steam_appid.txt` containing `848480` next to `CW4.exe`; see
  Troubleshooting for why.
  Nothing is corrupt, and reinstalling BepInEx or the game does not help: a
  clean BepInEx reinstall reproduced it exactly.
- **The connection drops mid-game.** You keep playing. Checks you make are
  queued, and the mod keeps trying to reconnect on its own - backing off 5, 10,
  20, 40 then 60 seconds, for as long as it takes. When it gets back in, the
  queue is sent. You can also reconnect by hand from the main menu.
- **You launch the game and the server is down.** The mod comes up on the slot
  you played last, using the cache, and the missions you have unlocked are
  playable. The status line says how many checks are still waiting from last
  time. Same deal: checks queue and go out when you next connect.
- **You join a different seed.** Progress does not carry across. Each
  multiworld is cached separately by its seed, so the checks you owe seed A stay
  owed to seed A and are sent the next time you connect to it - they are never
  pushed into seed B. Your Creeper World 4 saves are swapped per slot too, so a
  save from one seed never shows up in another.
- **Rehosting the same multiworld on a new port** is the same seed, so just
  change the port and connect. Everything is kept.
- **A wrong slot name or password** is reported and not retried, since retrying
  cannot help. Fix it in the panel and connect again.

## Troubleshooting

### BepInEx runs, then the console closes before the game window opens

This is the one that looks like BepInEx is broken when it is not: the mod loads
correctly and the process it loaded into is then thrown away.

**Create a file called `steam_appid.txt` next to `CW4.exe`, containing just:**

```
848480
```

Creeper World 4 asks Steamworks whether it needs restarting, and
when the exe is started without Steam having told it which app it is, Steamworks
relaunches the game through Steam and exits the original process - the process
BepInEx had just injected into. Measured at one-second resolution:

```
t+1s  PID 42156    BepInEx starting, log being written
t+2s  no process   the first process EXITS - the mod had loaded
t+3s  PID 47544    a second process: the game, with no BepInEx in it
```

The giveaway is the console: **it should stay open for as long as the game is
running.** If it appears, does some work and closes just before the game window
comes up, you are watching this happen.

`steam_appid.txt` tells Steamworks the app id up front, so it does not restart
and the game stays in the process that has the mod.

Launching from the Steam library loads BepInEx as well, so either way of
starting the game works.

Nothing is corrupt, and **reinstalling BepInEx or the game does not help** - a
clean BepInEx reinstall reproduced it exactly.

### Other problems

- **Game starts but no panel / nothing changed**: check
  `BepInEx/LogOutput.log` in the game folder for a line containing
  `CW4 Archipelago ... loading`.
  - File missing entirely: BepInEx is not installed (step 1).
  - File present and the line IS there, but no panel in game: the mod loaded
    into a process the game then replaced - add `steam_appid.txt`, as above.
    Confirm by watching the console: it should stay open for the whole session.
  - File present but the line is missing: the plugin folder is misplaced
    (step 3).
- **Universal Tracker says the world has informed it that your options are
  incompatible**: type `/faris_asked` in the tracker for the reason. If it says the
  seed was made by an older Creeper World 4 apworld, that seed cannot be tracked.
- **Visual Tracker logs "No individual player files found" when it starts**: harmless.
- **Universal Tracker opens a "Select TrackerPlayersPath" window**: your Archipelago
  folder has no `Players` folder. Create an empty one there and pick it.
- **Antivirus complains about winhttp.dll**: this is BepInEx's standard
  loader shim; allow it or install to a whitelisted folder.

## Uninstalling

Delete from the game folder: `winhttp.dll`, `doorstop_config.ini`,
`.doorstop_version`, `changelog.txt`, and the `BepInEx` and `dotnet`
folders, plus `steam_appid.txt` if you added it while troubleshooting. The game
is then fully vanilla; verify files via Steam if unsure.

**Your Farsite saves need one extra step, because the mod moves them.** To keep
one seed's saves from showing up in another, the mod treats
`Documents/My Games/creeperworld4/saves/farsite` as a slot-specific folder: on
connecting to a different slot it moves the current contents into the previous
slot's folder,
`Documents/My Games/creeperworld4/archipelago/save-archive/<seed>-<slot>/`, and
restores the new slot's set from its own folder there. Your original, pre-mod campaign saves are archived under the key
`vanilla`.

So if you uninstall while an Archipelago slot is active, `saves/farsite` holds
that slot's saves and your vanilla campaign is sitting in the archive. To get it
back, first move that slot's saves out of `saves/farsite/` if you want to keep
them, then move the contents of `archipelago/save-archive/vanilla/` into
`saves/farsite/`. Saves are moved, not deleted - the only thing ever replaced
is a file or mission folder of the same name already sitting where a save is
being moved to (a replaced folder goes with every save in it) - so the archive
folder is the place to look for saves that seem to have vanished.

The mod never writes campaign PROGRESS (`mcs.dat`): it drives the mission map's
display from Archipelago state instead of editing the file.
