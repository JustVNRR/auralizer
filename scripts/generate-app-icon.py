"""Generate original royalty-free Auralizer emblem (PNG + multi-res Windows ICO)."""

from __future__ import annotations

import math
import os
import struct
import zlib


def clamp(v: float, lo: float = 0.0, hi: float = 1.0) -> float:
    return lo if v < lo else (hi if v > hi else v)


def smoothstep(edge0: float, edge1: float, x: float) -> float:
    t = clamp((x - edge0) / (edge1 - edge0))
    return t * t * (3.0 - 2.0 * t)


def lerp(a: float, b: float, t: float) -> float:
    return a + (b - a) * t


def blend_rgb(
    dst: tuple[float, float, float],
    src: tuple[float, float, float],
    alpha: float,
) -> tuple[float, float, float]:
    a = clamp(alpha)
    return (
        lerp(dst[0], src[0], a),
        lerp(dst[1], src[1], a),
        lerp(dst[2], src[2], a),
    )


def sd_rounded_box(px: float, py: float, bx: float, by: float, r: float) -> float:
    qx = abs(px) - bx + r
    qy = abs(py) - by + r
    out_d = math.hypot(max(qx, 0.0), max(qy, 0.0))
    in_d = min(max(qx, qy), 0.0)
    return out_d + in_d - r


def sd_segment(px: float, py: float, ax: float, ay: float, bx: float, by: float) -> float:
    pax = px - ax
    pay = py - ay
    bax = bx - ax
    bay = by - ay
    denom = bax * bax + bay * bay
    h = clamp((pax * bax + pay * bay) / denom) if denom > 1e-9 else 0.0
    return math.hypot(pax - bax * h, pay - bay * h)


def sd_capsule(
    px: float,
    py: float,
    ax: float,
    ay: float,
    bx: float,
    by: float,
    r: float,
) -> float:
    return sd_segment(px, py, ax, ay, bx, by) - r


def sd_arc(
    px: float,
    py: float,
    cx: float,
    cy: float,
    radius: float,
    half_angle: float,
    angle_center: float,
    thickness: float,
) -> float:
    dx = px - cx
    dy = py - cy
    ang = math.atan2(dy, dx)
    diff = (ang - angle_center + math.pi) % (2.0 * math.pi) - math.pi
    if abs(diff) <= half_angle:
        return abs(math.hypot(dx, dy) - radius) - thickness
    a1 = angle_center - half_angle
    a2 = angle_center + half_angle
    d1 = math.hypot(dx - radius * math.cos(a1), dy - radius * math.sin(a1))
    d2 = math.hypot(dx - radius * math.cos(a2), dy - radius * math.sin(a2))
    return min(d1, d2) - thickness


