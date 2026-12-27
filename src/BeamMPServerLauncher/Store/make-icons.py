"""Draws the Store icons (same design as Assets/AppIcon-256.png) at each size Windows asks for. Needs Pillow."""
import os
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = Image.open(os.path.join(HERE, "..", "Assets", "AppIcon-256.png")).convert("RGBA")
TOP, BOTTOM = SRC.getpixel((20, 20))[:3], SRC.getpixel((235, 235))[:3]
WHITE = SRC.getpixel((100, 90))
MASTER = 2048


def master():
    k = MASTER / 256
    small = Image.new("RGB", (256, 256))
    small.putdata([tuple(round(a + (b - a) * min(max((x + y - 40) / 430, 0), 1)) for a, b in zip(TOP, BOTTOM))
                   for y in range(256) for x in range(256)])
    img = small.resize((MASTER, MASTER), Image.BICUBIC).convert("RGBA")
    mask = Image.new("L", img.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, MASTER - 1, MASTER - 1), 60 * k, fill=255)
    d = ImageDraw.Draw(img)
    for box in ((47, 72, 149, 113), (47, 144, 149, 185)):
        d.rectangle([v * k for v in box], fill=WHITE)
    d.polygon([(164 * k, 72 * k), (221 * k, 128.5 * k), (164 * k, 185 * k)], fill=WHITE)
    img.putalpha(mask)
    return img


ICON = master()


def save(name, width, height=None, fill=1.0):
    height = height or width
    size = round(min(width, height) * fill)
    out = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    out.paste(ICON.resize((size, size), Image.LANCZOS), ((width - size) // 2, (height - size) // 2))
    out.save(os.path.join(HERE, "Images", name + ".png"), optimize=True)


for scale in (100, 125, 150, 200, 400):
    f = scale / 100
    save(f"StoreLogo.scale-{scale}", round(50 * f))
    save(f"Square44x44Logo.scale-{scale}", round(44 * f))
    save(f"Square150x150Logo.scale-{scale}", round(150 * f), fill=0.6)
for size in (16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256):
    for form in ("", "_altform-unplated", "_altform-lightunplated"):
        save(f"Square44x44Logo.targetsize-{size}{form}", size)


# ---- Images uploaded by hand to the Store listing (docs/store/logos)
from PIL import ImageFont  # noqa: E402

LOGOS = os.path.join(HERE, "..", "..", "..", "docs", "store", "logos")
os.makedirs(LOGOS, exist_ok=True)


def art(name, width, height, glyph, glyph_y, lines=(), text_y=0):
    """Full-bleed artwork: the icon's gradient and white symbol, with optional centred text."""
    small = Image.new("RGB", (256, 256))
    small.putdata([tuple(round(a + (b - a) * (x + y) / 510) for a, b in zip(TOP, BOTTOM))
                   for y in range(256) for x in range(256)])
    img = small.resize((width, height), Image.BICUBIC)
    d = ImageDraw.Draw(img)
    k = glyph / 174  # the symbol is 174 x 113 units in the 256-unit icon
    left, top = (width - glyph) / 2 - 47 * k, glyph_y - 72 * k
    for x0, y0, x1, y1 in ((47, 72, 149, 113), (47, 144, 149, 185)):
        d.rectangle((left + x0 * k, top + y0 * k, left + x1 * k, top + y1 * k), fill=WHITE[:3])
    d.polygon([(left + x * k, top + y * k) for x, y in ((164, 72), (221, 128.5), (164, 185))], fill=WHITE[:3])
    y = text_y
    for text, size, font in lines:
        f = ImageFont.truetype(os.path.join(os.environ["WINDIR"], "Fonts", font), size)
        d.text((width / 2, y), text, font=f, fill=WHITE[:3], anchor="ma")
        y += round(size * 1.2)
    img.save(os.path.join(LOGOS, name + ".png"), optimize=True)


art("poster-1440x2160", 1440, 2160, 860, 480, (
    # Equal sizes, so "BeamMP" doesn't stand out and make this look like an official product.
    ("Unofficial", 160, "seguisb.ttf"), ("BeamMP", 160, "seguisb.ttf"), ("Server Launcher", 160, "seguisb.ttf")), 1240)
art("box-2160x2160", 2160, 2160, 1300, (2160 - 1300 * 113 / 174) / 2)
for size in (300, 150, 71):
    ICON.resize((size, size), Image.LANCZOS).save(os.path.join(LOGOS, f"icon-{size}x{size}.png"), optimize=True)
