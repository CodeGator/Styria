"""Draw Styria's icon: a window of three boxes, as the designer lays them out.

Writes src/Styria.App/Assets/styria.png (256 px, the window's icon) and styria.ico (16 to 256 px, for
the program and the installer). Run: python tools/make_icon.py
The drawing is Angland's, in Styria's own colors.
"""
import struct
import sys
from io import BytesIO
from pathlib import Path

from PIL import Image, ImageDraw

BIG = 1024  # drawn large, then scaled down, so that edges are smooth
SIZES = [16, 32, 48, 128, 256]

PALETTES = {
    "violet": ((30, 22, 52), (150, 120, 230), (255, 140, 170)),
    "teal": ((14, 42, 44), (96, 200, 180), (255, 122, 89)),
    "wine": ((44, 24, 30), (214, 132, 120), (240, 200, 90)),
}
CHOSEN = "teal"


def draw(ground, box, accent):
    img = Image.new("RGBA", (BIG, BIG), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rounded_rectangle([48, 48, BIG - 49, BIG - 49], 190, fill=ground + (255,))
    # A header bar, a wide box, and two boxes side by side: a layout.
    d.rounded_rectangle([160, 170, BIG - 161, 289], 40, fill=box + (255,))
    d.rounded_rectangle([160, 350, BIG - 161, 559], 50, fill=box + (255,))
    d.rounded_rectangle([160, 620, 489, 849], 50, fill=box + (255,))
    d.rounded_rectangle([534, 620, BIG - 161, 849], 50, fill=accent + (255,))
    return img


def png(img):
    out = BytesIO()
    img.save(out, "PNG")
    return out.getvalue()


def ico(big):
    pictures = [(s, png(big.resize((s, s), Image.LANCZOS))) for s in SIZES]
    data = struct.pack("<HHH", 0, 1, len(pictures))
    offset = 6 + 16 * len(pictures)
    for size, picture in pictures:
        data += struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(picture), offset)
        offset += len(picture)
    return data + b"".join(p for _, p in pictures)


if __name__ == "__main__":
    if len(sys.argv) > 2 and sys.argv[1] == "--preview":
        sheet = Image.new("RGBA", (256 * len(PALETTES) + 20 * (len(PALETTES) + 1), 296), (255, 255, 255, 255))
        for i, colors in enumerate(PALETTES.values()):
            sheet.paste(draw(*colors).resize((256, 256), Image.LANCZOS), (20 + i * 276, 20))
        sheet.save(sys.argv[2])
        sys.exit()
    assets = Path(__file__).resolve().parent.parent / "src" / "Styria.App" / "Assets"
    big = draw(*PALETTES[CHOSEN])
    (assets / "styria.png").write_bytes(png(big.resize((256, 256), Image.LANCZOS)))
    (assets / "styria.ico").write_bytes(ico(big))
    print("wrote styria.png and styria.ico")
