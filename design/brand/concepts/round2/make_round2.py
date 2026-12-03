import math, os, importlib.util
HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("g1", os.path.join(HERE, "..", "make_concepts.py")); g1 = importlib.util.module_from_spec(spec); spec.loader.exec_module(g1)
OUT = HERE
f = g1.f
def svg(name, w, h, body, title):
    with open(os.path.join(OUT, name), "w") as fh:
        fh.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {f(w)} {f(h)}" width="{f(w)}" height="{f(h)}" role="img" aria-labelledby="title"><title id="title">{title}</title>{body}</svg>\n')
def P(d): return f'<path fill="#111" fill-rule="evenodd" d="{d}"/>'

# ---- D: Tread waveform -- chevron tread blocks (45° arms) whose heights follow a spoken waveform ----
def chevron(tip, cy, h, t):
    # pointing right (direction of travel), tip at x=tip; arms at exactly 45°; t = horizontal thickness
    x = tip - h
    return (f"M{f(x)} {f(cy-h)}L{f(tip)} {f(cy)}L{f(x)} {f(cy+h)}H{f(x-t)}L{f(tip-t)} {f(cy)}L{f(x-t)} {f(cy-h)}Z")
def tread(levels, pitch, t, cy, hmax, canvas=256):
    left = min(i*pitch - hmax*l - t for i, l in enumerate(levels))
    right = (len(levels)-1)*pitch
    off = (canvas - (right - left))/2 - left
    return "".join(chevron(off + i*pitch, cy, hmax*l, t) for i, l in enumerate(levels))
def lug(cx, cy, h, w):
    # vertical tread lug with 45° pointed ends; total height 2h
    k = w/2
    return (f"M{f(cx)} {f(cy-h)}L{f(cx+k)} {f(cy-h+k)}V{f(cy+h-k)}L{f(cx)} {f(cy+h)}L{f(cx-k)} {f(cy+h-k)}V{f(cy-h+k)}Z")
D_LEV = [0.22, 0.48, 0.80, 1.0, 0.62, 0.86, 0.40, 0.18]
def waveform(levels, w=20, gap=10, cy=128, hmax=100):
    n = len(levels); span = n*w + (n-1)*gap; x0 = (256 - span)/2 + w/2
    return "".join(lug(x0 + i*(w+gap), cy, max(w*0.75, hmax*l), w) for i, l in enumerate(levels))
d_sym = waveform(D_LEV)

# ---- E: Signal spruce -- tiers are broadcast arcs spreading down from a mast light ----
def sector(cx, cy, r0, r1, a0, a1):
    # annular sector between radii r0<r1, angles a0<a1 (deg, SVG: 90 = straight down)
    p = lambda r, a: (cx + r*math.cos(math.radians(a)), cy + r*math.sin(math.radians(a)))
    x1, y1 = p(r1, a0); x2, y2 = p(r1, a1); x3, y3 = p(r0, a1); x4, y4 = p(r0, a0)
    return (f"M{f(x1)} {f(y1)}A{f(r1)} {f(r1)} 0 0 1 {f(x2)} {f(y2)}L{f(x3)} {f(y3)}A{f(r0)} {f(r0)} 0 0 0 {f(x4)} {f(y4)}Z")
def spruce():
    # The mast is a spruce: two tapering legs (a lattice tower) and up-pointing braces that overhang the legs like
    # branches. Apex light on top. Every brace slope is 30°.
    ax, top, base = 128, 46, 236
    half = (base - top)*math.tan(math.radians(15))   # legs at exactly 15° from vertical
    leg_t = 14
    def leg(sign):
        x0, x1 = ax, ax + sign*half
        return f"M{f(x0 - leg_t/2)} {top}L{f(x1 - leg_t/2*sign - (leg_t/2 if sign<0 else -leg_t/2) )} {base}H{f(x1 + (leg_t/2 if sign>0 else -leg_t/2))}L{f(x0 + leg_t/2)} {top}Z"
    t15 = math.tan(math.radians(15))
    lw = 16                                            # leg width (horizontal)
    ytop_inner = base - (half - lw/2)/t15                # where the inner edges meet
    legs = (f"M{f(ax-lw/2)} {top}L{f(ax-half-lw/2)} {base}H{f(ax-half+lw/2)}L{f(ax)} {f(ytop_inner)}L{f(ax+half-lw/2)} {base}H{f(ax+half+lw/2)}L{f(ax+lw/2)} {top}Z")
    t30 = math.tan(math.radians(30))
    braces = ""
    for y in (86, 130, 176, 222):
        # half-width of the tower at this height, plus the overhang of the branch tips
        w = half*(y-top)/(base-top) + 10 + (y-top)*0.12
        rise = w*t30
        th = 12
        braces += (f"M{f(ax-w)} {f(y)}L{f(ax)} {f(y-rise)}L{f(ax+w)} {f(y)}V{f(y+th)}L{f(ax)} {f(y-rise+th)}L{f(ax-w)} {f(y+th)}Z")
    light = f"M{f(ax-12)} 26A12 12 0 1 0 {f(ax+12)} 26A12 12 0 1 0 {f(ax-12)} 26Z"
    return [legs, braces, light]

# ---- F: Fog lamps -- two headlights crossed by bands of fog (or two eyes) ----
def disc(cx, cy, r): return f"M{f(cx-r)} {f(cy)}A{r} {r} 0 1 0 {f(cx+r)} {f(cy)}A{r} {r} 0 1 0 {f(cx-r)} {f(cy)}Z"
def fog_lamps():
    # A dark spruce: three drooping tiers and a trunk. Inside, low down, two small level lights look back.
    cx = 128
    tiers = [(24, 96, 72/math.tan(math.radians(60))), (70, 152, 58), (122, 214, 82)]      # (top y, bottom y, half-width at the bottom)
    outline = ""
    for top, bot, hw in tiers:
        droop = 10
        outline += (f"M{cx} {top}L{f(cx+hw)} {bot}L{f(cx+hw-droop*1.6)} {bot+droop*0.6:.1f}H{f(cx-hw+droop*1.6)}L{f(cx-hw)} {bot}Z")
    trunk = f"M{cx-12} 214H{cx+12}V236H{cx-12}Z"
    # two pinpoint lights, wound against the tiers so they are real holes (nonzero), inside the lowest tier only
    eyes = ""
    for ex in (cx-15, cx+15):
        eyes += f"M{ex-5} 182A5 5 0 0 0 {ex+5} 182A5 5 0 0 0 {ex-5} 182Z"
    return f'<path fill="#111" d="{outline}{trunk}{eyes}"/>'

svg("d-symbol.svg", 256, 256, P(d_sym), "breaker² symbol D, tread waveform")
svg("e-symbol.svg", 256, 256, "".join(f'<path fill="#111" d="{d}"/>' for d in spruce()), "breaker² symbol E, signal spruce")
svg("f-symbol.svg", 256, 256, fog_lamps(), "breaker² symbol F, fog lamps")

s = 104/200
def lockup(name, body, title):
    svg(name, 256 + 24 + g1.WMW*s + 12, 256, body + f'<g transform="translate(280 {f(128-52)}) scale({f(s)})"><path fill="#111" fill-rule="evenodd" d="{g1.WM}"/></g>', title)
lockup("d-lockup.svg", P(d_sym), "breaker² lockup D")
lockup("e-lockup.svg", "".join(f'<path fill="#111" d="{d}"/>' for d in spruce()), "breaker² lockup E")
lockup("f-lockup.svg", fog_lamps(), "breaker² lockup F")
