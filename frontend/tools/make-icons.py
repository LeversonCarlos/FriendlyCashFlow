"""Draws the application icons (PWA manifest and favicon) from the same shapes as the logo.

Usage: python tools/make-icons.py        (requires Pillow)
"""
from pathlib import Path

from PIL import Image, ImageDraw

PETROL = (11, 82, 102, 255)
YELLOW = (242, 176, 30, 255)
RULE = (255, 255, 255, 140)
OUT = Path(__file__).resolve().parent.parent / "public"
SCALE = 4  # drawn larger and reduced, for smooth edges


def stroke(draw: ImageDraw.ImageDraw, points, width, fill, unit):
    scaled = [(x * unit, y * unit) for x, y in points]
    draw.line(scaled, fill=fill, width=round(width * unit), joint="curve")
    radius = width * unit / 2
    for x, y in (scaled[0], scaled[-1]):
        draw.ellipse((x - radius, y - radius, x + radius, y + radius), fill=fill)


def icon(size: int, maskable: bool = False) -> Image.Image:
    canvas = size * SCALE
    image = Image.new("RGBA", (canvas, canvas), (0, 0, 0, 0))
    draw = ImageDraw.Draw(image)
    if maskable:
        # Maskable icons are cropped by the system: full bleed, artwork inside the safe zone.
        draw.rectangle((0, 0, canvas, canvas), fill=PETROL)
        inset, unit = canvas * 0.18, canvas * 0.64 / 48
    else:
        draw.rounded_rectangle((0, 0, canvas - 1, canvas - 1), radius=canvas * 0.25, fill=PETROL)
        inset, unit = 0, canvas / 48

    layer = Image.new("RGBA", (canvas, canvas), (0, 0, 0, 0))
    pen = ImageDraw.Draw(layer)
    stroke(pen, [(12, 15), (36, 15)], 3, RULE, unit)
    stroke(pen, [(12, 23), (27, 23)], 3, RULE, unit)
    stroke(pen, [(12, 34), (20, 28), (26, 32), (36, 22)], 3.5, YELLOW, unit)
    image.alpha_composite(layer, (round(inset), round(inset)))
    return image.resize((size, size), Image.LANCZOS)


SVG = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 48 48">
  <rect width="48" height="48" rx="12" fill="#0b5266"/>
  <path d="M12 15h24M12 23h15" stroke="#fff" stroke-opacity=".55" stroke-width="3" stroke-linecap="round"/>
  <path d="M12 34l8-6 6 4 10-10" fill="none" stroke="#f2b01e" stroke-width="3.5" stroke-linecap="round" stroke-linejoin="round"/>
</svg>
"""

if __name__ == "__main__":
    icons = OUT / "icons"
    icons.mkdir(parents=True, exist_ok=True)
    icon(192).save(icons / "icon-192.png")
    icon(512).save(icons / "icon-512.png")
    icon(512, maskable=True).save(icons / "icon-maskable-512.png")
    (icons / "icon.svg").write_bytes(SVG.encode("utf-8"))
    icon(64).save(OUT / "favicon.ico", sizes=[(16, 16), (32, 32), (48, 48), (64, 64)])
    print("icons written to", icons)
