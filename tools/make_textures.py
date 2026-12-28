#!/usr/bin/env python3
"""Generate ConveyorBelts placeholder textures (stdlib only). Run: python3 -I tools/make_textures.py

Belt and port art is 256x256, authored for a belt heading north (up) and rotated in code:
  Belt/Tail_End, Belt/Tail_Mid   back half of the tile (rows 128..255), 4 frames each
  Belt/Head_End, Belt/Head_Mid   front half of the tile (rows 0..127), 4 frames each
  Port/Output, Port/Input        the arm, 8 frames each: at rest over the centre, out to the top edge, and back
                                 (drawn as the front port; outputs and inputs differ by colour only)
  Port/Tail                      one still frame: the tail port, a plate on the back (bottom) edge
One loop of a belt set moves the slats by one segment; a tile is 6 segments.
Replace any file with real art of the same name and size; nothing else needs to change.
"""
import os, struct, zlib

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Textures", "ConveyorBelts")
CLEAR = (0, 0, 0, 0)
WHITE = (255, 255, 255, 255)

def png(path, n, fn):
    """Write an n x n RGBA image; fn(x, y) -> (r, g, b, a), y = 0 at the top."""
    raw = b"".join(b"\x00" + bytes(v for x in range(n) for v in fn(x, y)) for y in range(n))
    def chunk(t, d):
        c = struct.pack(">I", len(d)) + t + d
        return c + struct.pack(">I", zlib.crc32(t + d) & 0xffffffff)
    data = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", n, n, 8, 6, 0, 0, 0)) \
        + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(data)

def rgb(h, a=255):
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5)) + (a,)

# ---------------------------------------------------------------- belts (256)
B = 256
SEGMENTS = 6
PITCH = B / SEGMENTS
FRAMES = 4
RAIL, RAIL_EDGE = rgb("#2f3237"), rgb("#1d1f22")
SURFACE, SLAT = rgb("#6a6f78"), rgb("#454950")
ROLLER, ROLLER_HI = rgb("#3a3d43"), rgb("#8d929b")
X0, X1 = 28, 227            # belt incl. rails
RAIL_W = 14
END_INSET = 22              # an "end" half stops this far from the tile edge
ROLLER_H = 16

def belt_px(x, y, frame, lo, hi, end_at):
    """lo..hi: rows this half paints. end_at: 'top', 'bottom' or None (mid: runs to the tile edge)."""
    if y < lo or y > hi or x < X0 or x > X1:
        return CLEAR
    top = lo + END_INSET if end_at == "top" else lo
    bot = hi - END_INSET if end_at == "bottom" else hi
    if y < top or y > bot:
        return CLEAR
    if end_at == "top" and y < top + ROLLER_H:
        return ROLLER_HI if top + 5 <= y <= top + 7 else ROLLER
    if end_at == "bottom" and y > bot - ROLLER_H:
        return ROLLER_HI if bot - 7 <= y <= bot - 5 else ROLLER
    if x < X0 + RAIL_W or x > X1 - RAIL_W:
        return RAIL_EDGE if x in (X0, X1) else RAIL
    # slats travel toward the top: the pattern shifts up by PITCH / FRAMES per frame
    phase = (y + frame * PITCH / FRAMES - PITCH / 2) % PITCH
    return SLAT if phase < 7 else SURFACE

BELT_SETS = {
    "Tail_End": (128, 255, "bottom"),
    "Tail_Mid": (128, 255, None),
    "Head_End": (0, 127, "top"),
    "Head_Mid": (0, 127, None),
}

def in_arrow_up(x, y, cx, top, size):
    """Arrow pointing up: head from top to top+size*0.45, shaft below."""
    head = size * 0.45
    if top <= y <= top + head:
        return abs(x - cx) <= (y - top) / head * size * 0.38
    return top + head < y <= top + size and abs(x - cx) <= size * 0.13

def icon_px(x, y):
    if in_arrow_up(x, y, 127.5, 70, 116):
        return WHITE
    p = belt_px(x, y, 0, 0, 127, "top")
    return p if p != CLEAR else belt_px(x, y, 0, 128, 255, "bottom")

# ---------------------------------------------------------------- port (256)
PORT_FRAMES = 8
ARM = rgb("#c9ccd1")
# (plate, plate edge, gripper) per set: outputs orange, inputs and the tail blue
OUTPUT_COLORS = (rgb("#E58A2E"), rgb("#8a4f14"), rgb("#E58A2E"))
INPUT_COLORS = (rgb("#3B8BD9"), rgb("#1d4a7a"), rgb("#3B8BD9"))
REST_Y, OUT_Y = 128, 30

def tip_y(frame):
    half = PORT_FRAMES // 2
    step = (REST_Y - OUT_Y) / half
    return REST_Y - frame * step if frame <= half else OUT_Y + (frame - half) * step

def port_px(x, y, frame, colors):
    PLATE, PLATE_EDGE, GRIP = colors
    # base plate on the top edge
    if 92 <= x <= 163 and 0 <= y <= 18:
        return PLATE_EDGE if x in (92, 163) or y == 18 else PLATE
    t = tip_y(frame)
    # gripper: a hollow square around the tip, so the item under it stays visible
    dx, dy = abs(x - 127.5), abs(y - t)
    if max(dx, dy) <= 22:
        return GRIP if max(dx, dy) >= 16 else CLEAR
    # arm from the plate to the gripper
    if 121 <= x <= 134 and 18 < y < t - 22:
        return ARM
    return CLEAR

def tail_px(x, y):
    """The tail port: a plate on the back (bottom) edge, no arm."""
    plate, edge, _ = INPUT_COLORS
    if 92 <= x <= 163 and 237 <= y <= 255:
        return edge if x in (92, 163) or y == 237 else plate
    return CLEAR

