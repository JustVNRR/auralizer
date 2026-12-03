"""Generate architectural glTF 2.0 (.glb) visual models for Pleyel, BeauxArts, Elmia, and Amphitheater.

Each visual model uses the exact interior acoustic shell surfaces from the corresponding
legacy .glb (excluding outer dummy bounding boxes) enriched with sampled seating rows,
stage woodwork/aprons/risers, balustrades, acoustic baffles/columns, and architectural lighting.
"""

from __future__ import annotations

import json
import math
import os
import struct
from typing import Dict, List, Optional, Sequence, Tuple

Vec3 = Tuple[float, float, float]
Tri = Tuple[Vec3, Vec3, Vec3]


def sub(a: Vec3, b: Vec3) -> Vec3:
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def cross(a: Vec3, b: Vec3) -> Vec3:
    return (
        a[1] * b[2] - a[2] * b[1],
        a[2] * b[0] - a[0] * b[2],
        a[0] * b[1] - a[1] * b[0],
    )


def normalize(v: Vec3) -> Vec3:
    l = math.sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2])
    if l < 1e-9:
        return (0.0, 1.0, 0.0)
    return (v[0] / l, v[1] / l, v[2] / l)


def mat4_mul_point(m: Sequence[float], p: Vec3) -> Vec3:
    # glTF matrices are column-major 4x4
    x, y, z = p
    return (
        m[0] * x + m[4] * y + m[8] * z + m[12],
        m[1] * x + m[5] * y + m[9] * z + m[13],
        m[2] * x + m[6] * y + m[10] * z + m[14],
    )


def quat_to_mat4(q: Sequence[float], t: Sequence[float], s: Sequence[float]) -> List[float]:
    qx, qy, qz, qw = q
    sx, sy, sz = s
    tx, ty, tz = t
    xx, yy, zz = qx * qx, qy * qy, qz * qz
    xy, xz, yz = qx * qy, qx * qz, qy * qz
    wx, wy, wz = qw * qx, qw * qy, qw * qz
    return [
        (1 - 2 * (yy + zz)) * sx, (2 * (xy + wz)) * sx, (2 * (xz - wy)) * sx, 0.0,
        (2 * (xy - wz)) * sy, (1 - 2 * (xx + zz)) * sy, (2 * (yz + wx)) * sy, 0.0,
        (2 * (xz + wy)) * sz, (2 * (yz - wx)) * sz, (1 - 2 * (xx + yy)) * sz, 0.0,
        tx, ty, tz, 1.0,
    ]


def load_legacy_glb_surfaces(path: str) -> List[Tuple[str, str, int, List[Tri]]]:
    with open(path, "rb") as f:
        data = f.read()
    clen, _ = struct.unpack_from("<II", data, 12)
    gltf = json.loads(data[20:20 + clen].decode("utf-8"))
    b_off = 20 + clen
    blen, _ = struct.unpack_from("<II", data, b_off)
    bin_data = data[b_off + 8:b_off + 8 + blen]

    def read_accessor_vec3(acc_idx: int) -> List[Vec3]:
        acc = gltf["accessors"][acc_idx]
        bv = gltf["bufferViews"][acc["bufferView"]]
        stride = bv.get("byteStride") or 12
        off = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
        return [struct.unpack_from("<fff", bin_data, off + i * stride) for i in range(acc["count"])]

    def read_accessor_indices(acc_idx: int) -> List[int]:
        acc = gltf["accessors"][acc_idx]
        bv = gltf["bufferViews"][acc["bufferView"]]
        off = bv.get("byteOffset", 0) + acc.get("byteOffset", 0)
        ctype = acc["componentType"]
        cnt = acc["count"]
        if ctype == 5125:
            return list(struct.unpack_from(f"<{cnt}I", bin_data, off))
        if ctype == 5123:
            return list(struct.unpack_from(f"<{cnt}H", bin_data, off))
        if ctype == 5121:
            return list(struct.unpack_from(f"<{cnt}B", bin_data, off))
        raise ValueError(f"Unsupported index componentType {ctype}")

    surfaces: List[Tuple[str, str, int, List[Tri]]] = []
    for node in gltf.get("nodes", []):
        if "mesh" not in node:
            continue
        ex = node.get("extras", {})
        asgn = str(ex.get("assignation", "(null)"))
        mat_id = int(ex.get("material_id", -1) or -1)
        if "matrix" in node:
            xf = node["matrix"]
        else:
            xf = quat_to_mat4(
                node.get("rotation", [0.0, 0.0, 0.0, 1.0]),
                node.get("translation", [0.0, 0.0, 0.0]),
                node.get("scale", [1.0, 1.0, 1.0]),
            )

        mesh = gltf["meshes"][node["mesh"]]
        tris: List[Tri] = []
        for prim in mesh["primitives"]:
            raw_pts = read_accessor_vec3(prim["attributes"]["POSITION"])
            pts = [mat4_mul_point(xf, p) for p in raw_pts]
            if "indices" in prim:
                idxs = read_accessor_indices(prim["indices"])
            else:
                idxs = list(range(len(pts)))
            for i in range(0, len(idxs) - 2, 3):
                p0, p1, p2 = pts[idxs[i]], pts[idxs[i + 1]], pts[idxs[i + 2]]
                tris.append((p0, p1, p2))
        if tris:
            surfaces.append((node.get("name", "surface"), asgn, mat_id, tris))
    return surfaces


