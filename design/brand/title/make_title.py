#!/usr/bin/env python3
"""breaker² game title logo: chamfered 'truck plate' capitals, 3D extrusion, painted/frosted faces, and the ² as a
glowing CB channel display. Writes title-*.svg here. Run: python3 make_title.py"""
import math, os
HERE = os.path.dirname(os.path.abspath(__file__))
f = lambda v: ("%.2f" % v).rstrip("0").rstrip(".")
C = 20          # chamfer size
def poly(pts, x): return "M" + "L".join(f"{f(x+a)} {f(b)}" for a, b in pts) + "Z"

# ---------- glyphs: cap height 200, stem 46, bars 36, 45° chamfers ----------
def E(x):
    return poly([(C,0),(122,0),(122,36),(46,36),(46,82),(108,82),(108,118),(46,118),(46,164),(122,164),(122,200),(C,200),(0,200-C),(0,C)], x), 122
def B(x):
    o = poly([(C,0),(112,0),(142,30),(142,74),(126,96),(148,118),(148,170),(118,200),(C,200),(0,200-C),(0,C)], x)
    u = poly([(46,36),(98,36),(106,44),(106,72),(98,80),(46,80)], x)
    l = poly([(46,116),(102,116),(112,126),(112,154),(102,164),(46,164)], x)
    return o+u+l, 148
def R(x):
    t = math.tan(math.radians(20)); rb = 118 + 90*t; lb = rb - 48; lt = lb - 82*t
    o = poly([(C,0),(112,0),(142,30),(142,86),(118,110),(rb,200),(lb,200),(lt,118),(46,118),(46,200),(C,200),(0,200-C),(0,C)], x)
    u = poly([(46,36),(98,36),(106,44),(106,74),(98,82),(46,82)], x)
    return o+u, rb
def A(x):
    t = math.tan(math.radians(15)); dx = 200*t; W = 52 + 2*dx; th = 48
    xl = lambda y: dx*(1-y/200); xr = lambda y: W - dx*(1-y/200)
    il = lambda y: xl(y)+th; ir = lambda y: xr(y)-th
    ya = 200*(1-(W-2*th)/(2*dx)); yb, yc = 124, 162
    o = poly([(xl(0)+8,0),(xr(0)-8,0),(xr(0)+8*t,8),(W,200),(ir(200),200),(ir(yc),yc),(il(yc),yc),(il(200),200),(0,200),(xl(8)-0,8)], x)
    h = poly([(W/2,ya),(ir(yb),yb),(il(yb),yb)], x)
    return o+h, W
def K(x):
    return poly([(C,0),(46,0),(46,62),(104,0),(162,0),(70,98),(164,200),(106,200),(46,136),(46,200),(C,200),(0,200-C),(0,C)], x), 164

def title_paths():
    parts, x = [], 0
    for g, gap in ((B,16),(R,12),(E,12),(A,4),(K,10),(E,16),(R,0)):
        d, w = g(x); parts.append(d); x += w + gap
    return "".join(parts), x
TD, TW = title_paths()

def seg8(x, y, W=64, H=104, t=18):
    """All seven segments, unlit (the ghost '8' of a real segment display)."""
    m1, m2 = (H-t)/2, (H+t)/2
    outer = f"M{f(x)} {f(y)}H{f(x+W)}V{f(y+H)}H{f(x)}Z"
    holes = f"M{f(x+t)} {f(y+t)}H{f(x+W-t)}V{f(y+m1)}H{f(x+t)}Z" + f"M{f(x+t)} {f(y+m2)}H{f(x+W-t)}V{f(y+H-t)}H{f(x+t)}Z"
    return outer + holes

def seg2(x, y, W=64, H=104, t=18):
    """Angular 7-segment style 2 (the CB channel display)."""
    m1, m2 = (H-t)/2, (H+t)/2
    pts = [(0,0),(W,0),(W,m2),(t,m2),(t,H-t),(W,H-t),(W,H),(0,H),(0,m1),(W-t,m1),(W-t,t),(0,t)]
    return "M" + "L".join(f"{f(x+a)} {f(y+b)}" for a, b in pts) + "Z"

SKEW = -9       # italic lean in degrees (forward motion)
DEPTH = 16      # extrusion steps

