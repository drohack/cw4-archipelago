# Testing against the live game

Everything here was learned by getting it wrong first, usually while reporting
confident numbers. The short version: **look at the screen, and start from a
script that already works.**

## The setup recipe

Do not write a new harness from memory. Start from `tools/cmod-traptest.sh` or
`tools/trapboon-test.sh` - between them they already encode most of this - and
change what the new test needs. Neither asserts its spawns (step 5) or clears
the A.D.A. panels after starting (step 7); add those.

Two command files, two plugins, both installed beside the mod:
`BepInEx/cw4ap-commands.txt` is read by the debug plugin
(`src/CW4Archipelago.Debug`, deployed to `BepInEx/plugins/CW4ApDebug`), and
`BepInEx/cw4dev-commands.txt` by CW4DevTools (`src/CW4DevTools`). Results of
both land in `LogOutput.log`.

    1. taskkill the game, write a known BepInEx config, empty the command file
    2. launch, and WAIT for "SCENE: 'Galaxy'" in the log
    3. grant the mission unlock, boot the mission
    4. turn on the dev-tools cheats
    5. spawn what the test acts on, asserting each placement
    6. sim:run to unpause
    7. clear the ADA panels
    8. only now start measuring

### 4. The dev-tools cheats

Written to a SEPARATE file, `cw4dev-commands.txt`, not the Archipelago one:

    set:instantbuild=on        spawned units finish; without it they are ghosts
    set:infiniteresources=on   nothing waits on energy
    set:indestructible=on      nothing under test dies mid-measurement
    set:allbuildings=on        not with the randomizer installed, as here: its
                               unit gate rewrites the same flags every frame,
                               so grant units with "item:" instead

`instantbuild` is not a nicety. A spawned unit without it is a blue outline: a
real UnitManager with a real MAX_AMMO that is not a weapon. An ammo-refill effect
once reported "filled 5 weapons, 54 ammo added" against five of them.

Leave off any cheat that would mask the effect under test. `trapboon-test.sh`
pins every cheat OFF except instant build: infinite resources would refill what
a drain takes, and indestructible would pre-empt the shield.

### 5. Spawning uses DATA NAMES, not build-pane keys

This project has four name spaces and this is the one that keeps biting:

| you want | build-pane key | spawn key (data name) |
|---|---|---|
| rift lab | `riftlab` | **`commandbase`** |
| ERN port | `ernportal` | **`erninterface`** |

On the debug channel `spawn:riftlab` reports `SPAWN riftlab: 0/1 placed` and
carries on; the dev channel's `spawn:` says `0/1 - is that the REAL unit name?`.
Only the debug channel's `spawnat:` aliases `riftlab`, `pylon`, `miner` and
`ernportal`. Always assert:

    case "$line" in
      *"$want/$want placed"*) ;;
      *) echo "FATAL: did not place"; exit 1 ;;
    esac

A silent 0/1 on the rift lab is what invalidated an entire ERN measurement run:
no base means the mission never starts.

A placed unit is still not one the simulation adopts as a network node: a
spawned lab or tower produces no energy and collects nothing, and a spawned
collector joins no network (proven: spawned-units-not-adopted,
`docs/proven-requirements.json`). Left unfinished beside a real lab, though, it
does draw its build energy from the store (proven:
construction-draws-from-store). Anything that needs
a REAL unit wants CW4DevTools' `build:`, which drives the game's own build
ghost.

### 6. Placing a base is not starting the mission

CW4 holds the sim paused with a pause owner called `main`. `sim:run [speed]`
clears every owner and sets the game speed. Until then `tickCount` does not move,
ERNs fly forever without arriving, and a frozen game reads exactly like a slow
one. Prove it rather than assume it:

    T1=$(ticks); sleep 6; T2=$(ticks)
    [ "$T1" = "$T2" ] && { echo "FATAL: sim not advancing"; exit 1; }

`sim:run 3` also makes long ramps three times faster in wall clock. Ratios between
measurements are unaffected.

