# breaker² logo concepts (round 1, greyscale)

Made with the logo-design skill's process: brief, category clichés to avoid, three concepts of different mark types,
built as clean SVG (letters drawn as paths, no fonts), then audited (`svg_audit.py`: scores 97–100, no warnings) and
tested at 64 / 32 / 16 px, one colour and reversed.

| | Concept | Idea | Small sizes |
|---|---|---|---|
| A | **Broadcast B** (letterform) | A mast with two broadcast waves for bowls: breaker, breaker. | Reads as B down to 16 px |
| B | **Twin ruts** (numeral) | The ² as a two-rut track seen from above: the road the crew opens. | Needs a simplified solid "2" below 24 px |
| C | **Bridge out** (wordmark + B² symbol), recommended | A heavy custom wordmark with one clean break: the bridge that's down. | Clearest at 16 px |

Avoided on purpose: mud splatter, tyre-tread textures, distressed military stencils and orange-on-black (the off-road
genre's clichés), and scratchy or dripping horror type.

`make_concepts.py` regenerates every SVG here (`python3 make_concepts.py`). Concepts only: no colour, kit or final
masters yet. The wordmark letters (B R E A K ²) are custom geometry on a 200-unit cap height, so there is no font
licence to worry about.

## Round 2: symbols from the game's world

Round 1 was all letters and numerals. Round 2 draws on the world instead (mud, radio, the mast, the forest, the
unease), each concept fusing two halves of the game. All three score 100 in `svg_audit.py` (angles snapped to 15°/60°).

| | Concept | Idea | Notes |
|---|---|---|---|
| D | **Mud voice** (abstract) | A voice on the radio whose waveform bars are cut like tyre-tread lugs. | Reads first as a waveform; podcast logos use waveforms too |
| E | **The mast is a spruce** (pictorial), recommended | A lattice radio mast whose braces are a spruce's branches, its light on top. | Distinctive; the mast is the story's goal on day 3 |
| F | **Something in the trees** (pictorial) | A dark spruce with two small lights low down, looking back. | The lights disappear below 32 px; can read as cute instead of eerie |

Files in `round2/`; `make_round2.py` regenerates them (it reuses the wordmark from `../make_concepts.py`).
