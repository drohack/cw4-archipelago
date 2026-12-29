# Universal Tracker support

Universal Tracker (UT) is FarisTheAncient's tracker for any Archipelago game.
Creeper World 4 supports it: UT sorts checks into in logic and out of logic
by the same rules as the in-game map tracker. This page is for developers.
Players: [installation.md](installation.md#universal-tracker).

Facts about UT below are read from release **Tracker_v0.3.10**
([source](https://github.com/FarisTheAncient/Archipelago/tree/945b975ef3c67af9e8d2b527d3150bb093754d9f/worlds/tracker)),
which is also the release `tools/ut_check.py` was run against, on Archipelago
0.6.7. UT files are cited by bare name, for example `TrackerCore.py`.

## Words used here

| Term | Meaning |
|---|---|
| internal world | the CW4 world UT generates on the player's PC |
| passthrough | `multiworld.re_gen_passthrough["Creeper World 4"]`: the seed's slot data, handed to the internal world |
| starter | a mission unlocked from the start |
| roster | the missions a seed contains, in level-select order |
| specifier | the game's id for a mission: `storyN`, or a map guid for SPAN (`locations.mission_specifier`) |
| logic requirements | what the seed's difficulty promises. Met: green in the game, in logic in UT |
| physical requirements | the least a check can be done with. Met without logic: the game's yellow, UT's "glitched" |
| finale gate | the wait for `missions_for_finale` beaten missions on winning Founders, on Founders - Custom and on Founders - Nullify 11 |
| completable / beaten | completable: its Mission Complete can be reached. Beaten: that check is done |

## How UT works

1. The player connects to their slot and UT receives the slot data.
2. UT writes a yaml holding only the name and the game, and generates one internal
   world with the slot data as passthrough (`TrackerCore.initalize_tracker_core`,
   `regen_slots`). It runs `generate_early`, `create_regions`, `create_items`,
   `set_rules`, `connect_entrances` and `generate_basic`, and never fills
   (`TrackerCore.TMain`), so item placement does not matter.
3. On every item or check it builds a fresh state from the received items, collects
   the internal world's events, and lists each location that is reachable and still
   unchecked on the server (`TrackerCore.updateTracker`).
4. It then adds the glitch item, collects events again, and lists whatever became
   reachable as glitched.

Two things follow. UT's random numbers are not the seed's, so anything random that
logic uses must come from slot data. And events are collected as soon as their rule
is met, whether or not the player has done them.

Without support, UT draws its own starters. It then shows a check such as
"Home - Cache 1" in logic while Home is locked, because its own draw made Home a
starter.

## What is built

The apworld side is `apworld/cw4/universal_tracker.py`, with small hooks in
`__init__.py`, `rules.py`, `items.py` and `locations.py`. The mod side is
`MissionRules.BeatenSpecifiers` and `BeatenReportKey` in Core, and
`ApClient.ReportBeaten`.

### Restoring the seed

UT rebuilds the rules from the apworld's own code. It does not read the requirement
tables in slot data; those are for the mod. So the internal world only needs what
that code reads:

| Slot data key | Restored as |
|---|---|
| `starter_missions` | `world.starter_missions`, as mission numbers |
| `mission_roster` | `world.mission_roster`, as mission numbers, order kept |
| `logic_difficulty` | the option's value |
| `missions_for_finale` | the option's value |
| `exclude_locations` | the option's value, so UT labels those checks excluded |

With passthrough, `generate_early` calls `universal_tracker.restore` and returns
before any random draw or early-item request. `ut_can_gen_without_yaml` is set, so
no player yaml is needed, and one that is present changes nothing.

Only rostered missions get regions and locations. A SPAN map the seed does not use,
or a campaign mission SPAN pushed out, does not exist in the internal world and
cannot be listed.

The mod, the apworld and the seed are one matched release. All five keys are
required: if one is missing, `restore` raises UT's `TrackerException` with a message
naming it. UT shows its own generic line and prints our message on `/faris_asked`.
The exception is imported inside the function, so the apworld does not need UT.

### Out of logic

`glitches_item_name` names `items.GLITCH_ITEM`. It is progression, has no id, and
is not in `ITEM_NAME_TO_ID`, so it cannot be in a seed and does not change the
datapackage. Under UT every check with requirements, and Victory, uses:

    logic met OR (glitch item held AND physical requirements met)

The glitch item never opens a locked mission and never lifts the finale gate. The
"- Beaten" events have no glitched alternative. In a normal generation the second
half does not exist.

### The finale gate counts missions beaten

Generation gates the finale on missions the player *could* beat. The game waits
until they *are* beaten, and UT does not tell a world which checks are done. So the
mod reports it:

- **Key**: `cw4_beaten_{team}_{slot}` in the server's data storage, with the numbers
  from the server's Connected packet. `universal_tracker.BEATEN_REPORT_KEY` and
  `MissionRules.BeatenReportKey` must stay equal; `tools/ut_check.py` compares them.
- **Value**: a JSON list of specifiers, the whole list each time, never Founders.
- **When**: after every login, even if empty, and whenever the list changes. Missions
  beaten offline are in the next login's report.

UT subscribes to the key through `found_entrances_datastorage_key` and passes each
value to `reconnect_found_entrances`, which replaces `world.ut_beaten`. Under UT the
gate compares the size of that set with `missions_for_finale`.

- A beaten mission counts even while its unlock is missing, which happens when the
  server collects its check.
- Specifiers outside the roster and Founders are ignored.
- No report means no missions beaten.
- With UT's `enforce_deferred_entrances` setting at "off", UT never asks for the key,
  so the gate counts completable missions as generation does.
- UT reuses cached worlds, so every call replaces the whole set.

## Where UT and the game still differ

1. **The mod is offline.** Checks done offline are grey in the game but stay listed in
   UT, and missions beaten offline are not counted. Items received meanwhile show in
   UT first. All of it clears when the mod reconnects.
2. **Founders' Nullify marker** in the game can be green while the finale gate still
   holds the only one left ([backlog.md](backlog.md)). UT leaves that check out, which
   is right.
3. **Reconnecting UT to a seed it has already tracked** shows the previous report until
   the server answers. UT offers no earlier hook.
4. **`enforce_deferred_entrances: "off"`**: the gate counts completable missions.
5. **`/ignore` and `/manually_collect`** change UT only.
6. **Mission Complete** checks are listed in UT; the game's map has no marker for them.
7. **One colour per marker.** A marker on the game's map takes the best colour among
   its objective's remaining checks (`TrackerRules.Aggregate`). UT lists each check, so
   a yellow one can sit behind a green marker.

SPAN logic is experimental. UT and the game use the same requirements for it, so they
agree with each other.

## Changing the logic

A new random draw or yaml option that decides regions or rules needs three things: a
slot data key, a line in `universal_tracker.restore`, and its name in
`REQUIRED_KEYS`. Without them UT silently uses its own draw or the default.
Requirements in `rules.py` need nothing, because UT runs that code.

## Testing

- The Universal Tracker tests in `apworld/cw4/test/` rebuild worlds the way UT does, without
  UT installed, and run with the other apworld tests.
- `tools/ut_check.py` drives the real UT; see
  [developing.md](developing.md#testing), tier 2c.
- `src/CW4Archipelago.Core.Tests/BeatenReportTests.cs` covers the report's key and list.

UT opens a "Select TrackerPlayersPath" folder picker when the Archipelago folder has no
`Players` folder. `tools/ut_check.py` creates one first; any other script that starts UT
should do the same.