def sample_floor_y(
    tris: Sequence[Tri],
    x: float,
    z: float,
    y_min: float = -10.0,
    y_max: float = 30.0,
) -> Optional[float]:
    best_y: Optional[float] = None
    for p0, p1, p2 in tris:
        tri_max_y = max(p0[1], p1[1], p2[1])
        tri_min_y = min(p0[1], p1[1], p2[1])
        if tri_max_y < y_min or tri_min_y > y_max:
            continue
        e1 = sub(p1, p0)
        e2 = sub(p2, p0)
        c = cross(e1, e2)
        lsq = c[0] * c[0] + c[1] * c[1] + c[2] * c[2]
        if lsq < 1e-10:
            continue
        if abs(c[1]) / math.sqrt(lsq) <= 0.35:
            continue

        ax, az = p0[0], p0[2]
        bx, bz = p1[0], p1[2]
        cx, cz = p2[0], p2[2]
        v0x, v0z = bx - ax, bz - az
        v1x, v1z = cx - ax, cz - az
        v2x, v2z = x - ax, z - az
        denom = v0x * v1z - v1x * v0z
        if abs(denom) <= 1e-8:
            continue
        inv = 1.0 / denom
        u = (v2x * v1z - v1x * v2z) * inv
        v = (v0x * v2z - v2x * v0z) * inv
        w = 1.0 - u - v
        if u >= -1e-4 and v >= -1e-4 and w >= -1e-4:
            y = w * p0[1] + u * p1[1] + v * p2[1]
            if y_min <= y <= y_max and (best_y is None or y > best_y):
                best_y = y
    return best_y


def ray_tri_hit(origin: Vec3, direction: Vec3, tri: Tri) -> Optional[float]:
    p0, p1, p2 = tri
    e1 = sub(p1, p0)
    e2 = sub(p2, p0)
    px = direction[1] * e2[2] - direction[2] * e2[1]
    py = direction[2] * e2[0] - direction[0] * e2[2]
    pz = direction[0] * e2[1] - direction[1] * e2[0]
    det = e1[0] * px + e1[1] * py + e1[2] * pz
    if abs(det) < 1e-8:
        return None
    inv_det = 1.0 / det
    tx = origin[0] - p0[0]
    ty = origin[1] - p0[1]
    tz = origin[2] - p0[2]
    u = (tx * px + ty * py + tz * pz) * inv_det
    if u < 0.0 or u > 1.0:
        return None
    qx = ty * e1[2] - tz * e1[1]
    qy = tz * e1[0] - tx * e1[2]
    qz = tx * e1[1] - ty * e1[0]
    v = (direction[0] * qx + direction[1] * qy + direction[2] * qz) * inv_det
    if v < 0.0 or u + v > 1.0:
        return None
    t = (e2[0] * qx + e2[1] * qy + e2[2] * qz) * inv_det
    return t if t > 1e-4 else None


def nearest_ray_hit(tris: Sequence[Tri], origin: Vec3, direction: Vec3, max_dist: float = 120.0) -> Optional[float]:
    best: Optional[float] = None
    for tri in tris:
        t = ray_tri_hit(origin, direction, tri)
        if t is not None and t <= max_dist and (best is None or t < best):
            best = t
    return best


def filter_wall_tris(tris: Sequence[Tri]) -> List[Tri]:
    walls: List[Tri] = []
    for p0, p1, p2 in tris:
        c = cross(sub(p1, p0), sub(p2, p0))
        lsq = c[0] * c[0] + c[1] * c[1] + c[2] * c[2]
        if lsq < 1e-10:
            continue
        if abs(c[1]) / math.sqrt(lsq) < 0.65:
            walls.append((p0, p1, p2))
    return walls


def is_seat_inside_hall(
    all_shell_tris: Sequence[Tri],
    wall_tris: Sequence[Tri],
    x: float,
    y: float,
    z: float,
    axis: str,
    wall_margin: float = 0.50,
) -> bool:
    # 1. Headroom & enclosed under ceiling/roof (avoids outside balconies and low soffits)
    up_hit = nearest_ray_hit(all_shell_tris, (x, y + 0.15, z), (0.0, 1.0, 0.0), 40.0)
    if up_hit is None or up_hit < 1.90:
        return False

    if axis == "X":
        # Must have unobstructed view toward hall centerline (Z = 0) at seated head height
        dist_center = abs(z)
        if dist_center > 0.25:
            to_center = (0.0, 0.0, -1.0 if z > 0.0 else 1.0)
            inward_hit = nearest_ray_hit(wall_tris, (x, y + 1.25, z), to_center, dist_center)
            if inward_hit is not None and inward_hit < dist_center - 0.10:
                return False

        # Must sit inside an enclosing outer wall with safe wall_margin clearance
        outward_dir = (0.0, 0.0, 1.0 if z >= 0.0 else -1.0)
        outward_hit = nearest_ray_hit(wall_tris, (x, y + 0.75, z), outward_dir, 40.0)
        if outward_hit is None or outward_hit < wall_margin:
            return False

        # Front/back clearance along X
        hx_pos = nearest_ray_hit(wall_tris, (x, y + 0.75, z), (1.0, 0.0, 0.0), wall_margin)
        hx_neg = nearest_ray_hit(wall_tris, (x, y + 0.75, z), (-1.0, 0.0, 0.0), wall_margin)
        if hx_pos is not None or hx_neg is not None:
            return False
    else:
        dist_center = abs(x)
        if dist_center > 0.25:
            to_center = (-1.0 if x > 0.0 else 1.0, 0.0, 0.0)
            inward_hit = nearest_ray_hit(wall_tris, (x, y + 1.25, z), to_center, dist_center)
            if inward_hit is not None and inward_hit < dist_center - 0.10:
                return False

        outward_dir = (1.0 if x >= 0.0 else -1.0, 0.0, 0.0)
        outward_hit = nearest_ray_hit(wall_tris, (x, y + 0.75, z), outward_dir, 40.0)
        if outward_hit is None or outward_hit < wall_margin:
            return False

        hz_pos = nearest_ray_hit(wall_tris, (x, y + 0.75, z), (0.0, 0.0, 1.0), wall_margin)
        hz_neg = nearest_ray_hit(wall_tris, (x, y + 0.75, z), (0.0, 0.0, -1.0), wall_margin)
        if hz_pos is not None or hz_neg is not None:
            return False

    return True