def sample_emblem(nx: float, ny: float) -> tuple[int, int, int, int]:
    """Sample normalized coords nx, ny in [-1, 1] (+y down) and return RGBA bytes."""
    aa = 0.0085
    box_d = sd_rounded_box(nx, ny, 0.90, 0.90, 0.25)
    badge_alpha = 1.0 - smoothstep(-aa, aa, box_d)
    if badge_alpha <= 0.001:
        return (0, 0, 0, 0)

    # Fond bleu nuit profond avec halo radial centré sur l'onde acoustique
    radial = clamp(1.0 - math.hypot(nx, ny + 0.05) / 1.15)
    col = (
        lerp(13.0, 26.0, radial),
        lerp(20.0, 44.0, radial),
        lerp(36.0, 74.0, radial),
    )

    # Liseré subtil cyan sur le contour du badge
    rim_alpha = (1.0 - smoothstep(0.0, 0.032, abs(box_d + 0.022))) * 0.48
    col = blend_rgb(col, (56.0, 189.0, 248.0), rim_alpha)

    # Arc supérieur du casque binaural
    arch_d = sd_arc(nx, ny, 0.0, 0.04, 0.56, math.pi * 0.48, -math.pi * 0.5, 0.044)
    arch_t = clamp((nx + 0.6) / 1.2)
    arch_col = (lerp(56.0, 34.0, arch_t), lerp(189.0, 211.0, arch_t), lerp(248.0, 238.0, arch_t))
    col = blend_rgb(col, arch_col, 1.0 - smoothstep(-aa, aa, arch_d))

    # Écouteurs symétriques gauche / droite
    left_cup_d = sd_capsule(nx, ny, -0.56, 0.04, -0.56, 0.28, 0.095)
    right_cup_d = sd_capsule(nx, ny, 0.56, 0.04, 0.56, 0.28, 0.095)
    cups_d = min(left_cup_d, right_cup_d)
    col = blend_rgb(col, (34.0, 211.0, 238.0), 1.0 - smoothstep(-aa, aa, cups_d))

    # Petits coussinets intérieurs sombres pour la lisibilité
    left_pad_d = sd_capsule(nx, ny, -0.49, 0.06, -0.49, 0.26, 0.036)
    right_pad_d = sd_capsule(nx, ny, 0.49, 0.06, 0.49, 0.26, 0.036)
    pads_d = min(left_pad_d, right_pad_d)
    col = blend_rgb(col, (14.0, 36.0, 62.0), 1.0 - smoothstep(-aa, aa, pads_d))

    # Ondes acoustiques sphériques autour de la source centrale
    w1 = sd_arc(nx, ny, 0.0, 0.14, 0.28, math.pi * 0.36, -math.pi * 0.5, 0.024)
    w2 = sd_arc(nx, ny, 0.0, 0.14, 0.40, math.pi * 0.30, -math.pi * 0.5, 0.020)
    col = blend_rgb(col, (125.0, 211.0, 252.0), (1.0 - smoothstep(-aa, aa, w1)) * 0.90)
    col = blend_rgb(col, (125.0, 211.0, 252.0), (1.0 - smoothstep(-aa, aa, w2)) * 0.65)

    # Chevron stylisé "A" (architecture + acoustique) en blanc pur
    leg_l = sd_capsule(nx, ny, -0.27, 0.44, 0.0, -0.22, 0.046)
    leg_r = sd_capsule(nx, ny, 0.27, 0.44, 0.0, -0.22, 0.046)
    bar_d = sd_capsule(nx, ny, -0.14, 0.20, 0.14, 0.20, 0.034)
    a_d = min(leg_l, leg_r, bar_d)
    col = blend_rgb(col, (248.0, 250.0, 252.0), 1.0 - smoothstep(-aa, aa, a_d))

    # Point source acoustique ambre chaud au cœur du "A"
    src_dist = math.hypot(nx, ny - 0.02)
    halo = clamp(1.0 - src_dist / 0.22) * 0.38
    col = blend_rgb(col, (245.0, 158.0, 11.0), halo)
    dot_d = src_dist - 0.078
    col = blend_rgb(col, (251.0, 191.0, 36.0), 1.0 - smoothstep(-aa, aa, dot_d))

    return (
        int(clamp(round(col[0]), 0.0, 255.0)),
        int(clamp(round(col[1]), 0.0, 255.0)),
        int(clamp(round(col[2]), 0.0, 255.0)),
        int(clamp(round(badge_alpha * 255.0), 0.0, 255.0)),
    )


def render_supersampled(size: int, ss: int = 3) -> bytes:
    """Render RGBA image at size*ss and downsample cleanly."""
    out = bytearray(size * size * 4)
    inv_n = 1.0 / (ss * ss)
    for y in range(size):
        for x in range(size):
            sr = sg = sb = sa = 0.0
            for sy in range(ss):
                ny = ((y + (sy + 0.5) / ss) / size) * 2.0 - 1.0
                for sx in range(ss):
                    nx = ((x + (sx + 0.5) / ss) / size) * 2.0 - 1.0
                    r, g, b, a = sample_emblem(nx, ny)
                    w = a / 255.0
                    sr += r * w
                    sg += g * w
                    sb += b * w
                    sa += a
            idx = (y * size + x) * 4
            avg_a = sa * inv_n
            if avg_a > 0.5:
                inv_w = 255.0 / (avg_a * ss * ss)
                out[idx] = int(clamp(round(sr * inv_w), 0.0, 255.0))
                out[idx + 1] = int(clamp(round(sg * inv_w), 0.0, 255.0))
                out[idx + 2] = int(clamp(round(sb * inv_w), 0.0, 255.0))
                out[idx + 3] = int(clamp(round(avg_a), 0.0, 255.0))
    return bytes(out)


def downsample_rgba(src: bytes, src_size: int, dst_size: int) -> bytes:
    """Box-filter downsample src_size x src_size RGBA to dst_size x dst_size RGBA."""
    if src_size == dst_size:
        return src
    out = bytearray(dst_size * dst_size * 4)
    scale = src_size / dst_size
    for y in range(dst_size):
        y0 = int(y * scale)
        y1 = max(y0 + 1, int((y + 1) * scale))
        for x in range(dst_size):
            x0 = int(x * scale)
            x1 = max(x0 + 1, int((x + 1) * scale))
            sr = sg = sb = sa = count = 0.0
            for yy in range(y0, min(y1, src_size)):
                for xx in range(x0, min(x1, src_size)):
                    idx = (yy * src_size + xx) * 4
                    a = src[idx + 3]
                    w = a / 255.0
                    sr += src[idx] * w
                    sg += src[idx + 1] * w
                    sb += src[idx + 2] * w
                    sa += a
                    count += 1.0
            dst_idx = (y * dst_size + x) * 4
            avg_a = sa / count
            if avg_a > 0.5:
                inv_w = 255.0 / (avg_a * count)
                out[dst_idx] = int(clamp(round(sr * inv_w), 0.0, 255.0))
                out[dst_idx + 1] = int(clamp(round(sg * inv_w), 0.0, 255.0))
                out[dst_idx + 2] = int(clamp(round(sb * inv_w), 0.0, 255.0))
                out[dst_idx + 3] = int(clamp(round(avg_a), 0.0, 255.0))
    return bytes(out)