def build(theme):
    T = THEMES[theme]
    W, H = 1500, 460
    total = TW + 6 + 110
    ox, oy = (W - total)/2 + 16, 84                 # centred (the skew leans the bottom left)
    defs = f'''<defs>
  <linearGradient id="face" x1="0" y1="0" x2="0" y2="200" gradientUnits="userSpaceOnUse">
    {"".join(f'<stop offset="{o}" stop-color="{c}"/>' for o, c in T["face"])}
  </linearGradient>
  <linearGradient id="frostfade" x1="0" y1="0" x2="0" y2="200" gradientUnits="userSpaceOnUse">
    <stop offset="0" stop-color="#fff" stop-opacity="{T['frost']}"/><stop offset="0.16" stop-color="#fff" stop-opacity="{T['frost']*0.45}"/>
    <stop offset="0.32" stop-color="#fff" stop-opacity="0"/>
  </linearGradient>
  <filter id="wear" x="-5%" y="-5%" width="110%" height="110%">
    <feTurbulence type="fractalNoise" baseFrequency="0.035 0.09" numOctaves="4" seed="7" result="n"/>
    <feColorMatrix in="n" type="matrix" values="0 0 0 0 0  0 0 0 0 0  0 0 0 0 0  0 0 0 -9 {T['wear']}" result="chips"/>
    <feComposite in="SourceGraphic" in2="chips" operator="in"/>
  </filter>
  <filter id="frostgrain" x="-5%" y="-5%" width="110%" height="110%">
    <feTurbulence type="fractalNoise" baseFrequency="0.9" numOctaves="2" seed="3" result="g"/>
    <feColorMatrix in="g" type="matrix" values="0 0 0 0 1  0 0 0 0 1  0 0 0 0 1  0 0 0 2.4 -0.9" result="speck"/>
    <feComposite in="SourceGraphic" in2="speck" operator="in"/>
  </filter>
  <filter id="mud" x="-5%" y="-5%" width="110%" height="110%">
    <feTurbulence type="fractalNoise" baseFrequency="0.03 0.06" numOctaves="5" seed="44" result="n"/>
    <feColorMatrix in="n" type="matrix" values="0 0 0 0 0.17  0 0 0 0 0.11  0 0 0 0 0.06  0 0 0 -26 13.2" result="blobs"/>
    <feComposite in="blobs" in2="SourceGraphic" operator="in"/>
  </filter>
  <linearGradient id="mudfade" x1="0" y1="0" x2="0" y2="200" gradientUnits="userSpaceOnUse">
    <stop offset="0.66" stop-color="#fff" stop-opacity="0"/><stop offset="0.86" stop-color="#fff" stop-opacity="0.8"/><stop offset="1" stop-color="#fff" stop-opacity="1"/>
  </linearGradient>
  <filter id="shadow" x="-10%" y="-20%" width="120%" height="160%"><feGaussianBlur stdDeviation="10"/></filter>
  <filter id="glow" x="-60%" y="-60%" width="220%" height="220%">
    <feGaussianBlur in="SourceGraphic" stdDeviation="7" result="b1"/><feGaussianBlur in="SourceGraphic" stdDeviation="18" result="b2"/>
    <feMerge><feMergeNode in="b2"/><feMergeNode in="b1"/><feMergeNode in="SourceGraphic"/></feMerge>
  </filter>
  <pattern id="scan" width="6" height="6" patternUnits="userSpaceOnUse"><rect width="6" height="2" fill="#000" fill-opacity="0.22"/></pattern>
  <clipPath id="letters"><path d="{TD}" clip-rule="evenodd"/></clipPath>
</defs>'''
    g = f'<g transform="translate({ox} {oy}) skewX({SKEW})">'
    # soft ground shadow
    g += f'<path d="{TD}" fill="#000" fill-opacity="0.55" filter="url(#shadow)" transform="translate({DEPTH*0.9+10} {DEPTH*1.4+16})"/>'
    # extrusion: stacked copies, darkest at the back
    for i in range(DEPTH, 0, -1):
        k = i / DEPTH
        col = mix(T["side_near"], T["side_far"], k)
        g += f'<path d="{TD}" fill="{col}" transform="translate({f(i*0.85)} {f(i*1.25)})"/>'
    # face: paint gradient, dark outline, worn chips, top bevel highlight, frost
    g += f'<path d="{TD}" fill="url(#face)" fill-rule="evenodd" stroke="{T["outline"]}" stroke-width="5" stroke-linejoin="miter" paint-order="stroke"/>'
    g += f'<g clip-path="url(#letters)"><path d="{TD}" fill="{T["chip"]}" fill-rule="evenodd" filter="url(#wear)"/></g>'
    g += f'<path d="{TD}" fill="none" fill-rule="evenodd" stroke="{T["bevel"]}" stroke-opacity="0.55" stroke-width="2.5" transform="translate(1.5 2)" clip-path="url(#letters)"/>'
    g += f'<g clip-path="url(#letters)"><rect x="-20" y="-10" width="{TW+40}" height="80" fill="url(#frostfade)"/>'
    g += f'<rect x="-20" y="-10" width="{TW+40}" height="70" fill="#fff" filter="url(#frostgrain)" opacity="{T["frost"]}"/></g>'
    if T.get("mud"):
        g += f'<g clip-path="url(#letters)"><rect x="-20" y="0" width="{TW+40}" height="210" fill="url(#mudfade)" filter="url(#mud)"/></g>'
    if T.get("interference"):
        # radio interference: two thin horizontal tears through the face, the strip between them shoved sideways
        y0, y1 = 126, 137
        g += f'<rect x="-30" y="{y0}" width="{TW+60}" height="{y1-y0}" fill="{T["bg_hint"]}"/>'
        g += (f'<g clip-path="url(#tear)"><g transform="translate(14 0)"><path d="{TD}" fill="url(#face)" fill-rule="evenodd" '
              f'stroke="{T["outline"]}" stroke-width="5" paint-order="stroke"/></g></g>')
        defs = defs.replace("</defs>", f'<clipPath id="tear"><rect x="-30" y="{y1}" width="{TW+60}" height="7"/></clipPath></defs>')
    g += '</g>'
    # the ² : a CB channel display (dark bezel, glowing amber 7-segment digit, scanlines)
    dx, dy, dw, dh = ox + TW + 6, oy - 10, 104, 140
    disp = (f'<g transform="translate({dx} {dy}) skewX({SKEW})">'
            f'<path d="M14 0H{dw}L{dw} {dh-14}L{dw-14} {dh}H0V14Z" fill="#0B0E10" stroke="{T["outline"]}" stroke-width="5"/>'
            f'<path d="M20 8H{dw-8}V{dh-20}L{dw-20} {dh-8}H8V20Z" fill="#141A17"/>'
            f'<path d="{seg8(20, 18)}" fill="{T["digit_dim"]}" fill-rule="evenodd"/>'
            f'<path d="{seg2(20, 18)}" fill="{T["digit"]}" filter="url(#glow)"/>'
            f'<rect x="8" y="8" width="{dw-16}" height="{dh-16}" fill="url(#scan)"/>'
            '</g>')
    cx = ox + TW/2 - 20
    ty = oy + 200 + DEPTH*1.25 + 62
    tag = (f'<g transform="translate({f(cx)} {f(ty)})">'
           f'<text x="0" y="0" text-anchor="middle" font-family="Inter Display, Inter, sans-serif" font-weight="800" font-size="26" letter-spacing="9" fill="{T["tag"]}">CO-OP OFF-ROAD HAULAGE</text>'
           f'<rect x="-400" y="-12" width="70" height="3" fill="{T["accent"]}"/><rect x="336" y="-12" width="70" height="3" fill="{T["accent"]}"/></g>')
    body = defs + g + disp + tag
    return W, H, body