class MaterialMeshBuilder:
    def __init__(self, name: str, base_color: Sequence[float], metallic: float = 0.0, roughness: float = 0.7):
        self.name = name
        self.base_color = list(base_color)
        self.metallic = metallic
        self.roughness = roughness
        self.positions: List[float] = []
        self.normals: List[float] = []
        self.indices: List[int] = []

    def add_tri(self, p0: Vec3, p1: Vec3, p2: Vec3) -> None:
        c = cross(sub(p1, p0), sub(p2, p0))
        if c[0] * c[0] + c[1] * c[1] + c[2] * c[2] < 1e-12:
            return
        n = normalize(c)
        base = len(self.positions) // 3
        for p in (p0, p1, p2):
            self.positions.extend(p)
            self.normals.extend(n)
        self.indices.extend((base, base + 1, base + 2))

    def add_tris(self, tris: Sequence[Tri]) -> None:
        for p0, p1, p2 in tris:
            self.add_tri(p0, p1, p2)

    def add_quad(self, p0: Vec3, p1: Vec3, p2: Vec3, p3: Vec3) -> None:
        self.add_tri(p0, p1, p2)
        self.add_tri(p0, p2, p3)

    def add_box(self, x0: float, x1: float, y0: float, y1: float, z0: float, z1: float) -> None:
        if x1 < x0:
            x0, x1 = x1, x0
        if y1 < y0:
            y0, y1 = y1, y0
        if z1 < z0:
            z0, z1 = z1, z0
        if x1 - x0 < 1e-4 or y1 - y0 < 1e-4 or z1 - z0 < 1e-4:
            return
        c000, c100 = (x0, y0, z0), (x1, y0, z0)
        c110, c010 = (x1, y1, z0), (x0, y1, z0)
        c001, c101 = (x0, y0, z1), (x1, y0, z1)
        c111, c011 = (x1, y1, z1), (x0, y1, z1)
        self.add_quad(c011, c111, c110, c010)
        self.add_quad(c000, c100, c101, c001)
        self.add_quad(c101, c100, c110, c111)
        self.add_quad(c000, c001, c011, c010)
        self.add_quad(c001, c101, c111, c011)
        self.add_quad(c100, c000, c010, c110)

    def add_cylinder_y(self, cx: float, cz: float, y0: float, y1: float, r0: float, r1: float, segs: int = 8) -> None:
        if y1 < y0:
            y0, y1 = y1, y0
            r0, r1 = r1, r0
        ring0: List[Vec3] = []
        ring1: List[Vec3] = []
        for i in range(segs):
            a = (2.0 * math.pi * i) / segs
            ca, sa = math.cos(a), math.sin(a)
            ring0.append((cx + r0 * ca, y0, cz + r0 * sa))
            ring1.append((cx + r1 * ca, y1, cz + r1 * sa))
        for i in range(segs):
            j = (i + 1) % segs
            self.add_quad(ring0[i], ring0[j], ring1[j], ring1[i])
        bot_c, top_c = (cx, y0, cz), (cx, y1, cz)
        for i in range(segs):
            j = (i + 1) % segs
            self.add_tri(bot_c, ring0[j], ring0[i])
            self.add_tri(top_c, ring1[i], ring1[j])


class SceneCollector:
    def __init__(self) -> None:
        self.materials: Dict[str, MaterialMeshBuilder] = {}

    def add_mat(self, name: str, color: Sequence[float], metallic: float = 0.0, roughness: float = 0.7) -> MaterialMeshBuilder:
        m = MaterialMeshBuilder(name, color, metallic, roughness)
        self.materials[name] = m
        return m


def add_seat_at(
    cushion_mat: MaterialMeshBuilder,
    frame_mat: MaterialMeshBuilder,
    x: float,
    y: float,
    z: float,
    facing: str,
    seat_width: float = 0.48,
) -> None:
    """Place a single compact seat (3 boxes = 36 tris) facing -X, +X, +Z, or -Z."""
    hw = seat_width * 0.5
    if facing in ("-X", "+X"):
        sgn = 1.0 if facing == "-X" else -1.0
        # cushion spans front..back along X
        cx0 = x - 0.18
        cx1 = x + 0.18
        bx0 = x + sgn * 0.14
        bx1 = x + sgn * 0.23
        cushion_mat.add_box(cx0, cx1, y + 0.34, y + 0.44, z - hw, z + hw)
        cushion_mat.add_box(bx0, bx1, y + 0.40, y + 0.86, z - hw, z + hw)
        frame_mat.add_box(cx0 + 0.03, cx1 - 0.03, y, y + 0.34, z - hw + 0.03, z + hw - 0.03)
    else:
        sgn = 1.0 if facing == "+Z" else -1.0
        cz0 = z - 0.18
        cz1 = z + 0.18
        bz0 = z - sgn * 0.23
        bz1 = z - sgn * 0.14
        cushion_mat.add_box(x - hw, x + hw, y + 0.34, y + 0.44, cz0, cz1)
        cushion_mat.add_box(x - hw, x + hw, y + 0.40, y + 0.86, bz0, bz1)
        frame_mat.add_box(x - hw + 0.03, x + hw - 0.03, y, y + 0.34, cz0 + 0.03, cz1 - 0.03)