# ---------------------------------------------------------------- underground ports (256)
COVER, COVER_RIM, COVER_SLOT = rgb("#4b4f57"), rgb("#9aa0aa"), rgb("#16181b")

def cover_px(x, y, top_half):
    """A still plate over one half of the tile: the front (top) half for the entrance, the back (bottom) half for
    the exit. A dark slot on the edge facing the open half is where items go under."""
    lo, hi = (0, 127) if top_half else (128, 255)
    if y < lo or y > hi or x < 16 or x > 239:
        return CLEAR
    if x < 22 or x > 233 or y < lo + 6 or y > hi - 6:
        return COVER_RIM
    mouth = (hi - 24 <= y <= hi - 6) if top_half else (lo + 6 <= y <= lo + 24)
    if mouth and 44 <= x <= 211:
        return COVER_SLOT
    return COVER

def under_icon_px(x, y, entrance):
    """Blueprint / frame / ghost / tool icon: the cover with an arrow on it, plus the port's belt half."""
    c = cover_px(x, y, entrance)
    if c != CLEAR:
        return WHITE if c == COVER and in_arrow_up(x, y, 127.5, 22 if entrance else 164, 70) else c
    return belt_px(x, y, 0, 128, 255, "bottom") if entrance else belt_px(x, y, 0, 0, 127, "top")

# ---------------------------------------------------------------- motors and UI icons (64)
N = 64
DIRS = ["north", "east", "south", "west"]

def in_round_rect(x, y, m=3, r=10):
    lo, hi = m, N - 1 - m
    if x < lo or x > hi or y < lo or y > hi:
        return False
    cx = min(max(x, lo + r), hi - r)
    cy = min(max(y, lo + r), hi - r)
    return (x - cx) ** 2 + (y - cy) ** 2 <= r * r

def rot(x, y, d):
    """Map an output pixel to the source (facing up) pixel for direction d: 0 N, 1 E, 2 S, 3 W."""
    for _ in range(d):
        x, y = y, N - 1 - x
    return x, y

def motor_px(x, y, d, band):
    if not in_round_rect(x, y):
        return CLEAR
    sx, sy = rot(x, y, d)
    if in_arrow_up(sx, sy, 31.5, 8, 36):
        return WHITE
    if 48 <= sy <= 55:
        return band
    return rgb("#8A8F96")

def seg(x, y, x0, y0, x1, y1, w):
    dx, dy = x1 - x0, y1 - y0
    t = max(0, min(1, ((x - x0) * dx + (y - y0) * dy) / (dx * dx + dy * dy)))
    return (x - (x0 + t * dx)) ** 2 + (y - (y0 + t * dy)) ** 2 <= w * w

def in_tri(x, y):
    return 34 <= x <= 52 and 6 <= y <= 24 and (x - 34) + (24 - y) >= 6

ICONS = {
    "SelectLine": lambda x, y: seg(x, y, 10, 32, 54, 32, 3) or any((x - c) ** 2 + (y - 32) ** 2 <= 49 for c in (12, 32, 52)),
    "RotateMotor": lambda x, y: (200 <= (x - 32) ** 2 + (y - 32) ** 2 <= 380 and not (x > 32 and y < 30)) or
                                 (x > 32 and y < 30 and in_tri(x, y)),
    "TabPort": lambda x, y: (seg(x, y, 10, 50, 10, 18, 2.5) or seg(x, y, 10, 18, 26, 18, 2.5) or seg(x, y, 26, 18, 32, 26, 2.5)
                             or seg(x, y, 32, 26, 54, 26, 2.5) or seg(x, y, 54, 26, 54, 50, 2.5) or seg(x, y, 10, 50, 54, 50, 2.5)),
}

def main():
    count = 0
    for name, (lo, hi, end_at) in BELT_SETS.items():
        for f in range(FRAMES):
            png(os.path.join(ROOT, "Belt", name, "%d.png" % f), B, lambda x, y: belt_px(x, y, f, lo, hi, end_at))
            count += 1
    png(os.path.join(ROOT, "Belt", "Icon.png"), B, icon_px)
    for name, colors in (("Output", OUTPUT_COLORS), ("Input", INPUT_COLORS)):
        for f in range(PORT_FRAMES):
            png(os.path.join(ROOT, "Port", name, "%d.png" % f), B, lambda x, y: port_px(x, y, f, colors))
    png(os.path.join(ROOT, "Port", "Tail", "0.png"), B, tail_px)
    png(os.path.join(ROOT, "Underground", "Entrance", "0.png"), B, lambda x, y: cover_px(x, y, True))
    png(os.path.join(ROOT, "Underground", "Exit", "0.png"), B, lambda x, y: cover_px(x, y, False))
    png(os.path.join(ROOT, "Underground", "EntranceIcon.png"), B, lambda x, y: under_icon_px(x, y, True))
    png(os.path.join(ROOT, "Underground", "ExitIcon.png"), B, lambda x, y: under_icon_px(x, y, False))
    count += 4
    count += 2 + 2 * PORT_FRAMES
    for name, band in (("Motor", rgb("#E8C33A")), ("Motor_Fast", rgb("#D9483B")), ("Motor_Express", rgb("#3B7DD9"))):
        for i, dn in enumerate(DIRS):
            png(os.path.join(ROOT, "%s_%s.png" % (name, dn)), N, lambda x, y: motor_px(x, y, i, band))
            count += 1
    for name, fn in ICONS.items():
        png(os.path.join(ROOT, "UI", name + ".png"), N, lambda x, y: WHITE if fn(x, y) else CLEAR)
        count += 1
    print("wrote %d textures under %s" % (count, os.path.normpath(ROOT)))

main()
