# Creeper World 4 Setup Guide

## Requirements

- Creeper World 4 (Steam, Windows)
- BepInEx 6 (IL2CPP, win-x64) - exact tested build linked in the mod's README
- Archipelago 0.6.7 or newer, if you are the one generating the multiworld
- The CW4Archipelago release zip and cw4.apworld from the mod's releases page.
  **Take both from the same release** - the mod and the apworld share one version
  number and are built as a pair. Mixing them is not blocked, but the mod will
  warn you in-game when it notices.

## Installation

1. Install BepInEx: unzip the BepInEx 6 IL2CPP x64 archive into the Creeper
   World 4 install folder (the one containing CW4.exe).
2. Launch the game once and wait for the main menu, then quit. The first
   launch takes noticeably longer - BepInEx is generating interop assemblies.
3. Unzip the CW4Archipelago release zip into the same game folder. It adds
   BepInEx/plugins/CW4Archipelago/.
4. Launch the game. The main menu now shows the Archipelago connect panel.

## Joining a MultiWorld game

1. Enter the server address and port (e.g. archipelago.gg:38281), your slot
   name, and the room password (if any) in the in-game panel.
2. Press Connect. Mission availability updates to match your received items.

Turn on AutoConnect in `BepInEx/config/com.droha.cw4archipelago.cfg` (or from the
panel) and the mod will connect on its own at the main menu, and reconnect when
you return there - which also re-sends anything you checked while offline.

## Using Universal Tracker (optional)

The seed must have been made with version 0.2.4 or later, and the mod and
cw4.apworld must be from the same release as the seed.

1. Put `tracker.apworld`, from
   [Universal Tracker's releases](https://github.com/FarisTheAncient/Archipelago/releases),
   and `cw4.apworld` into Archipelago's `custom_worlds` folder. You do not need the
   yaml.
2. Start Universal Tracker from the Archipelago Launcher.
3. Connect with the same address, slot name and password as in the game.

It lists the checks you can reach now, with out-of-logic ones in yellow.
`Founders - Custom` and `Founders - Nullify 11` wait until you have beaten enough
missions. The game reports those when it connects, so if the tracker seems behind,
connect the game.

If it says your options are incompatible, type `/faris_asked` to see why.

## Using Visual Tracker (optional)

It shows a map of each mission with its checks marked, and opens the map of the mission
you are playing. It needs Universal Tracker, set up as above.

1. Put `visualtracker.apworld`, from
   [Visual Tracker's releases](https://github.com/Wakamu/Archipelago/releases), into
   Archipelago's `custom_worlds` folder and restart the Launcher.
2. Start Archipelago Visual Tracker from the Launcher and press Open Folder. Put
   `cw4-visual-tracker.zip`, from the same release as the mod, there without unzipping
   it, and press Refresh.
3. Connect with the same address, slot name and password as in the game.
4. Under Visual Packs choose Creeper World 4, then open the Mapping tab. Do this each time
   you start the tracker.

Only maps with a check you can reach are listed. Tick "Show out-of-logic tabs" to see the
others; missions your seed does not use then appear too, without any checks.

## Uninstalling

Delete winhttp.dll, doorstop_config.ini, .doorstop_version, changelog.txt,
and the BepInEx and dotnet folders from the game directory, plus
steam_appid.txt if you added it while troubleshooting.

**One extra step for your saves.** So that a save from one seed can never appear
in another, the mod treats
`Documents/My Games/creeperworld4/saves/farsite` as slot-specific: connecting to
a different slot moves the current contents into the previous slot's folder,
`Documents/My Games/creeperworld4/archipelago/save-archive/<seed>-<slot>/`, and
restores the new slot's set from its own folder there. Your original pre-mod
campaign saves are archived under the key `vanilla`.

So if you uninstall while a slot is active, `saves/farsite/` holds that slot's
saves: move them out first if you want to keep them, then move the contents of
`archipelago/save-archive/vanilla/` back into `saves/farsite/`. Saves are moved,
not deleted (a file or mission folder is only replaced when one with the same
name is already where it is being moved to, and a replaced folder goes with
every save in it), so the archive folder is the place to look for
saves that seem to have vanished. Campaign progress (mcs.dat) is not touched at
all.
