#!/usr/bin/env python3
"""breaker² logo masters: "Mud voice" (a radio voice whose waveform bars are cut like tyre-tread lugs; the peak is lit).

Writes every master SVG into this folder. The wordmark letters come from ../concepts/make_concepts.py.
Run: python3 make_logo.py
"""
import importlib.util, math, os

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("concepts", os.path.join(HERE, "..", "concepts", "make_concepts.py"))
C = importlib.util.module_from_spec(spec); spec.loader.exec_module(C)
f = C.f
WM, WMW = C.WM, C.WMW                       # wordmark path on a 200-unit cap height, width WMW

NIGHT, FROST, AMBER, MUD = "#14181B", "#EEF1F3", "#E9A23B", "#5C4632"

# ---- symbol geometry ----
LEVELS = [0.22, 0.48, 0.80, 1.0, 0.62, 0.86, 0.40, 0.18]     # the spoken waveform; index 3 is the peak
PEAK = 3
def lug(cx, cy, h, w):
    k = w/2                                               # 45° pointed ends
    return f"M{f(cx)} {f(cy-h)}L{f(cx+k)} {f(cy-h+k)}V{f(cy+h-k)}L{f(cx)} {f(cy+h)}L{f(cx-k)} {f(cy+h-k)}V{f(cy-h+k)}Z"
def lugs(levels, w, gap, cy=128, hmax=100, canvas=256):
    n = len(levels); span = n*w + (n-1)*gap; x0 = (canvas - span)/2 + w/2
    return [lug(x0 + i*(w+gap), cy, max(w*0.75, hmax*l), w) for i, l in enumerate(levels)]

def symbol_body(ink, accent, levels=LEVELS, peak=PEAK, w=20, gap=10, hmax=100):
    paths = lugs(levels, w, gap, hmax=hmax)
    rest = "".join(p for i, p in enumerate(paths) if i != peak)
    out = f'<path fill="{ink}" d="{rest}"/>'
    if peak is not None:
        out += f'<path fill="{accent}" d="{paths[peak]}"/>'
    return out

SMALL_LEVELS = [0.45, 0.78, 1.0, 0.66, 0.40]                # favicon / app-icon cut: 5 fat lugs
def small_body(ink, accent):
    return symbol_body(ink, accent, SMALL_LEVELS, 2, w=34, gap=14, hmax=104)

def svg(name, w, h, body, title, bg=None):
    rect = f'<rect width="{f(w)}" height="{f(h)}" fill="{bg}"/>' if bg else ""
    with open(os.path.join(HERE, name), "w") as fh:
        fh.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {f(w)} {f(h)}" width="{f(w)}" height="{f(h)}" '
                 f'role="img" aria-labelledby="title"><title id="title">{title}</title>{rect}{body}</svg>\n')

def wordmark(ink, x, y, cap):
    s = cap/200
    return f'<g transform="translate({f(x)} {f(y)}) scale({f(s)})"><path fill="{ink}" fill-rule="evenodd" d="{WM}"/></g>'

# symbol
svg("breaker-symbol.svg", 256, 256, symbol_body(NIGHT, AMBER), "breaker² symbol")
svg("breaker-symbol-dark.svg", 256, 256, symbol_body(FROST, AMBER), "breaker² symbol (on dark)")
svg("breaker-symbol-small.svg", 256, 256, small_body(NIGHT, NIGHT), "breaker² symbol, small-size cut")

# horizontal lockup: symbol 256 high; wordmark cap 104, centred on the symbol; gap = 1 lug pitch x 1.2
CAP = 104; GAP = 36
HW = 256 + GAP + WMW*CAP/200
def horizontal(ink, accent):
    return symbol_body(ink, accent) + wordmark(ink, 256 + GAP, 128 - CAP/2, CAP)
svg("breaker-horizontal.svg", HW + 8, 256, horizontal(NIGHT, AMBER), "breaker² logo")
svg("breaker-horizontal-dark.svg", HW + 8, 256, horizontal(FROST, AMBER), "breaker² logo (on dark)")

# stacked lockup: symbol on top, wordmark below
SW = 620; scap = (SW - 40)/WMW*200
SH = 256 + 20 + scap + 20
def stacked(ink, accent):
    return (f'<g transform="translate({f((SW-256)/2)} 0)">{symbol_body(ink, accent)}</g>'
            + wordmark(ink, 20, 256 + 8, scap))
svg("breaker-stacked.svg", SW, SH, stacked(NIGHT, AMBER), "breaker² logo, stacked")
svg("breaker-stacked-dark.svg", SW, SH, stacked(FROST, AMBER), "breaker² logo, stacked (on dark)")

# wordmark alone
svg("breaker-wordmark.svg", WMW + 40, 240, wordmark(NIGHT, 20, 20, 200), "breaker² wordmark")
svg("breaker-wordmark-dark.svg", WMW + 40, 240, wordmark(FROST, 20, 20, 200), "breaker² wordmark (on dark)")

# app icon: night rounded square, frost lugs, amber peak (small-size cut at 62 % of the tile)
tile = f'<rect width="256" height="256" rx="56" fill="{NIGHT}"/>'
svg("breaker-app-icon.svg", 256, 256, tile + f'<g transform="translate(48.6 48.6) scale(0.62)">{small_body(FROST, AMBER)}</g>', "breaker² app icon")

# store capsule (itch.io cover 630×500, Steam header 920×430): night, horizontal lockup centred
def capsule(name, w, h):
    lw = w*0.78; s = lw/(HW+8); lh = 256*s
    body = f'<g transform="translate({f((w-lw)/2)} {f((h-lh)/2)}) scale({f(s)})">{horizontal(FROST, AMBER)}</g>'
    svg(name, w, h, body, "breaker² store capsule", bg=NIGHT)
capsule("capsule-itch-630x500.svg", 630, 500)
capsule("capsule-steam-920x430.svg", 920, 430)
print("ok", round(HW), round(SH))
