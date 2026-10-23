# cw4-archipelago

Creeper World 4 Archipelago randomizer: a BepInEx IL2CPP mod (`src/`), an
Archipelago world (`apworld/cw4`) and the harnesses that test them against the
real game (`tools/`). Start with `README.md`, then `docs/developing.md` for the
layout, build setup, test tiers and release process.

## Shipped code stays player code

Nothing in `src/CW4Archipelago`, `src/CW4Archipelago.Core` or the non-test
apworld exists for the debug plugin, the tests or the tools. See
`docs/developing.md` "Which code ships".

## Comments

Every comment and docstring meets all of these:

1. It describes the code directly below it, or the block it heads.
2. Every checkable claim (count, mission name, path, symbol, "X does Y") is true
   of the repo now. A count that will drift names where to find it instead.
3. It matches current policy: this file and `docs/developing.md`.
4. What and why only. No history ("used to", "fixed to match", "the old
   wording"), no dates, no who-found-it narrative. A fact established by hand or
   in-game testing is cited as `proven: <id> (docs/proven-requirements.json)`
   rather than retold.
5. Said once. A second copy is a one-line pointer to the first, or goes.
6. Proportional to the code it sits on. Long rationale lives in `docs/` and the
   comment points to it.
7. ASCII only, in the file's idiom: `///` summaries in C#, docstrings in Python.

SPAN maps are experimental; their code and comments may be knowingly incomplete.

## Proven requirements

`docs/proven-requirements.json` holds each hand-tested fact once: `id`, `claim`,
`method` (how to re-verify), `evidence`, `relied_on_by`, and optionally `doc`
and `experimental`. Add an entry when code or a doc starts relying on a new
hand-tested fact; re-run its method when the game or that code changes.

## Before pushing

- `py -3.13 tools/check_docs.py` (doc and comment checks; CI job "Docs and
  comments do not lie")
- the ASCII check in `.github/workflows/ci.yml` (job "ASCII only"). Run
  locally from the repo root it also walks the git-ignored `.aptest/`, whose
  Archipelago clone fails it; only hits outside `.aptest/` count
- `bash -n tools/*.sh`
- `dotnet test src/CW4Archipelago.Core.Tests -c Release`
- the apworld tests: `docs/developing.md` "Testing", tier 2