**Unpausing once is not enough - use `sim:hold on`.** Opening the A.D.A. log
pauses the sim, and a mission keeps firing story messages that open it, so a run
that unpauses at the start drifts back into being paused partway through. Two
attempts were lost to reordering `sim:run` against `clear_ui` before the real fix
landed: `sim:hold on` force-clears the pause owners every frame and holds until
`sim:hold off` or `sim:pause`. It is a debug-channel command; the dev channel's
`sim:` knows only run and pause, so `sim:hold on` written there unpauses once.

The symptom is deliberately hard to spot - `tickCount` kept advancing while
`GameSpace.paused` read true - so print both, and trust the flag.

### 7. The A.D.A. panels come back

`ada:close` at boot closes nothing, because the story panels appear once the
mission is under way. Clear them AFTER starting, and again before any screenshot:

    ada:close        closes the A.D.A. Log window
    ada:clear        ClearAllRevealedMessages, then hides the story panels
                     already on screen (ADATextBlockRow, MessageArea)
    ui:hide <text>   disables the object owning a piece of on-screen text

`ui:text [filter]` lists every visible UI string with its object path, which is
how to identify a panel instead of guessing at type names in the assembly.

## Acknowledgements must be scoped to the command

Waiting for a log line by grepping the WHOLE log only works for the first command
of its kind. Every repeated command after that matches the previous run's line and
returns instantly, so the read that follows finds nothing.

That is how a live ramp got reported as `eff=0`: the poll sent `ern:dump`, matched
an older dump, read no new output, and the empty string was coerced to zero. The
setup steps looked fine because each of those commands ran once.

Mark the log position BEFORE writing the command, and search only after it:

    send() { mark; printf "%s\n" "$1" > "$CMD"; wait_since "$2"; }
    wait_since() { for i in $(seq 1 25); do since | grep -qa "$1" && return 0; sleep 1; done; return 1; }

This is the same shape as the stale-archive bug in `docs/randomizer-audit.md`:
a check that passes on data left over from the previous iteration.

## Verify the FILE, not the success message

A patch script that prints "patched" has proved what it did in memory, not what
is on disk. Twice a patch was reported as applied and the running script was the
old one - once because a stopped task's `cat > file` heredoc completed AFTER the
edit and quietly restored the previous version, wiping two separate fixes.

After editing, grep the file for a string only the new version contains:

    grep -c "guard_command_file" tools/span-e2e-test.sh   # expect 2, not 0

and confirm no other task is alive that could rewrite it.

## Take screenshots

