import math, os
OUT = os.path.dirname(os.path.abspath(__file__))
f = lambda v: ("%.2f" % v).rstrip("0").rstrip(".")

# ---------------- glyphs on cap height 200 (y 0 top .. 200 baseline) ----------------
def B(x):
    return (f"M{f(x)} 0H{f(x+100)}A50 50 0 0 1 {f(x+100)} 100L{f(x+106)} 100A50 50 0 0 1 {f(x+106)} 200H{f(x)}Z"
            f"M{f(x+44)} 36H{f(x+85)}A23 23 0 0 1 {f(x+85)} 82H{f(x+44)}Z"
            f"M{f(x+44)} 118H{f(x+89)}A23 23 0 0 1 {f(x+89)} 164H{f(x+44)}Z"), 156
def R(x):
    cx, cy, r = 92, 59, 59
    xt = 110; yt = cy + math.sqrt(r*r - (xt-cx)**2)       # where the leg leaves the bowl
    t = math.tan(math.radians(30))
    xbr = xt + (200-yt)*t; xbl = xbr - 48; xtl = xbl - (200-118)*t
    return (f"M{f(x)} 0H{f(x+cx)}A{r} {r} 0 0 1 {f(x+xt)} {f(yt)}L{f(x+xbr)} 200H{f(x+xbl)}L{f(x+xtl)} 118H{f(x+44)}V200H{f(x)}Z"
            f"M{f(x+44)} 36H{f(x+84)}A23 23 0 0 1 {f(x+84)} 82H{f(x+44)}Z"), xbr
def E(x):
    return f"M{f(x)} 0H{f(x+120)}V36H{f(x+44)}V82H{f(x+108)}V118H{f(x+44)}V164H{f(x+120)}V200H{f(x)}Z", 120
def A(x):
    # flat apex 48, legs at exactly 75° from horizontal, leg thickness 46 (horizontal), crossbar 128..164
    t = math.tan(math.radians(15)); dx = 200*t; W = 48 + 2*dx; th = 46
    xo_l = lambda y: dx*(1-y/200)                 # outer left edge x at height y
    xo_r = lambda y: W - dx*(1-y/200)
    xi_l = lambda y: xo_l(y) + th                 # inner edges, offset horizontally
    xi_r = lambda y: xo_r(y) - th
    # inner edges meet where xi_l == xi_r
    ya = 200*(1 - (W - 2*th)/(2*dx)) if W - 2*th < 2*dx else 0
    yb, yc = 128, 164
    return (f"M{f(x+xo_l(0))} 0H{f(x+xo_r(0))}L{f(x+W)} 200H{f(x+xi_r(200))}L{f(x+xi_r(yc))} {yc}H{f(x+xi_l(yc))}L{f(x+xi_l(200))} 200H{f(x)}Z"
            f"M{f(x+W/2)} {f(ya)}L{f(x+xi_r(yb))} {yb}H{f(x+xi_l(yb))}Z"), W
def K(x):
    return (f"M{f(x)} 0H{f(x+44)}V58L{f(x+102)} 0H{f(x+156)}L{f(x+56)} 100L{f(x+156)} 200H{f(x+102)}L{f(x+44)} 142V200H{f(x)}Z"), 156
def two(x, y=0, s=1.0):
    # superscript 2: outer arc r38, inner r12 (stroke 26), 45° diagonal tangent to both arcs, bar 26
    P = lambda px, py: f"{f(x+px*s)} {f(y+py*s)}"
    c = 38; k = math.sqrt(0.5)
    ox, oy = c + 38*k, c + 38*k; ix, iy = c + 12*k, c + 12*k
    oxb = (ox+oy) - 74; ixb = (ix+iy) - 74
    d = (f"M{P(0,38)}A{f(38*s)} {f(38*s)} 0 1 1 {P(ox,oy)}L{P(oxb,74)}H{f(x+80*s)}V{f(y+100*s)}H{f(x)}V{f(y+74*s)}"
         f"H{f(x+ixb*s)}L{P(ix,iy)}A{f(12*s)} {f(12*s)} 0 1 0 {P(26,38)}Z")
    return d, 80*s

def wordmark():
    parts, x = [], 0
    for g, gap in ((B, 22), (R, 18), (E, 10), (A, 14), (K, 10), (E, 22), (R, 18)):
        d, w = g(x); parts.append(d); x += w + gap
    d, w = two(x - 2, 0, 1.12); parts.append(d); x += w - 2
    return "".join(parts), x

def svg(name, w, h, body, title):
    with open(os.path.join(OUT, name), "w") as fh:
        fh.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {f(w)} {f(h)}" width="{f(w)}" height="{f(h)}" role="img" aria-labelledby="title"><title id="title">{title}</title>{body}</svg>\n')

