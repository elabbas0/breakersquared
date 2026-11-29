"""Draw the instrument faces and plates as textures for Unity (PIL only).

Usage: python make_dial_textures.py [out_dir]     default Assets/_Project/Art/Vehicles/Kamaz43114/Textures

The FBX carries the dial discs with UVs and one material per dial (face_dial_<name>), but not the images. These are
those images, drawn for the game: the scene builder makes a lit, back-lit material from each one.

Geometry must match kz_interior.GAUGES: the scale runs clockwise over `sweep` degrees, symmetric about straight
down, and the needle rests on the minimum mark.
"""
import math
import os
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "..", "Assets", "_Project", "Art", "Vehicles", "Kamaz43114", "Textures")
SIZE, SS = 512, 3                      # final size and supersampling
S = SIZE * SS
C = S / 2
BOLD = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
REG = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
COND = "/usr/share/fonts/truetype/liberation/LiberationSansNarrow-Bold.ttf"
random.seed(43114)

WHITE, IVORY, RED, GREEN, AMBER = (236, 236, 228), (224, 220, 202), (214, 38, 28), (60, 168, 70), (236, 160, 30)


def font(px, path=BOLD):
    for p in (path, BOLD):
        try:
            return ImageFont.truetype(p, int(px))
        except OSError:
            continue
    return ImageFont.load_default()


def polar(r, deg):
    a = math.radians(deg)
    return C + r * math.cos(a), C - r * math.sin(a)


def text_at(d, r, deg, t, f, fill):
    x, y = polar(r, deg)
    box = d.textbbox((0, 0), t, font=f)
    d.text((x - (box[0] + box[2]) / 2, y - (box[1] + box[3]) / 2), t, font=f, fill=fill)


def centred(d, y, t, f, fill):
    box = d.textbbox((0, 0), t, font=f)
    d.text((C - (box[0] + box[2]) / 2, y - (box[1] + box[3]) / 2), t, font=f, fill=fill)


def arc(d, r, a_from, a_to, fill, width):
    """Arc at radius r between two scale angles (degrees anticlockwise from +x)."""
    lo, hi = sorted((360 - a_from, 360 - a_to))
    d.arc([C - r, C - r, C + r, C + r], lo, hi, fill=fill, width=int(width))


