# breaker² — game title logo

The title treatment for store capsules, the title screen, trailers and key art. It sits alongside the flat brand mark
in `../logo/`, which stays for tiny icon uses.

| File | What |
|---|---|
| `title-hauler.svg` / `title-hauler-3000.png` | **Hauler**: amber truck-paint steel, frosted tops, mud crust low down (daytime, the trucking) |
| `title-night.svg` / `title-night-3000.png` | **Night signal**: ice-white steel with a radio-interference tear (night, the unease) |
| `preview-*.png` | the same on a dark background, for review |
| `make_title.py` | regenerates everything; `python3 make_title.py` |

**Construction:**
- **Letters:** chamfered "truck plate" capitals drawn as geometry (stem 46, bars 36, 45° chamfers), with a 9° forward lean.
- **Depth:** a 16-step extrusion.
- **Face:** a painted gradient, worn chips, a bevel highlight, frost settling on the top edges and mud on the bottom (all SVG filters).
- **The ²:** a CB radio channel display, a glowing amber segment "2" over the ghost of the unlit "8".

**Notes:**
- The tagline uses Inter (SIL OFL). Convert it to outlines before final print, or keep it as live text in the engine.
- The SVGs use filters and gradients on purpose (this is title art, not the flat brand mark). Use the PNGs where filter support is unknown.