`shot:` writes a PNG (debug channel default `<game>/ap_shot.png`; the dev
channel's `shot:` needs a path), and it costs one command. Give it a Windows
path: on the MSYS form `pwd` produces it logs a SHOT line and writes nothing
(`tools/span-e2e-test.sh` converts with `cygpath -w`).

An hour of ERN measurement ran behind a full-screen A.D.A. Log modal - no map, no
units, nothing visible - while the log output read like a plausible slow ramp. One
screenshot showed it immediately. **A log is not an observation.** Take a shot at
the start of a run, after the setup, and whenever a number looks surprising.

## "It reported success" is not "it worked"

Two examples from one afternoon, both of which read as green:

- `ada:clear` logged "1 story panel(s) hidden" while the banner the designer had
  complained about twice was still on screen. It had hidden a DIFFERENT panel.
  The owner sits four levels above its text (`MessageArea/ControlRow/Buttons/
  Button/Text`) and the parent-walk stopped one short.
- A patch script printed "patched" while the file on disk was still the old
  version, because a stopped task's heredoc rewrote it afterwards.

A count, a log line, and an exit code all describe what the code THOUGHT it did.
For anything with a visible result, check the visible result.

## Driving the game unattended

Prefer a debug command over asking a human to click. `ern:assign <slot>` calls the
game's own `AssignERN` and removes six drag-and-drops plus several minutes of ramp
from every iteration. If a test needs a human step, that step will be skipped and
the test will rot.

## Put the player's environment back when the harness exits

A harness overwrites `BepInEx/config/com.droha.cw4archipelago.cfg` to get
hermetic settings, and several clear the AP slot cache. Both belong to whoever
plays this install next, and neither used to be restored.

What that cost, on 2026-09-05: a battery left `Host = localhost`,
`Port = 38401`, `Slot = DrohaCW4`, `AutoConnect = true` behind. The player
launched into a real session, the mod dutifully auto-connected to a dead local
port, and the message box filled with "connecting... timed out... disconnected"
while no items arrived - until they noticed and retyped their own server. The
mod was working perfectly; the test rig had repointed it.

`tools/offline-test.sh`, `tools/objective-backfill-test.sh`,
`tools/instance-dump.sh`, `tools/instance-identity.sh`, `tools/msgbox.sh` and
`tools/retry-interval.sh` snapshot the config and the slot cache (`slots/` and
`last-session.json`) before touching either and restore both from an EXIT
trap, so an interrupted run restores too. `tools/span-e2e-test.sh` does the
same for the config and `slots/`, and `tools/span-data-check.sh` for the config
alone. `tools/current-map-test.sh` does it for the config, `saves/` and the
whole `archipelago/` folder, because its logins move saves too. Copy the block
from `tools/offline-test.sh` into any new harness that writes either. Several
harnesses that write the config still do not restore it, among them `apbattery.sh`, `apbattery2.sh`, `eventdriven-test.sh`,
`msgfilter.sh`, `objective-complete-test.sh` and `trapboon-test.sh`.

The same rule covers a subtler one: a harness that deletes `slots/` is deleting
a player's offline cache. It is recoverable - the server is authoritative for
checked locations - but there is no reason to destroy it when moving it aside
costs two lines.

## A harness that reaches no server inherits the last slot played

Since 2026-09-04 the mod comes up on the LAST SLOT PLAYED when no server is
reachable (see
[design/2026-09-04-offline-and-disconnects.md](design/2026-09-04-offline-and-disconnects.md)).
A harness that writes `AutoConnect = false` and starts no server therefore does
NOT start from an empty state - it starts from whatever the previous harness
left in
`Documents/My Games/creeperworld4/archipelago/slots/`.

This is the feature working as designed. It just means "hermetic BepInEx config"
is no longer enough to be hermetic. **Delete the slot cache in step 0:**

```bash
rm -rf "$HOME/Documents/My Games/creeperworld4/archipelago/slots"        "$HOME/Documents/My Games/creeperworld4/archipelago/last-session.json"
```

Deleting `slots/` alone is sufficient in practice - the pointer resolves through
it, so a stale `last-session.json` finds nothing - but deleting both says what
is meant.

How it announced itself: `tools/eventdriven-test.sh` dropped from 22/22 to 21/22
on the assertion "glyph GREEN once the gate opens". With a real seed's 236
locations loaded from a previous battery's cache, `Founders - Custom` is judged
on actual logic instead of being the only location the mod knows about, so its
glyph is legitimately not green. The product was right and the harness was
measuring a state it had not set up.

`apbattery.sh`, `apbattery2.sh`, `energy-draw-test.sh`, `eventdriven-test.sh`,
`instance-dump.sh`, `instance-identity.sh`, `msgbox.sh`, `msgfilter.sh`,
`objective-backfill-test.sh`, `objective-complete-test.sh`, `offline-test.sh`,
`retry-interval.sh`, `span-e2e-test.sh`, `totem-gameplay-test.sh` and
`trapboon-test.sh` clear it. **The
other harnesses that load the randomizer and reach no server do not yet**:
`cache-handtest.sh`, `cache_autotest.sh`, `cmod-traptest.sh`,
`map-visual-check.sh`, `names-probe.sh`, `span-data-check.sh` and
`story15-handtest.sh`. If one of those starts reporting an item or an unlock
nobody granted, this is the first thing to check.

## Two ways a run silently corrupts itself

- **Editing a script bash is executing.** Bash reads a script by byte offset, so
  an edit mid-run resumes at garbage: "unexpected EOF" from a file that passes
  `bash -n`. `TaskStop` first, then edit.
- **Killing the game does not kill the script.** A run whose game has been killed
  keeps writing to the shared command file, and those commands land in the NEXT
  session - stray creeper, cleared ammo, a spawn overwritten mid-flight. One such
  zombie caused a `FATAL: cannon did not place` in an unrelated run. Stop the
  task, then check nothing else can write to `cw4ap-commands.txt`.
- **`TaskStop` does not reliably kill the bash child either.** A stopped sweep
  went on running for another ten minutes: its `ern:assign 1` landed in the
  middle of the REPLACEMENT run's spawn phase and made a healthy run report
  `FATAL: 'ern' did not place`, and both runs appended to the same redirect file
  so the output interleaved. A sweep of the process table then found zombie
  harnesses from several EARLIER SESSIONS still alive.

  Two defences, now in `tools/span-e2e-test.sh` and `tools/span-data-check.sh`
  (they were also in the ERN harnesses, which have since been retired):

      guard_command_file    write a sentinel to the command file before
                            launching, sleep, and abort if anything overwrote
                            it - a direct test of the actual hazard

  and give every run its own output file rather than reusing one name, so a
  straggler's output can never be mistaken for this run's.

  **This is not a historical note; it cost an afternoon again on 2026-09-16.** A
  battery was stopped for a bad argument and restarted seconds later. The stopped
  one kept running, and `apbattery.sh` - which has NO guard - reported 6 of 21
  failures across four unrelated steps: the server-side check, the tracker
  repaint, the unit gate, the objective check, and both mortar assertions. Every
  one of those had its evidence sitting in `LogOutput.log` in the right order,
  which is the signature: **when several unrelated assertions fail and the log
  contains what each was looking for, suspect the command file before the
  product.** A clean re-run was 21 of 21. Only `span-e2e-test.sh` and
  `span-data-check.sh` have the guard; every other harness, `apbattery.sh`
  included, still lacks it. (`tools/cache_autotest.sh` takes a `mkdir` lock,
  which stops only a second run of itself.)

  To audit by hand:

      Get-CimInstance Win32_Process -Filter "Name='bash.exe'" |
        Select-Object ProcessId, CommandLine

## Reading state back

All on the debug channel (`cw4ap-commands.txt`):

| command | reports |
|---|---|
| `ern:dump` | per-slot efficiency from BOTH accessors, docked timestamp, plus `paused` / `tickCount` / `GAME_SPEED` |
| `ern:erns` | every ERN: state (WAITING, BURIED, MOVING_TO_ASSIGNMENT, DOCKING, DOCKED, PARKING), available, docked |
| `ern:stats` | energy fields, range indicators, and per watched unit (cannon, mortar, sniper, missile launcher, collector) MYRANGE / RANGE, plus cooldown for cannons: the observables for Fire Range and Fire Rate. Energy Production, Build Speed and Move Speed are timed with `measure:energy`, `measure:build` and `measure:move`; Mine Production is read from the factory button's rate readout with `ui:text +`, but its mining economy could not be set up by script, so it is unmeasured by script (docs/ern-upgrade-measurements.md "Mine Production: measured, and the three observables it took") |
| `upgrade:units [filter]` | per-unit MYRANGE (effective) and RANGE (base), build cost, ammo, ernDocked |
| `trap:status` | player unit count, units with ammo, energy, emitters |
| `ui:text [filter]` | visible UI strings and their object paths |

Sim state is printed on every `ern:dump` deliberately: a measurement without it
cannot be distinguished later from one taken while paused.

## Things that are timestamps, not counters

`ERNInterface.dockedTimes[i]` is the tick the ERN docked, and efficiency is
`(tickCount - dockedTimes[i]) / EFFICIENCY_TIME`. It does not tick upward, and an
implementation that adds to it each frame both never fires and, if it did, would
slow the ramp down. Verified in game: efficiency rose 0.219 to 0.494 across 990
ticks, exactly 990/3600, while `dockedTimes` never moved.

Before writing to a game field on a schedule, check whether it is an accumulator
or a stamp. The names do not tell you.

## Patch the accessor the SIM reads, not the one your probe reads

`ERNInterface` exposes efficiency twice, and the pair is easy to miss because the
names are near-synonyms:

    GetEff(int)          instance, one port    <- the port's UI
    GetEfficiency(int)   STATIC                <- what the units read

The ceiling item was patched onto `GetEff` only. Every probe also called
`GetEff`, so the boost looked like it worked perfectly - efficiency went to 2.0
on command, reproduced four times - while the sim went on calling the untouched
static and no cannon's range ever moved. The measurement was self-confirming: it
read back exactly the value it had written.

**A test that only reads the value it patched proves the patch applied, not that
the game uses it.** Find every accessor for a quantity before patching any of
them, and log them side by side so a disagreement is visible. `ern:dump` now
prints both.

## Effective values are declared per type, not on the base class

`UnitManager.RANGE` is the BASE range and is constant by design. The effective
value is `MYRANGE`, and it is declared separately on `Cannon`, `Mortar`,
`Sniper`, `MissileLauncher`, `Sprayer`, `Terp`, `Nullifier`, `Chronat` and
`CModUnitManager` (and on a few non-player types) - there is no shared
base-class property, so one `TryCast` finds nothing and a probe written against
`CModUnitManager` silently reports `n/a` for a cannon.

That combination produced a wrong conclusion twice over: the probe printed no
effective range, the test fell back to `RANGE`, and the run reported "the Fire
Range upgrade does nothing" from a number that could not have changed. Reading a
ladder of casts is ugly and correct.

**When an upgrade appears to do nothing, first prove the observable you are
watching is capable of moving at all.**

## Finding the right member without guessing

Guessing member names against a 40 MB IL2CPP assembly does not converge. Reflect
over the interop assembly's metadata instead - no game launch, no execution:

    MetadataLoadContext + PathAssemblyResolver over BepInEx/interop/*.dll

`tools/reflect` does this. It takes a needle and prints `STATIC`/`FIELD`/`PROP`
with the declaring type:

    dotnet run --project tools/reflect -- GetEff
    dotnet run --project tools/reflect -- MYRANGE
    dotnet run --project tools/reflect -- Cannon type

Listing every method matching `GetEff` found the static/instance pair in one
command, after an afternoon of guessing had not. Same for `MYRANGE`, which showed
immediately as a per-weapon-type property.

Do NOT try this with `Assembly.LoadFrom` in PowerShell - the interop assemblies
pull in a resolve cascade that stack-overflows. Metadata-only loading has no such
problem because nothing is executed.

## Make only the units under test fatal

`require_spawn`, in the ERN harnesses (since retired), correctly stopped a run
when the unit being MEASURED was missing.
Applying it to a nice-to-have unit is a different failure: a wrong data name on a
supporting unit killed a 20-minute sweep at setup, after the game had booted
perfectly. Supporting units got `optional_spawn`, which warned and let their
observable read `n/a`.

## Traps and boons have DIFFERENT admission rules

A trap that whiffs feels broken. The player spends a check, receives a
punishment, nothing happens, and the whole trap pool starts to feel suspect -
which is why Emitter Overdrive was pulled from the pool for being dead on
"roughly a quarter to a third of missions"
([design/2026-08-26-traps-spike.md](design/2026-08-26-traps-spike.md)).

A boon that whiffs is a shrug. Designer's ruling, verbatim: *"needs a factory
down, but if they don't have one it just wiffs, which is fine."*

So a boon may depend on infrastructure the player might not have. What it may
NOT do is whiff for a reason the player cannot see or act on. That distinction
killed the three per-ware resource items: a factory only holds wares the MISSION
gives it a channel for, so "Bluite Cache" would have been structurally dead on
most maps with nothing the player could do about it. One "Resource Cache" that
grants whatever the factory can hold pays out wherever a factory exists.

Corollary for the logs: **an effect that whiffs must SAY WHY.** A silent
"0 -> 0" is indistinguishable from a broken write - that exact line appeared for
three wares before the channel check was added, and it read like a bug.

## Read the thing that should NOT move, too

Two effects were doing more than they advertised, in opposite directions, and
neither was visible from its own log line:

    Ammo Resupply   also filled the RIFT LAB, whose "ammo" is the energy store,
                    so it was a silent free full-energy refill
    trap:drain      the same bug with the opposite sign - it emptied the whole
                    economy to zero, which "Ammo Drain" does not claim

`"filled 5 weapons, 54 ammo added"` was true and complete while the effect was
also refilling the entire economy. A test that checks only the advertised
quantity confirms the advertisement, not the behaviour.

Worse, the obvious check does not settle it either: energy MOVES ON ITS OWN as
weapons draw packets, so the store falling after a drain is equally consistent
with the bug and with normal play. The fix was to make the filter report itself
- `[energy stores skipped: 1]` can only be non-zero if the filter ran. When a
quantity has other reasons to move, measure something that can only mean one
thing.

## A wiring edit that reports success is not a wiring edit

`FireBoon` sat with NO CALLERS for an entire session while 63 of 236 pool items
did nothing. The edit meant to add its branch was a string replace whose anchor
did not match, and the script printed "boon dispatch wired" anyway.

Two habits, both cheap:

- **After wiring anything, read the file back** - not the tool's success line.
- **Make the edit fail loudly.** A helper that exits non-zero when the anchor is
  missing turns this whole class of bug into an immediate stop. `sed`/`replace`
  silently doing nothing is the hazard; the Edit tool erroring is the fix.

And when one silent failure is found, **re-verify every other wiring claim from
the same session**, because the same script wrote them all.

## A harness that has not been run is not a passing harness

The 2026-09-07 sweep ran all seven batteries for the first time in a while and
returned 8 failures. **Seven of the eight were defects in the tests, and two of
those were failing BECAUSE the fix under test worked.** The lesson is not "tests
are unreliable" - each of the seven was a specific, avoidable mistake, and the
one real product bug would never have surfaced without them. It is that an
unrun harness rots silently, and rereads as coverage it no longer provides.

**`msgbox.sh` could not pass.** It waited on `MSGBOX: anchored to minimap`, a
string the mod does not emit - the real line is `MSGBOX: built on '<canvas>'` -
so four of its ten assertions were unsatisfiable whatever the box did. It also
called `mark` in four places without DEFINING it (every other harness had one;
`mark` now lives in `tools/lib.sh`, which every harness sources),
which left `MARK` at 0 so `since` returned the whole log and each assertion could
be satisfied by an earlier step's output. Note the direction: the missing helper
made it fail LOOSE, and only the stderr - `mark: command not found`, four times -
said so. **Read the harness's stderr, not only its verdict lines.**

**Assert the mechanism, not an aggregate other inputs also move.** apbattery2
asserted a mission unlock had applied by checking the mission's tracker COLOUR.
Colour comes from `MissionStatus`, which aggregates every location's status, and
all 18 of Sequence's checks needed Terp or Nullifier under that day's rules
(the rules have changed since: its free cache no longer needs Terp) - so the
mission correctly stays `Locked` when its unlock arrives, and the assertion
failed on a working
product. It had passed on the previous seed purely because that run held
different items by then. The fix is to measure the two things the step is about:
`TRACKER: reconciled <mission> icons` for the repaint, and `gatecheck:` for the
unlock. Neither depends on what else the seed handed out.

**A step can destroy its own premise.** offline-test asserted an offline check
gets queued, using a location it needed to be UNCHECKED - one step after a step
that goals the slot. A goal makes the server auto-collect everything
("has collected their items from other worlds", then that very location checked
in the server log), so no unusable-premise case existed to pick from. It reported
a product failure for a state the harness had created. Two habits: **assert the
premise explicitly** so it fails in its own words, and **make the debug command
report which outcome happened** - `check:` printed "(queued)" whenever offline,
including when it had queued nothing, which is what made this unreadable. It now
prints `sent`, `queued` or `already checked, nothing queued`.

**On Windows, a value read back out of a file carries a carriage return.**
`span-e2e-test.sh` wrote its expected mission list with python's `print()`, which
emits CRLF, then grepped the game log for each name. Every grep failed against a
log that plainly contained the name, and the harness reported all twenty missions
missing from a map that had all twenty. `tr -d '\r'` on the way in.
**Anywhere a harness compares a string it read from a file against one it read
from a log, normalise both.**

**Two runs of one harness must not share a path.** `span-e2e-test.sh` starts its
Archipelago server with its console on a file, and that file lived at a fixed
path under the run directory. Start a second run before the first has finished
and the first one's cleanup writes `/exit` into the SECOND one's server: it shut
down mid-test, and every assertion after it failed with "cannot reach server",
which reads exactly like a product regression in the connection code. Anything a
harness writes that a live process is READING needs the pid in its name.

**Assert that a sequence CONTINUES, not that it started.** The one real bug this
sweep found was a reconnect backoff that scheduled attempt 1 and then stopped
forever. `wait_since "attempt 1"` passed; only the assertion for attempt 2 caught
it. Anything with a retry, a backoff, or a poll needs the second iteration
asserted, because the failure mode is always the loop dying after the first.

## "A check fired" is not "the right check fired"

Per-structure identity had been broken since the beginning - the Nth structure
finished sent the Nth check, for 203 of the 236 locations - and **every existing
harness passed throughout**. `eventdriven-test` asserted `totem 1 sent exactly
once (got 1)`, `totem 2 sent exactly once`, `cache 1 sent exactly once`. All
true. All satisfied by a high-water mark that credited the wrong structure.

The assertion that catches it has to close the loop through the game's own state
rather than through the count of events:

1. Ask the game which structures exist and which are done (`inst:dump` prints
   each one's map cell and done-flag).
2. Change exactly one thing.
3. Ask again, and find which CELL became done.
4. Compute that cell's expected instance number **in the harness**, by the
   documented rule, so the mod cannot mark its own homework.
5. Require the location sent to be that instance - and, as the negative half,
   require instance 1 NOT to have been sent when the completed structure is not
   rank 1. That last line is the one that separates the two implementations,
   because the old code sent instance 1 on every first completion.

`tools/instance-identity.sh` does this, and the first run produced exactly the
discriminating case: the game completed the totem at cell (18,185), which ranks
3, and the log read `LOCATION CHECK: Shattered - Totem 3`. The old build would
have said Totem 1 there - which is also, precisely, the play-reported bug
("Shattered says it can do the final totem (top left corner), but you need porter
or platform"), because instance 1 carries no mover requirement.

The general form: when a system maps events to identities, counting the events
tests the counter, not the map. Make the fixture assert the identity, and give it
a case where the two answers differ - a fixture where the right answer and the
wrong answer coincide is not a fixture.

## A cross-side check can go blind exactly where it matters

`tools/audit/audit.py` compares the apworld's trap names against the mod's
`TrapRules.cs`, and matched the C# side by name PREFIX. Renaming a trap to `Rift Breach Trap` -
outside the prefix list - made it report a failure for a correct rename,
indistinguishable from the half-done rename it exists to catch. Bind such a
check to the DECLARATION
(`const string ... = "..."`) rather than to the shape of today's values, and
assert both directions plus the count. `audit.py` now does all three, against
`POOL_TRAP_ITEMS`.
