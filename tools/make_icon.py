"""Generates the app icon (a white camera on a blue rounded square) as a multi-size .ico.

Uses only the Python standard library: each frame is drawn with supersampling and written
either as a 32-bit DIB (small sizes) or as a PNG (large sizes).

Usage: python make_icon.py <output.ico>
"""

import math
import struct
import sys
import zlib

TOP = (0x56, 0x9E, 0xF8)  # background gradient, top
BOTTOM = (0x2B, 0x53, 0xC9)  # background gradient, bottom
WHITE = (255, 255, 255)

SIZES = (16, 20, 22, 24, 28, 32, 40, 48, 64, 96, 128, 256)


def rounded_box(u, v, cx, cy, hw, hh, r):
    """Signed distance to a rounded rectangle centred at (cx, cy) with half sizes hw/hh."""
    qx = abs(u - cx) - hw + r
    qy = abs(v - cy) - hh + r
    return max(qx, qy, 0) + math.hypot(max(qx, 0), max(qy, 0)) - r


def sample(u, v):
    """Colour at a point of the unit square, or None where the icon is transparent."""
    if rounded_box(u, v, 0.5, 0.5, 0.5, 0.5, 0.22) > 0:
        return None
    background = tuple(round(TOP[k] + (BOTTOM[k] - TOP[k]) * v) for k in range(3))

    on_body = rounded_box(u, v, 0.5, 0.58, 0.285, 0.20, 0.075) <= 0
    on_bump = rounded_box(u, v, 0.5, 0.40, 0.13, 0.08, 0.03) <= 0
    if not (on_body or on_bump):
        return background

    lens = math.hypot(u - 0.5, v - 0.58)
    if lens <= 0.07:
        return WHITE
    if lens <= 0.125:
        return background
    return WHITE


def render(size, samples):
    """Renders one frame; returns rows (top-down) of (r, g, b, a) pixels."""
    step = 1.0 / (size * samples)
    offset = step / 2
    total = samples * samples
    rows = []
    for py in range(size):
        row = []
        for px in range(size):
            r = g = b = a = 0
            for j in range(samples):
                v = offset + (py * samples + j) * step
                for i in range(samples):
                    u = offset + (px * samples + i) * step
                    color = sample(u, v)
                    if color is not None:
                        r += color[0]
                        g += color[1]
                        b += color[2]
                        a += 1
            # Averaging over the covered samples only keeps the edges free of dark fringes.
            row.append((r // a, g // a, b // a, a * 255 // total) if a else (0, 0, 0, 0))
        rows.append(row)
    return rows


def dib_frame(rows):
    size = len(rows)
    mask_row = bytes(((size + 31) // 32) * 4)
    xor = b"".join(
        b"".join(struct.pack("<4B", b, g, r, a) for r, g, b, a in row) for row in reversed(rows)
    )
    header = struct.pack(
        "<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0, len(xor) + len(mask_row) * size, 0, 0, 0, 0
    )
    return header + xor + mask_row * size


def png_frame(rows):
    size = len(rows)
    raw = b"".join(b"\x00" + bytes(channel for pixel in row for channel in pixel) for row in rows)

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    header = struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__.strip())
    frames = []
    for size in SIZES:
        samples = 8 if size <= 40 else 6 if size <= 96 else 3 if size <= 128 else 2
        rows = render(size, samples)
        frames.append((size, dib_frame(rows) if size <= 64 else png_frame(rows)))
        print(f"{size}px frame done", file=sys.stderr)

    offset = 6 + 16 * len(frames)
    entries = b"".join(
        struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(blob), offset + sum(len(f[1]) for f in frames[:i]))
        for i, (size, blob) in enumerate(frames)
    )
    with open(sys.argv[1], "wb") as file:
        file.write(struct.pack("<HHH", 0, 1, len(frames)) + entries + b"".join(blob for _, blob in frames))


if __name__ == "__main__":
    main()