def populate_seats_x_hall(
    floor_tris: List[Tri],
    all_shell_tris: Sequence[Tri],
    wall_tris: Sequence[Tri],
    cushion_mat: MaterialMeshBuilder,
    frame_mat: MaterialMeshBuilder,
    x_start: float,
    x_end: float,
    x_step: float,
    z_min: float,
    z_max: float,
    z_step: float,
    y_min: float,
    y_max: float,
    aisle_half_width: float = 0.85,
    wall_margin: float = 0.50,
    max_seats_guard: int = 900,
) -> int:
    placed = 0
    seat_w = min(0.56, z_step * 0.80)
    ramp_probe = 0.24
    lat_probe = (seat_w * 0.5) + 0.20
    x = x_start
    while x <= x_end and placed < max_seats_guard:
        z = z_min
        while z <= z_max and placed < max_seats_guard:
            if abs(z) < aisle_half_width:
                z += z_step
                continue
            y_fl = sample_floor_y(floor_tris, x - ramp_probe, z - lat_probe, y_min, y_max)
            y_fr = sample_floor_y(floor_tris, x - ramp_probe, z + lat_probe, y_min, y_max)
            y_bl = sample_floor_y(floor_tris, x + ramp_probe, z - lat_probe, y_min, y_max)
            y_br = sample_floor_y(floor_tris, x + ramp_probe, z + lat_probe, y_min, y_max)
            if y_fl is not None and y_fr is not None and y_bl is not None and y_br is not None:
                if (
                    abs(y_fl - y_fr) < 0.16
                    and abs(y_bl - y_br) < 0.16
                    and abs(y_bl - y_fl) < 0.55
                    and abs(y_br - y_fr) < 0.55
                ):
                    yc = 0.25 * (y_fl + y_fr + y_bl + y_br)
                    if is_seat_inside_hall(all_shell_tris, wall_tris, x, yc, z, "X", wall_margin=wall_margin):
                        add_seat_at(cushion_mat, frame_mat, x, yc, z, facing="-X", seat_width=seat_w)
                        placed += 1
            z += z_step
        x += x_step
    return placed


def populate_seats_z_hall(
    floor_tris: List[Tri],
    all_shell_tris: Sequence[Tri],
    wall_tris: Sequence[Tri],
    cushion_mat: MaterialMeshBuilder,
    frame_mat: MaterialMeshBuilder,
    z_start: float,
    z_end: float,
    z_step: float,
    x_min: float,
    x_max: float,
    x_step: float,
    y_min: float,
    y_max: float,
    aisle_half_width: float = 0.85,
    wall_margin: float = 0.50,
    max_seats_guard: int = 900,
) -> int:
    placed = 0
    seat_w = min(0.56, x_step * 0.80)
    ramp_probe = 0.24
    lat_probe = (seat_w * 0.5) + 0.20
    z = z_start
    while z >= z_end and placed < max_seats_guard:
        x = x_min
        while x <= x_max and placed < max_seats_guard:
            if abs(x) < aisle_half_width:
                x += x_step
                continue
            y_fl = sample_floor_y(floor_tris, x - lat_probe, z + ramp_probe, y_min, y_max)
            y_fr = sample_floor_y(floor_tris, x + lat_probe, z + ramp_probe, y_min, y_max)
            y_bl = sample_floor_y(floor_tris, x - lat_probe, z - ramp_probe, y_min, y_max)
            y_br = sample_floor_y(floor_tris, x + lat_probe, z - ramp_probe, y_min, y_max)
            if y_fl is not None and y_fr is not None and y_bl is not None and y_br is not None:
                if (
                    abs(y_fl - y_fr) < 0.16
                    and abs(y_bl - y_br) < 0.16
                    and abs(y_bl - y_fl) < 0.55
                    and abs(y_br - y_fr) < 0.55
                ):
                    yc = 0.25 * (y_fl + y_fr + y_bl + y_br)
                    if is_seat_inside_hall(all_shell_tris, wall_tris, x, yc, z, "Z", wall_margin=wall_margin):
                        add_seat_at(cushion_mat, frame_mat, x, yc, z, facing="+Z", seat_width=seat_w)
                        placed += 1
            x += x_step
        z -= z_step
    return placed