WM, WMW = wordmark()

# ---------------- A: Broadcast B (mast + two broadcast arcs) ----------------
def half_annulus(cx, cy, ro, ri):
    return (f"M{f(cx)} {f(cy-ro)}A{ro} {ro} 0 0 1 {f(cx)} {f(cy+ro)}V{f(cy+ri)}A{ri} {ri} 0 0 0 {f(cx)} {f(cy-ri)}Z")
def symA(ox=0):
    # mast (stem) 40 wide; two broadcast arcs, 28 thick, larger at the bottom; 16 gap from the mast, 8 between arcs
    stem = f"M{f(66+ox)} 24H{f(106+ox)}V232H{f(66+ox)}Z"
    up = half_annulus(122+ox, 70, 46, 18)
    lo = half_annulus(122+ox, 180, 52, 24)
    return stem + up + lo
svg("a-symbol.svg", 256, 256, f'<path fill="#111" fill-rule="evenodd" d="{symA(8)}"/>', "breaker² symbol A")

# ---------------- B: Twin ruts ² (a 2 drawn as a two-rut track) ----------------
def rut2():
    # centreline of a 2: arc (c=(128,96), r=56) from 180° over the top to 45° below right, 45° diagonal, base
    c=(128,96); r=56; k=math.sqrt(0.5)
    def track(off, w):
        R_ = r+off
        sx, sy = c[0]-R_, c[1]
        ex, ey = c[0]+R_*k, c[1]+R_*k
        # diagonal to base line y = 200-off, then base to the right
        by = 204 - off
        bx = (ex+ey) - by
        return (f'<path fill="none" stroke="#111" stroke-width="{w}" stroke-linecap="butt" stroke-linejoin="miter" stroke-miterlimit="4" '
                f'd="M{f(sx)} {f(sy)}A{f(R_)} {f(R_)} 0 1 1 {f(ex)} {f(ey)}L{f(bx)} {f(by)}H{f(196)}"/>')
    return track(-17, 18) + track(17, 18)
svg("b-symbol.svg", 256, 256, f'<g transform="translate(0 4)">{rut2()}</g>', "breaker² symbol B")

# ---------------- C: Bridge out (B² with one clean break) ----------------
def broken(d, w, h, cut_y, gap, shift, extra=""):
    top = f'<clipPath id="t"><rect x="-10" y="-10" width="{f(w+40)}" height="{f(cut_y+10)}"/></clipPath>'
    bot = f'<clipPath id="b"><rect x="-10" y="{f(cut_y+gap)}" width="{f(w+40)}" height="{f(h)}"/></clipPath>'
    return (f'<defs>{top}{bot}</defs><path fill="#111" fill-rule="evenodd" clip-path="url(#t)" d="{d}"/>'
            f'<g transform="translate({f(shift)} 0)"><path fill="#111" fill-rule="evenodd" clip-path="url(#b)" d="{d}"/></g>{extra}')
bd, bw = B(0); td, tw = two(bw+14, 0, 0.9)
cbody = broken(bd+td, bw+14+tw, 200, 163.5, 9.5, 5)
svg("c-symbol.svg", 256, 256, f'<g transform="translate({f((256-(bw+14+tw+7))/2)} 28)">{cbody}</g>', "breaker² symbol C")

# ---------------- wordmarks and lockups ----------------
H = 256; pad = 28
svg("wordmark.svg", WMW+2*pad, 200+2*pad, f'<g transform="translate({pad} {pad})"><path fill="#111" fill-rule="evenodd" d="{WM}"/></g>', "breaker² wordmark")
svg("c-wordmark.svg", WMW+2*pad+8, 200+2*pad, f'<g transform="translate({pad} {pad})">{broken(WM, WMW, 200, 163.5, 9.5, 5)}</g>', "breaker² wordmark C")
def lockup(name, sym_body, title):
    s = 104/200                                   # wordmark cap height 104 in a 256-high lockup
    wmw = WMW*s
    total = 256 + 24 + wmw
    body = (f'{sym_body}<g transform="translate(280 {f(128-52)}) scale({f(s)})"><path fill="#111" fill-rule="evenodd" d="{WM}"/></g>')
    svg(name, total+12, 256, body, title)
lockup("a-lockup.svg", f'<path fill="#111" fill-rule="evenodd" d="{symA(8)}"/>', "breaker² lockup A")
lockup("b-lockup.svg", f'<g transform="translate(0 4)">{rut2()}</g>', "breaker² lockup B")
s=104/200
svg("c-lockup.svg", WMW*s+24, 256, f'<g transform="translate(12 {f(128-52)}) scale({f(s)})">{broken(WM, WMW, 200, 163.5, 9.5, 5)}</g>', "breaker² lockup C")
print("wordmark width", WMW)