def png_chunk(chunk_type: bytes, data: bytes) -> bytes:
    crc = zlib.crc32(chunk_type + data) & 0xFFFFFFFF
    return struct.pack(">I", len(data)) + chunk_type + data + struct.pack(">I", crc)


def encode_png(rgba: bytes, width: int, height: int) -> bytes:
    raw = bytearray()
    stride = width * 4
    for y in range(height):
        raw.append(0)
        raw.extend(rgba[y * stride : (y + 1) * stride])
    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    idat = zlib.compress(bytes(raw), level=9)
    return (
        b"\x89PNG\r\n\x1a\n"
        + png_chunk(b"IHDR", ihdr)
        + png_chunk(b"IDAT", idat)
        + png_chunk(b"IEND", b"")
    )


def encode_dib_bmp(rgba: bytes, size: int) -> bytes:
    """Encode 32-bit BGRA bottom-up DIB + 1-bit AND mask for Windows ICO."""
    header = struct.pack(
        "<IIIHHIIIIII",
        40,          # biSize
        size,        # biWidth
        size * 2,    # biHeight (XOR + AND)
        1,           # biPlanes
        32,          # biBitCount
        0,           # biCompression (BI_RGB)
        size * size * 4,
        0,
        0,
        0,
        0,
    )
    xor_buf = bytearray(size * size * 4)
    and_row_stride = ((size + 31) // 32) * 4
    and_buf = bytearray(and_row_stride * size)

    for y in range(size):
        src_y = size - 1 - y
        for x in range(size):
            s_idx = (src_y * size + x) * 4
            d_idx = (y * size + x) * 4
            r, g, b, a = rgba[s_idx], rgba[s_idx + 1], rgba[s_idx + 2], rgba[s_idx + 3]
            xor_buf[d_idx] = b
            xor_buf[d_idx + 1] = g
            xor_buf[d_idx + 2] = r
            xor_buf[d_idx + 3] = a
            if a == 0:
                byte_idx = y * and_row_stride + (x // 8)
                and_buf[byte_idx] |= 1 << (7 - (x % 8))

    return header + bytes(xor_buf) + bytes(and_buf)


def build_ico(base_rgba: bytes, base_size: int) -> bytes:
    sizes = [16, 24, 32, 48, 64, 128, 256]
    entries: list[tuple[int, bytes]] = []
    for sz in sizes:
        sub_rgba = downsample_rgba(base_rgba, base_size, sz)
        payload = encode_png(sub_rgba, sz, sz) if sz >= 128 else encode_dib_bmp(sub_rgba, sz)
        entries.append((sz, payload))

    header = struct.pack("<HHH", 0, 1, len(entries))
    offset = 6 + 16 * len(entries)
    dir_bytes = bytearray()
    blob_bytes = bytearray()

    for sz, payload in entries:
        w_byte = 0 if sz >= 256 else sz
        h_byte = 0 if sz >= 256 else sz
        dir_bytes.extend(
            struct.pack(
                "<BBBBHHII",
                w_byte,
                h_byte,
                0,
                0,
                1,
                32,
                len(payload),
                offset,
            )
        )
        blob_bytes.extend(payload)
        offset += len(payload)

    return header + bytes(dir_bytes) + bytes(blob_bytes)


def main() -> None:
    repo_root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    master_rgba = render_supersampled(256, ss=3)
    png_bytes = encode_png(master_rgba, 256, 256)
    ico_bytes = build_ico(master_rgba, 256)

    png_path = os.path.join(repo_root, "assets", "auralizer-logo.png")
    ico_path = os.path.join(repo_root, "src", "Auralizer.UI", "Assets", "auralizer.ico")
    os.makedirs(os.path.dirname(png_path), exist_ok=True)
    os.makedirs(os.path.dirname(ico_path), exist_ok=True)

    with open(png_path, "wb") as f:
        f.write(png_bytes)
    with open(ico_path, "wb") as f:
        f.write(ico_bytes)

    print(f"Generated {png_path} ({len(png_bytes)} bytes) and {ico_path} ({len(ico_bytes)} bytes).")


if __name__ == "__main__":
    main()