def build_pleyel(legacy_dir: str) -> SceneCollector:
    surfaces = load_legacy_glb_surfaces(os.path.join(legacy_dir, "Pleyel.glb"))
    sc = SceneCollector()

    stage_birch = sc.add_mat("stage_birch", (0.80, 0.64, 0.42, 1.0), 0.0, 0.56)
    floor_dark = sc.add_mat("floor_dark", (0.24, 0.17, 0.13, 1.0), 0.0, 0.68)
    champagne = sc.add_mat("acoustic_champagne", (0.84, 0.75, 0.56, 1.0), 0.12, 0.50)
    ceiling = sc.add_mat("ceiling_cream", (0.88, 0.82, 0.70, 1.0), 0.0, 0.75)
    wood_honey = sc.add_mat("wood_honey", (0.70, 0.49, 0.28, 1.0), 0.0, 0.52)
    plaster = sc.add_mat("plaster_artdeco", (0.82, 0.74, 0.60, 1.0), 0.0, 0.72)
    brass = sc.add_mat("artdeco_brass", (0.85, 0.68, 0.27, 1.0), 0.75, 0.30)
    walnut = sc.add_mat("walnut_trim", (0.26, 0.15, 0.09, 1.0), 0.0, 0.60)
    burgundy = sc.add_mat("velvet_burgundy", (0.50, 0.10, 0.17, 1.0), 0.0, 0.86)
    light_warm = sc.add_mat("light_warm", (0.95, 0.88, 0.68, 1.0), 0.0, 0.20)

    parterre_tris: List[Tri] = []
    balcony0_tris: List[Tri] = []
    balcony1_tris: List[Tri] = []
    all_shell_tris: List[Tri] = []

    for _, asgn, mid, tris in surfaces:
        if mid == 34:
            continue
        all_shell_tris.extend(tris)
        if asgn == "Ground" and mid == 19:
            stage_birch.add_tris(tris)
        elif mid == 23:
            floor_dark.add_tris(tris)
            if asgn == "Ground":
                parterre_tris.extend(tris)
            elif asgn == "Level0":
                balcony0_tris.extend(tris)
            elif asgn == "Level1":
                balcony1_tris.extend(tris)
        elif mid == 22:
            champagne.add_tris(tris)
        elif asgn == "Roof" and mid in (29, 30, 31):
            ceiling.add_tris(tris)
        elif asgn == "Wall" and mid in (20, 21):
            wood_honey.add_tris(tris)
        else:
            plaster.add_tris(tris)

    # Molded stage apron at X~17.6 (flush under 1.91 m so front deck stays clean at 1.91 m)
    walnut.add_box(17.48, 17.65, 0.95, 1.84, -8.8, 8.8)
    brass.add_box(17.50, 17.68, 1.84, 1.90, -8.8, 8.8)

    # Rear orchestra risers (X=4.2..9.0, leaving X=9.5..17.6 flush at 1.91)
    for i, (rx0, rx1, ry) in enumerate([(7.4, 9.0, 2.18), (5.8, 7.4, 2.46), (4.2, 5.8, 2.75)]):
        stage_birch.add_box(rx0, rx1, 1.90, ry, -6.2, 6.2)
        brass.add_box(rx1 - 0.03, rx1, ry - 0.04, ry, -6.2, 6.2)

    # Art Déco fluted wooden & brass organ/acoustic ribs on rear stage wall X=0.05..0.38
    for rz in [k * 1.45 for k in range(-6, 7)]:
        walnut.add_box(0.02, 0.28, 1.91, 15.8, rz - 0.22, rz + 0.22)
        brass.add_box(0.28, 0.34, 2.20, 15.5, rz - 0.06, rz + 0.06)

    # Balcony parapets along Level0 (X~38.5, Y=6.67..7.70) and Level1 (X~41.8, Y=13.10..14.10)
    plaster.add_box(38.45, 38.68, 6.60, 7.55, -15.2, 15.2)
    brass.add_box(38.42, 38.72, 7.55, 7.66, -15.2, 15.2)
    plaster.add_box(41.70, 41.94, 13.05, 13.95, -14.8, 14.8)
    brass.add_box(41.66, 41.98, 13.95, 14.06, -14.8, 14.8)

    # Warm Art Déco wall sconces & ceiling light strips
    for lx in (21.0, 27.0, 33.0, 39.0):
        light_warm.add_box(lx - 1.6, lx + 1.6, 19.2, 19.35, -3.5, -2.9)
        light_warm.add_box(lx - 1.6, lx + 1.6, 19.2, 19.35, 2.9, 3.5)

    # Central crimson carpet aisle on parterre (Z=[-0.8, 0.8], Y~0.95)
    burgundy.add_box(18.5, 44.5, 0.96, 0.98, -0.78, 0.78)

    wall_tris = filter_wall_tris(all_shell_tris)
    # Sample seats on Parterre, Level0, and Level1 (staying inside walls and skipping central aisle)
    c0 = populate_seats_x_hall(parterre_tris, all_shell_tris, wall_tris, burgundy, walnut, 19.2, 50.5, 1.42, -15.5, 15.5, 0.98, 0.8, 4.2, aisle_half_width=0.90)
    c1 = populate_seats_x_hall(balcony0_tris, all_shell_tris, wall_tris, burgundy, walnut, 39.4, 51.4, 1.40, -14.8, 14.8, 1.02, 6.4, 10.6, aisle_half_width=0.90)
    c2 = populate_seats_x_hall(balcony1_tris, all_shell_tris, wall_tris, burgundy, walnut, 42.6, 51.4, 1.40, -14.2, 14.2, 1.02, 12.8, 19.2, aisle_half_width=0.90)
    print(f"  Pleyel seats: parterre={c0}, level0={c1}, level1={c2}")

    return sc