def face(light):
    """The printed disc: flat colour with a little lift towards the middle, grain, and age on the light ones."""
    base = (222, 217, 196) if light else (13, 13, 14)
    im = Image.new("RGB", (S, S), base)
    grad = Image.radial_gradient("L").resize((S, S))                      # 0 at the centre, 255 at the corners
    lift = Image.new("RGB", (S, S), (236, 232, 214) if light else (26, 26, 28))
    im = Image.composite(im, lift, grad.point(lambda p: min(255, int(p * 1.5))))
    noise = Image.effect_noise((S // 3, S // 3), 14).resize((S, S), Image.BILINEAR).convert("RGB")
    im = ImageChops.add(im, noise, scale=1.0, offset=-128) if light else ImageChops.add(im, noise.point(lambda p: int(p * 0.35)), scale=1.0, offset=-44)
    if light:                                                             # yellowed towards the rim, a few fly specks
        stain = Image.new("RGB", (S, S), (150, 118, 62))
        im = Image.composite(stain, im, grad.point(lambda p: int(max(0, p - 105) * 0.55)))
        d = ImageDraw.Draw(im)
        for _ in range(9):
            a, r = random.uniform(0, 360), random.uniform(0.2, 0.95) * C
            x, y = polar(r, a)
            q = random.uniform(1.5, 4.5) * SS
            d.ellipse([x - q, y - q, x + q, y + q], fill=(120, 96, 60))
    return im


def scale(d, lo, hi, sweep, major, minor, ink, numerals=None, num_size=0.105, num_r=0.60, micro=0, fmt="{:g}"):
    """Ticks and numbers. `major` = value step between numbered marks, `minor` = divisions inside one, `micro` inside those."""
    a0 = 90.0 + sweep / 2.0
    n = int(round((hi - lo) / major))
    steps = n * minor * max(1, micro)
    f = font(S * num_size, COND)
    for i in range(steps + 1):
        a = a0 - sweep * i / steps
        is_major = i % (minor * max(1, micro)) == 0
        is_minor = i % max(1, micro) == 0
        r1 = 0.93 * C
        r0 = (0.77 if is_major else 0.84 if is_minor else 0.885) * C
        d.line([polar(r0, a), polar(r1, a)], fill=ink, width=int(S * (0.017 if is_major else 0.009 if is_minor else 0.005)))
        if is_major:
            val = lo + (hi - lo) * i / steps
            label = numerals[i // (minor * max(1, micro))] if numerals else fmt.format(val)
            if label:
                text_at(d, num_r * C, a, label, f, ink)
    arc(d, 0.935 * C, a0, a0 - sweep, ink, S * 0.006)
    return a0


def zone(d, lo, hi, sweep, v0, v1, colour, r=0.965, w=0.028):
    a0 = 90.0 + sweep / 2.0
    arc(d, r * C, a0 - sweep * (v0 - lo) / (hi - lo), a0 - sweep * (v1 - lo) / (hi - lo), colour, S * w)


def finish(im, name, light):
    d = ImageDraw.Draw(im)
    d.ellipse([C - S * 0.055, C - S * 0.055, C + S * 0.055, C + S * 0.055], fill=(16, 16, 17))     # under the pointer hub
    # shadow of the bezel on the rim of the disc
    rim = Image.new("L", (S, S), 0)
    ImageDraw.Draw(rim).ellipse([S * 0.02, S * 0.02, S * 0.98, S * 0.98], outline=255, width=int(S * 0.05))
    im = Image.composite(Image.new("RGB", (S, S), (0, 0, 0)), im, rim.filter(ImageFilter.GaussianBlur(S * 0.018)).point(lambda p: int(p * 0.6)))
    im = im.resize((SIZE, SIZE), Image.LANCZOS)
    im.save(os.path.join(OUT, f"dial_{name}.png"))
    print("  dial_" + name)


def speed():
    im = face(False)
    d = ImageDraw.Draw(im)
    scale(d, 0, 120, 270, 20, 2, WHITE, micro=5, num_size=0.10)
    centred(d, C - S * 0.20, "km/h", font(S * 0.055, REG), (200, 200, 192))
    # odometer: five white-on-black drums and a red tenths drum, behind a window
    w, h, n = S * 0.044, S * 0.066, 6
    x0, y0 = C - w * n / 2, C + S * 0.085
    d.rectangle([x0 - S * 0.012, y0 - S * 0.012, x0 + w * n + S * 0.012, y0 + h + S * 0.012], fill=(40, 40, 42))
    f = font(S * 0.05, COND)
    for i, ch in enumerate("048317"):
        last = i == n - 1
        d.rectangle([x0 + w * i + SS, y0, x0 + w * (i + 1) - SS, y0 + h], fill=(214, 210, 196) if last else (8, 8, 9))
        box = d.textbbox((0, 0), ch, font=f)
        d.text((x0 + w * (i + 0.5) - (box[0] + box[2]) / 2, y0 + h / 2 - (box[1] + box[3]) / 2), ch, font=f, fill=RED if last else WHITE)
    centred(d, C + S * 0.24, "FORILLA", font(S * 0.034, BOLD), (150, 150, 144))
    finish(im, "speed", False)


def tacho():
    im = face(False)
    d = ImageDraw.Draw(im)
    zone(d, 0, 30, 270, 12, 19, GREEN)           # where the engine pulls best
    zone(d, 0, 30, 270, 22, 26, AMBER)
    zone(d, 0, 30, 270, 26, 30, RED)
    scale(d, 0, 30, 270, 5, 5, WHITE, num_size=0.11)
    centred(d, C - S * 0.20, "x100", font(S * 0.05, REG), (200, 200, 192))
    centred(d, C + S * 0.22, "min⁻¹", font(S * 0.06, REG), (200, 200, 192))
    finish(im, "tacho", False)


def small(name, light, lo, hi, major, minor, title, unit, zones=(), numerals=None, fmt="{:g}"):
    im = face(light)
    d = ImageDraw.Draw(im)
    ink = (22, 22, 22) if light else WHITE
    for v0, v1, col in zones:
        zone(d, lo, hi, 180, v0, v1, col, w=0.04)
    scale(d, lo, hi, 180, major, minor, ink, numerals=numerals, num_size=0.135, num_r=0.56, fmt=fmt)
    soft = (60, 56, 48) if light else (196, 196, 188)
    centred(d, C + S * 0.20, title, font(S * 0.085, BOLD), soft)
    if unit:
        centred(d, C + S * 0.315, unit, font(S * 0.06, REG), soft)
    finish(im, name, light)


def plates():
    # shift pattern
    P = 512
    im = Image.new("RGB", (P, P), (14, 14, 15))
    d = ImageDraw.Draw(im)
    w = (230, 230, 222)
    xs, yt, yb, ym = (P * 0.24, P * 0.5, P * 0.76), P * 0.27, P * 0.73, P * 0.5
    d.line([(xs[0], ym), (xs[2], ym)], fill=w, width=P // 42)
    f = ImageFont.truetype(BOLD, P // 7)
    for x, top, bot in zip(xs, ("R", "2", "4"), ("1", "3", "5")):
        d.line([(x, yt), (x, yb)], fill=w, width=P // 42)
        for t, y in ((top, yt - P * 0.14), (bot, yb + P * 0.02)):
            box = d.textbbox((0, 0), t, font=f)
            d.text((x - (box[0] + box[2]) / 2, y), t, font=f, fill=w)
    d.rectangle([P * 0.03, P * 0.03, P * 0.97, P * 0.97], outline=w, width=P // 90)
    im.save(os.path.join(OUT, "plate_gears.png"))
    # instruction plate: stamped aluminium, lines of small print (not meant to be read)
    im = Image.new("RGB", (P, P), (196, 192, 176))
    d = ImageDraw.Draw(im)
    f = ImageFont.truetype(BOLD, P // 26)
    for k in range(13):
        y = P * (0.09 + 0.066 * k)
        x = P * 0.07
        while x < P * 0.90:
            L = random.uniform(0.03, 0.12) * P
            d.rectangle([x, y, min(x + L, P * 0.93), y + P * 0.02], fill=(34, 34, 34))
            x += L + P * 0.022
    d.rectangle([P * 0.025, P * 0.025, P * 0.975, P * 0.975], outline=(34, 34, 34), width=P // 110)
    for cx, cy in ((0.06, 0.06), (0.94, 0.06), (0.06, 0.94), (0.94, 0.94)):
        d.ellipse([P * cx - 7, P * cy - 7, P * cx + 7, P * cy + 7], fill=(90, 90, 86))
    im.save(os.path.join(OUT, "plate_label.png"))
    print("  plate_gears, plate_label")


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    speed()
    tacho()
    small("fuel", True, 0, 1, 0.5, 4, "FUEL", "", zones=((0, 0.125, RED),), numerals=("0", "½", "1"))
    small("coolant", True, 40, 120, 40, 4, "TEMP", "°C", zones=((80, 100, GREEN), (105, 120, RED)))
    small("oil", False, 0, 10, 5, 5, "OIL", "kgf/cm²", zones=((0, 1, RED), (4, 6, GREEN)))
    small("volt", False, 16, 32, 8, 4, "V", "", zones=((16, 22, RED), (24, 29, GREEN), (30, 32, RED)))
    small("air_front", True, 0, 10, 5, 5, "AIR  I", "kgf/cm²", zones=((0, 4.5, RED), (6.5, 8, GREEN)))
    small("air_rear", True, 0, 10, 5, 5, "AIR  II", "kgf/cm²", zones=((0, 4.5, RED), (6.5, 8, GREEN)))
    plates()
    print("->", os.path.abspath(OUT))
