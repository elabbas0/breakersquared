# breaker² — Logo guidelines

## 1. The logo
**Idea:** a voice on the radio whose waveform bars are cut like tyre-tread lugs. The **peak of the call is lit amber**,
like a radio's transmit lamp. Mud and radio in one mark.

| Version | File (master SVG) | Use |
|---|---|---|
| Horizontal, primary | `breaker-horizontal.svg` / `-dark.svg` | store pages, title screen, website header, trailer end card |
| Stacked | `breaker-stacked.svg` / `-dark.svg` | posters, merch, square store art, loading screen |
| Symbol | `breaker-symbol.svg` / `-dark.svg` | stand-alone mark 48 px and up |
| Symbol, small-size cut | `breaker-symbol-small.svg` | under 48 px: favicon, taskbar, tiny UI (5 fat lugs) |
| App icon | `breaker-app-icon.svg` | game executable icon, itch/Steam icons, social avatars |
| Wordmark | `breaker-wordmark.svg` / `-dark.svg` | where the symbol is already present nearby |
| Store capsules | `capsule-itch-630x500.svg`, `capsule-steam-920x430.svg` | placeholder covers until key art exists |

Ready-made files are in `export/`:
- one-colour black, white and Night;
- amber mono;
- PNGs at 64, 512 and 1200 px;
- a favicon set: `favicon.ico`, `favicon.svg`, apple-touch and 192/512 icons, a webmanifest and an HTML head snippet.

`make_logo.py` regenerates every master from code (the wordmark letters are custom geometry from
`../concepts/make_concepts.py`). Never redraw or retype the wordmark.

## 2. Clear space
Keep a clear zone of **one lug pitch** around the logo on every side. That is the width of one bar plus one gap, about
12 % of the symbol's height. It scales with the logo.

## 3. Minimum size
| Version | Screen | Print |
|---|---|---|
| Horizontal | 120 px wide | 30 mm wide |
| Stacked | 64 px wide | 18 mm wide |
| Symbol | 48 px (below that use the small-size cut) | 8 mm |
| Small-size cut / app icon | 16 px | 5 mm |

## 4. Colour
| Name | HEX | RGB | CMYK (approx.) | Role |
|---|---|---|---|---|
| **Night** | `#14181B` | 20 24 27 | 26 11 0 89 | primary dark: backgrounds, the mark on light |
| **Frost** | `#EEF1F3` | 238 241 243 | 2 1 0 5 | the mark on dark; light backgrounds |
| **Signal Amber** | `#E9A23B` | 233 162 59 | 0 30 75 9 | the lit peak; the one accent across the brand |
| **Mud** | `#5C4632` | 92 70 50 | 0 24 46 64 | secondary: merch, print backgrounds |

- **Approved pairs:** Night + amber peak on Frost or white · Frost + amber peak on Night · one-colour Night on light ·
  one-colour white on dark photos or on Mud · amber mono on Night.
- **Amber is for the peak and small accents, never for text on light backgrounds:** its contrast on white is
  only about 2.2:1. On Night it is 8:1, which is fine for text.
- **Pantone:** match in print proofs. The CMYK values above are conversions, not a guarantee.

## 5. Typography
The wordmark is custom lettering, not a font. For UI and marketing text, use the game's HUD style: white capitals, wide
tracking, one accent colour (`UiTheme`), with a geometric sans of your choice that allows commercial use (for example
Inter or Archivo, both SIL OFL).

## 6. Don'ts
- Don't stretch, squash or rotate the logo.
- Don't light more than one bar, or move the lit bar from the peak.
- Don't recolour it outside the palette, or put the amber peak on the white wordmark's bars.
- Don't add mud splatter, shadows, glows, outlines or gradients: the in-game dirt shader is for trucks, not the logo.
- Don't rearrange the lockups or change the size relationship between symbol and wordmark.
- Don't use the full 8-bar symbol below 48 px: switch to the small-size cut.
- Don't place it on busy key art without enough dark or light space behind it.

## 7. Notes
- **Trademark:** not checked. Run a trademark search (EUIPO, USPTO and the stores) before release.
- **Tested:** `svg_audit.py` gives 98–100 for every master; checked at 16, 24, 32 and 64 px, in one colour, reversed and in mockups (`board/`).