def build_beaux_arts(legacy_dir: str) -> SceneCollector:
    surfaces = load_legacy_glb_surfaces(os.path.join(legacy_dir, "BeauxArts.glb"))
    sc = SceneCollector()

    stage_oak = sc.add_mat("stage_oak", (0.77, 0.58, 0.35, 1.0), 0.0, 0.56)
    floor_parterre = sc.add_mat("floor_parterre", (0.34, 0.22, 0.15, 1.0), 0.0, 0.65)
    skylight = sc.add_mat("skylight_glow", (0.95, 0.91, 0.78, 1.0), 0.0, 0.22)
    horta_ceiling = sc.add_mat("horta_ceiling", (0.90, 0.86, 0.78, 1.0), 0.0, 0.70)
    travertine = sc.add_mat("travertine_ivory", (0.91, 0.87, 0.79, 1.0), 0.0, 0.52)
    plaster = sc.add_mat("horta_plaster", (0.86, 0.80, 0.69, 1.0), 0.0, 0.72)
    bronze = sc.add_mat("bronze_gold", (0.78, 0.58, 0.22, 1.0), 0.72, 0.34)
    walnut = sc.add_mat("walnut_dark", (0.28, 0.16, 0.10, 1.0), 0.0, 0.60)
    crimson = sc.add_mat("velvet_terracotta", (0.64, 0.18, 0.16, 1.0), 0.0, 0.84)
    pipes = sc.add_mat("organ_pipes", (0.83, 0.77, 0.62, 1.0), 0.82, 0.28)

    parterre_tris: List[Tri] = []
    level0_tris: List[Tri] = []
    level1_tris: List[Tri] = []
    all_shell_tris: List[Tri] = []

    for _, asgn, mid, tris in surfaces:
        if mid == 34:
            continue
        all_shell_tris.extend(tris)
        if mid in (54, 55):
            stage_oak.add_tris(tris)
        elif mid in (58, 59):
            floor_parterre.add_tris(tris)
            if asgn == "Ground":
                parterre_tris.extend(tris)
            elif asgn == "Level0":
                level0_tris.extend(tris)
            elif asgn == "Level1":
                level1_tris.extend(tris)
        elif asgn == "Roof" and mid == 10:
            skylight.add_tris(tris)
        elif asgn == "Roof":
            horta_ceiling.add_tris(tris)
        elif mid == 60:
            travertine.add_tris(tris)
        else:
            plaster.add_tris(tris)

    # Molded stage front apron (X=15.20..15.32, kept <= 0.94m so front stage Y=0.95 stays pure)
    walnut.add_box(15.16, 15.32, 0.0, 0.88, -12.0, 12.0)
    bronze.add_box(15.18, 15.36, 0.88, 0.945, -12.0, 12.0)

    # Backstage acoustic screen & organ pipes at X=0.05..0.55
    walnut.add_box(0.05, 0.45, 2.39, 9.20, -7.8, 7.8)
    bronze.add_box(0.35, 0.58, 9.05, 9.35, -7.9, 7.9)
    for k in range(19):
        pz = -6.8 + k * (13.6 / 18.0)
        h = 5.4 - 1.4 * abs(pz) / 7.0
        pipes.add_cylinder_y(0.62, pz, 3.4, 3.4 + h, 0.10, 0.09, segs=8)

    # Horta skylight perimeter frame around Roof mat=10 (X=23.5..27.5, Z=-2..2, Y=16.19)
    bronze.add_box(23.35, 27.65, 15.92, 16.19, -2.15, -1.95)
    bronze.add_box(23.35, 27.65, 15.92, 16.19, 1.95, 2.15)
    bronze.add_box(23.35, 23.55, 15.92, 16.19, -2.15, 2.15)
    bronze.add_box(27.45, 27.65, 15.92, 16.19, -2.15, 2.15)
    bronze.add_box(25.45, 25.55, 16.05, 16.19, -2.0, 2.0)
    bronze.add_box(23.5, 27.5, 16.05, 16.19, -0.05, 0.05)

    # Classical gallery columns supporting side Level0 balconies (X=16..37, Z=+-10.1)
    for cx in (16.5, 20.5, 24.5, 28.5, 32.5, 36.5):
        for cz in (-10.1, 10.1):
            travertine.add_box(cx - 0.24, cx + 0.24, 0.0, 0.45, cz - 0.24, cz + 0.24)
            travertine.add_cylinder_y(cx, cz, 0.45, 3.12, 0.17, 0.15, segs=8)
            bronze.add_box(cx - 0.24, cx + 0.24, 3.12, 3.34, cz - 0.24, cz + 0.24)

    # Balcony balustrades along Level0 side openings (Z=+-10.0) & Level1
    travertine.add_box(15.7, 31.4, 3.34, 4.12, -10.15, -9.98)
    bronze.add_box(15.7, 31.4, 4.12, 4.22, -10.18, -9.95)
    travertine.add_box(15.7, 31.4, 3.34, 4.12, 9.98, 10.15)
    bronze.add_box(15.7, 31.4, 4.12, 4.22, 9.95, 10.18)

    # Central crimson runner (Z=[-0.8, 0.8])
    crimson.add_box(15.8, 37.0, 0.01, 0.025, -0.78, 0.78)

    wall_tris = filter_wall_tris(all_shell_tris)
    # Seats sampled strictly inside walls and balconies with edge & headroom containment
    c0 = populate_seats_x_hall(parterre_tris, all_shell_tris, wall_tris, crimson, walnut, 16.5, 42.8, 1.65, -15.5, 15.5, 1.08, -0.2, 4.5, aisle_half_width=0.90, wall_margin=0.55)
    c1 = populate_seats_x_hall(level0_tris, all_shell_tris, wall_tris, crimson, walnut, 8.0, 46.5, 1.75, -16.0, 16.0, 1.15, 3.1, 6.0, aisle_half_width=0.90, wall_margin=0.60)
    c2 = populate_seats_x_hall(level1_tris, all_shell_tris, wall_tris, crimson, walnut, 21.0, 50.0, 1.70, -16.0, 16.0, 1.12, 8.5, 11.2, aisle_half_width=0.90, wall_margin=0.60)
    print(f"  BeauxArts seats: parterre={c0}, level0={c1}, level1={c2}")

    return sc