def mix(a, b, k):
    pa = [int(a[i:i+2], 16) for i in (1, 3, 5)]; pb = [int(b[i:i+2], 16) for i in (1, 3, 5)]
    return "#%02x%02x%02x" % tuple(round(pa[j] + (pb[j]-pa[j])*k) for j in range(3))

THEMES = {
    "hauler": dict(face=[(0, "#FFD27A"), (0.22, "#F2A93D"), (0.62, "#D9822B"), (1, "#A9561A")],
                   side_near="#6E3B14", side_far="#1C120B", outline="#14181B", chip="#3A2A1E", wear=0.62, mud=True,
                   bevel="#FFE7B0", frost=0.85, digit="#FFB547", digit_dim="#4A3A1F", tag="#EEF1F3",
                   accent="#E9A23B", bg=("#1D2731", "#0C1014")),
    "night": dict(face=[(0, "#FFFFFF"), (0.3, "#E4ECF1"), (0.75, "#A9BCC8"), (1, "#7E93A1")],
                  side_near="#1E2B36", side_far="#05080A", outline="#05080A", chip="#53646F", wear=0.66,
                  bevel="#FFFFFF", frost=0.6, digit="#FFB547", digit_dim="#4A3A1F", tag="#C9D5DC",
                  accent="#E9A23B", interference=True, bg_hint="#0B1015", bg=("#101820", "#05080A")),
}
for name in THEMES:
    W, H, body = build(name)
    bg0, bg1 = THEMES[name]["bg"]
    for variant, back in (("", ""), ("-preview", f'<defs><radialGradient id="bgr" cx="0.5" cy="0.45" r="0.8"><stop offset="0" stop-color="{bg0}"/><stop offset="1" stop-color="{bg1}"/></radialGradient></defs><rect width="{W}" height="{H}" fill="url(#bgr)"/>')):
        with open(os.path.join(HERE, f"title-{name}{variant}.svg"), "w") as fh:
            fh.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {W} {H}" width="{W}" height="{H}">{back}{body}</svg>\n')
print("title width", round(TW))
