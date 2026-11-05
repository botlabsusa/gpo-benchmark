#!/usr/bin/env python3
"""Render assets/icon.svg → GpoBenchmark.ico + PNG previews."""
from __future__ import annotations

import io
import struct
from pathlib import Path

import cairosvg
from PIL import Image, ImageDraw
from PIL.IcoImagePlugin import IcoImageFile

ROOT = Path(__file__).resolve().parent
SVG = ROOT / "icon.svg"
ICO = ROOT / "GpoBenchmark.ico"
PREVIEW = ROOT / "icon-preview.png"
PREVIEW_32 = ROOT / "icon-preview-32.png"
PREVIEW_16 = ROOT / "icon-preview-16.png"

SIZES = (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)


def raster_svg(size: int) -> Image.Image:
    raw = cairosvg.svg2png(url=str(SVG), output_width=size * 2, output_height=size * 2)
    im = Image.open(io.BytesIO(raw)).convert("RGBA")
    im = im.resize((size, size), Image.Resampling.LANCZOS)
    return im


def simplify_small(size: int) -> Image.Image:
    """Crisper 16/24: redraw a simplified shield + check on dark tile."""
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    margin = max(1, size // 16)
    radius = max(2, size // 5)
    d.rounded_rectangle(
        [margin, margin, size - 1 - margin, size - 1 - margin],
        radius=radius,
        fill=(15, 20, 25, 255),
        outline=(42, 53, 68, 255),
        width=max(1, size // 16),
    )
    cx, cy = size / 2, size / 2 + size * 0.02
    s = size * 0.32
    shield = [
        (cx, cy - s * 1.1),
        (cx + s * 0.95, cy - s * 0.72),
        (cx + s * 0.95, cy + s * 0.2),
        (cx, cy + s * 1.1),
        (cx - s * 0.95, cy + s * 0.2),
        (cx - s * 0.95, cy - s * 0.72),
    ]
    d.polygon(shield, fill=(26, 35, 50, 255), outline=(59, 130, 246, 255))
    w = max(2, size // 7)
    check = [
        (cx - s * 0.48, cy + s * 0.05),
        (cx - s * 0.08, cy + s * 0.42),
        (cx + s * 0.52, cy - s * 0.38),
    ]
    d.line(check, fill=(22, 163, 74, 255), width=w, joint="curve")
    return im


def raster(size: int) -> Image.Image:
    if size <= 24:
        return simplify_small(size)
    return raster_svg(size)


def write_ico(path: Path, images: dict[int, Image.Image]) -> None:
    """Write a multi-size ICO manually so every size is preserved."""
    # ICONDIR + ICONDIRENTRY*n + image data (PNG-compressed for >= 64, BMP for small — Pillow PNG-in-ICO is fine)
    entries = []
    blobs = []
    offset = 6 + 16 * len(images)
    for size in sorted(images):
        im = images[size].convert("RGBA")
        buf = io.BytesIO()
        # PNG-compressed ICO entries (Vista+)
        im.save(buf, format="PNG")
        data = buf.getvalue()
        # width/height byte: 0 means 256
        w_b = 0 if size >= 256 else size
        h_b = 0 if size >= 256 else size
        entries.append(struct.pack(
            "<BBBBHHII",
            w_b, h_b, 0, 0,
            1, 32,  # planes, bitcount (hint)
            len(data),
            offset,
        ))
        blobs.append(data)
        offset += len(data)

    with open(path, "wb") as f:
        f.write(struct.pack("<HHH", 0, 1, len(images)))  # reserved, type=1 icon, count
        for e in entries:
            f.write(e)
        for b in blobs:
            f.write(b)


def main() -> None:
    images = {s: raster(s) for s in SIZES}
    write_ico(ICO, images)

    preview = raster_svg(512)
    preview.save(PREVIEW, format="PNG")
    images[32].save(PREVIEW_32, format="PNG")
    images[16].save(PREVIEW_16, format="PNG")

    with open(ICO, "rb") as f:
        ico = IcoImageFile(f)
        found = sorted(ico.ico.sizes())
    print("ICO entry sizes:", found)
    missing = [s for s in SIZES if (s, s) not in found]
    if missing:
        raise SystemExit(f"missing sizes: {missing}")
    print("wrote", ICO, f"({ICO.stat().st_size} bytes)")
    print("preview", PREVIEW, PREVIEW_32, PREVIEW_16)


if __name__ == "__main__":
    main()