def build_elmia(legacy_dir: str) -> SceneCollector:
    surfaces = load_legacy_glb_surfaces(os.path.join(legacy_dir, "Elmia.glb"))
    sc = SceneCollector()

    stage_maple = sc.add_mat("nordic_maple", (0.83, 0.69, 0.47, 1.0), 0.0, 0.54)
    slate = sc.add_mat("nordic_slate", (0.24, 0.27, 0.32, 1.0), 0.0, 0.74)
    canopy = sc.add_mat("birch_canopy", (0.80, 0.63, 0.39, 1.0), 0.0, 0.56)
    ceiling = sc.add_mat("ceiling_nordic", (0.42, 0.44, 0.48, 1.0), 0.0, 0.78)
    birch_wall = sc.add_mat("birch_wall", (0.74, 0.58, 0.38, 1.0), 0.0, 0.62)
    concrete = sc.add_mat("concrete_warm", (0.68, 0.66, 0.62, 1.0), 0.0, 0.75)
    walnut = sc.add_mat("timber_dark", (0.26, 0.18, 0.12, 1.0), 0.0, 0.62)
    nordic_blue = sc.add_mat("seat_nordic_blue", (0.16, 0.31, 0.54, 1.0), 0.0, 0.84)
    alu_light = sc.add_mat("light_strip", (0.94, 0.92, 0.82, 1.0), 0.10, 0.24)

    parterre_tris: List[Tri] = []
    tier0_tris: List[Tri] = []
    tier1_tris: List[Tri] = []
    all_shell_tris: List[Tri] = []

    for _, asgn, mid, tris in surfaces:
        # Exclude inclined acoustic audience-absorption proxy planes (mat 50/51)
        if mid in (50, 51):
            continue
        all_shell_tris.extend(tris)
        if asgn == "Ground" and mid == 37:
            stage_maple.add_tris(tris)
        elif asgn == "Ground" and mid == 41:
            slate.add_tris(tris)
            parterre_tris.extend(tris)
        elif asgn == "Level0":
            slate.add_tris(tris)
            tier0_tris.extend(tris)
        elif asgn == "Level1":
            slate.add_tris(tris)
            tier1_tris.extend(tris)
        elif asgn == "Roof" and mid == 45:
            canopy.add_tris(tris)
        elif asgn == "Roof":
            ceiling.add_tris(tris)
        elif mid in (39, 44, 48):
            birch_wall.add_tris(tris)
        else:
            concrete.add_tris(tris)

    # Timber stage front edge (Z=-10.5, Y=0.90..1.495 keeping 1.50 stage clean)
    walnut.add_box(-9.6, 9.6, 0.90, 1.495, -10.58, -10.46)

    # Scandinavian birch acoustic diffuser slats on rear stage wall (Z=-0.12, Y=1.5..8.5)
    for sx in [k * 0.75 for k in range(-11, 12)]:
        birch_wall.add_box(sx - 0.09, sx + 0.09, 1.52, 8.40, -0.20, -0.02)

    # Suspended ceiling light bars along auditorium
    for lz in (-6.0, -14.0, -22.0, -30.0):
        alu_light.add_box(-8.5, 8.5, 16.90, 17.08, lz - 0.14, lz + 0.14)

    wall_tris = filter_wall_tris(all_shell_tris)
    # Seats sampled cleanly across sloped parterre, side terraces (Level0), and rear gallery (Level1)
    c0 = populate_seats_z_hall(parterre_tris, all_shell_tris, wall_tris, nordic_blue, walnut, -13.0, -29.0, 1.25, -13.5, 13.5, 0.88, 0.8, 5.2, aisle_half_width=0.90)
    c1 = populate_seats_z_hall(tier0_tris, all_shell_tris, wall_tris, nordic_blue, walnut, -12.0, -31.6, 1.30, -14.5, 14.5, 0.92, 4.8, 5.4, aisle_half_width=0.90)
    c2 = populate_seats_z_hall(tier1_tris, all_shell_tris, wall_tris, nordic_blue, walnut, -32.4, -40.2, 1.25, -14.2, 14.2, 0.92, 5.4, 9.8, aisle_half_width=0.90)
    print(f"  Elmia seats: parterre={c0}, level0={c1}, level1={c2}")

    return sc


def build_amphitheater(legacy_dir: str) -> SceneCollector:
    surfaces = load_legacy_glb_surfaces(os.path.join(legacy_dir, "Amphitheater.glb"))
    sc = SceneCollector()

    stage_oak = sc.add_mat("stage_oak", (0.74, 0.55, 0.33, 1.0), 0.0, 0.56)
    tier_beech = sc.add_mat("tier_beech", (0.56, 0.43, 0.29, 1.0), 0.0, 0.64)
    slate_board = sc.add_mat("slate_board", (0.14, 0.22, 0.20, 1.0), 0.0, 0.52)
    desk_birch = sc.add_mat("desk_birch", (0.80, 0.66, 0.45, 1.0), 0.0, 0.54)
    ceiling = sc.add_mat("ceiling_acoustic", (0.78, 0.76, 0.72, 1.0), 0.0, 0.78)
    wall = sc.add_mat("wall_plaster", (0.84, 0.80, 0.73, 1.0), 0.0, 0.74)
    slate_blue = sc.add_mat("seat_slate_blue", (0.20, 0.34, 0.48, 1.0), 0.0, 0.82)
    walnut = sc.add_mat("wood_frame", (0.30, 0.19, 0.11, 1.0), 0.0, 0.60)
    light_panel = sc.add_mat("light_panel", (0.94, 0.91, 0.80, 1.0), 0.0, 0.25)

    tier_tris: List[Tri] = []
    all_shell_tris: List[Tri] = []
    for _, asgn, mid, tris in surfaces:
        # Exclude inclined acoustic audience-absorption proxy planes (mat 13)
        if mid == 13:
            continue
        all_shell_tris.extend(tris)
        if asgn == "Ground" and mid == 1:
            stage_oak.add_tris(tris)
        elif asgn == "Ground" and mid in (2, 3):
            tier_beech.add_tris(tris)
            if mid == 2:
                tier_tris.extend(tris)
        elif mid == 11:
            walnut.add_tris(tris)
        elif mid == 12:
            slate_board.add_tris(tris)
        elif asgn == "Roof":
            ceiling.add_tris(tris)
        else:
            wall.add_tris(tris)

    # Chalkboard oak frame (board spans X=[-3.6, 3.6], Y=[1.2, 3.7], Z=-0.26)
    walnut.add_box(-3.68, 3.68, 1.12, 1.22, -0.32, -0.22)
    walnut.add_box(-3.68, 3.68, 3.68, 3.78, -0.32, -0.22)
    walnut.add_box(-3.68, -3.58, 1.12, 3.78, -0.32, -0.22)
    walnut.add_box(3.58, 3.68, 1.12, 3.78, -0.32, -0.22)

    # Speaker lectern on side of stage (X=-3.6, Z=-1.4 -> leaves center (0, 0, -1.75) open)
    walnut.add_box(-3.95, -3.25, 0.0, 1.05, -1.70, -1.10)
    desk_birch.add_box(-4.02, -3.18, 1.05, 1.12, -1.78, -1.04)

    # Warm acoustic wood battens on front side walls
    for bz in (-1.2, -2.0, -2.8):
        desk_birch.add_box(-5.55, -5.45, 0.4, 3.8, bz - 0.08, bz + 0.08)
        desk_birch.add_box(5.45, 5.55, 0.4, 3.8, bz - 0.08, bz + 0.08)

    # Overhead linear light bars
    for lz in (-2.5, -5.8, -9.2):
        light_panel.add_box(-3.2, 3.2, 6.20, 6.32, lz - 0.14, lz + 0.14)

    wall_tris = filter_wall_tris(all_shell_tris)
    # Folding auditorium seats on stepped tiers (central aisle X=[-0.72, 0.72] clear)
    c0 = populate_seats_z_hall(tier_tris, all_shell_tris, wall_tris, slate_blue, walnut, -3.9, -11.0, 0.95, -5.3, 5.3, 0.72, -0.1, 1.8, aisle_half_width=0.72, wall_margin=0.45)
    print(f"  Amphitheater seats: tiers={c0}")

    return sc


