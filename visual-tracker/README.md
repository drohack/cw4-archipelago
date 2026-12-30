# Visual Tracker pack sources

`tools/build_visual_pack.py` makes `cw4-visual-tracker.zip` from this folder. How the
pack works is in [docs/visual-tracker.md](../docs/visual-tracker.md).

- `images/`: one top-down picture per mission, named by the game's id for it.
- `cells.json`: each map's size and the cells of its checks. Written by
  `tools/gen_visual_pack_cells.py`; do not edit it by hand.

The pictures are taken inside Creeper World 4, a game by Knuckle Cracker. The game's art
belongs to its owner, and this repo's [MIT licence](../LICENSE) does not cover it.