def pad4(b: bytes) -> bytes:
    rem = len(b) % 4
    return b + (b"\x00" * (4 - rem)) if rem else b


def write_glb(sc: SceneCollector, scene_name: str, out_path: str) -> Tuple[int, int, int]:
    bin_chunks = bytearray()
    buffer_views = []
    accessors = []
    meshes = []
    materials = []
    nodes = []
    total_tris = 0

    for mname, builder in sc.materials.items():
        if not builder.indices:
            continue
        vcount = len(builder.positions) // 3
        icount = len(builder.indices)
        total_tris += icount // 3

        xs = builder.positions[0::3]
        ys = builder.positions[1::3]
        zs = builder.positions[2::3]
        p_min = [min(xs), min(ys), min(zs)]
        p_max = [max(xs), max(ys), max(zs)]

        pos_bytes = struct.pack(f"<{len(builder.positions)}f", *builder.positions)
        nrm_bytes = struct.pack(f"<{len(builder.normals)}f", *builder.normals)
        idx_bytes = struct.pack(f"<{icount}I", *builder.indices)

        pos_off = len(bin_chunks)
        bin_chunks.extend(pad4(pos_bytes))
        nrm_off = len(bin_chunks)
        bin_chunks.extend(pad4(nrm_bytes))
        idx_off = len(bin_chunks)
        bin_chunks.extend(pad4(idx_bytes))

        bv_pos = len(buffer_views)
        buffer_views.append({"buffer": 0, "byteOffset": pos_off, "byteLength": len(pos_bytes), "target": 34962})
        bv_nrm = len(buffer_views)
        buffer_views.append({"buffer": 0, "byteOffset": nrm_off, "byteLength": len(nrm_bytes), "target": 34962})
        bv_idx = len(buffer_views)
        buffer_views.append({"buffer": 0, "byteOffset": idx_off, "byteLength": len(idx_bytes), "target": 34963})

        acc_pos = len(accessors)
        accessors.append({"bufferView": bv_pos, "componentType": 5126, "count": vcount, "type": "VEC3", "min": p_min, "max": p_max})
        acc_nrm = len(accessors)
        accessors.append({"bufferView": bv_nrm, "componentType": 5126, "count": vcount, "type": "VEC3"})
        acc_idx = len(accessors)
        accessors.append({"bufferView": bv_idx, "componentType": 5125, "count": icount, "type": "SCALAR"})

        mat_idx = len(materials)
        materials.append({
            "name": mname,
            "doubleSided": True,
            "pbrMetallicRoughness": {
                "baseColorFactor": builder.base_color,
                "metallicFactor": builder.metallic,
                "roughnessFactor": builder.roughness,
            },
        })

        mesh_idx = len(meshes)
        meshes.append({
            "name": f"{mname}_mesh",
            "primitives": [{
                "attributes": {"POSITION": acc_pos, "NORMAL": acc_nrm},
                "indices": acc_idx,
                "material": mat_idx,
            }],
        })
        nodes.append({"name": mname, "mesh": mesh_idx})

    gltf = {
        "asset": {"version": "2.0", "generator": "Auralizer Procedural Hall Visual Generator"},
        "scene": 0,
        "scenes": [{"name": scene_name, "nodes": list(range(len(nodes)))}],
        "nodes": nodes,
        "meshes": meshes,
        "materials": materials,
        "accessors": accessors,
        "bufferViews": buffer_views,
        "buffers": [{"byteLength": len(bin_chunks)}],
    }

    json_bytes = json.dumps(gltf, separators=(",", ":")).encode("utf-8")
    while len(json_bytes) % 4 != 0:
        json_bytes += b" "

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    total_len = 12 + 8 + len(json_bytes) + 8 + len(bin_chunks)
    with open(out_path, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, total_len))
        f.write(struct.pack("<II", len(json_bytes), 0x4E4F534A))
        f.write(json_bytes)
        f.write(struct.pack("<II", len(bin_chunks), 0x004E4942))
        f.write(bin_chunks)

    return len(nodes), total_tris, total_len


if __name__ == "__main__":
    legacy_rooms = os.path.join("auralisateur-legacy", "assets", "soundstage", "rooms")
    builders = [
        ("Pleyel", build_pleyel),
        ("BeauxArts", build_beaux_arts),
        ("Elmia", build_elmia),
        ("Amphitheater", build_amphitheater),
    ]
    for name, fn in builders:
        out = os.path.join("assets", "rooms", f"{name}_visual.glb")
        sc = fn(legacy_rooms)
        subs, tris, nbytes = write_glb(sc, f"{name}_Visual", out)
        print(f"Generated {out}: {subs} submeshes, {tris} triangles, {nbytes / 1024.0:.1f} KiB")
