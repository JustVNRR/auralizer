"""Generate a detailed architectural glTF 2.0 (.glb) visual model for Vienna Musikverein (Goldener Saal).

Aligned to the exact coordinates of the legacy acoustic Musikverein.glb:
  X in [0.0, 47.5] (organ/backstage at X=0 -> audience & rear balconies toward X=47.5)
  Y in [0.0, 16.25]
  Z in [-17.7, 0.0] (centerline Z = -8.85)
"""

from __future__ import annotations

import json
import math
import os
import struct
from typing import Dict, List, Sequence, Tuple

Vec3 = Tuple[float, float, float]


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
        e1 = sub(p1, p0)
        e2 = sub(p2, p0)
        c = cross(e1, e2)
        if c[0] * c[0] + c[1] * c[1] + c[2] * c[2] < 1e-12:
            return
        n = normalize(c)
        base = len(self.positions) // 3
        for p in (p0, p1, p2):
            self.positions.extend(p)
            self.normals.extend(n)
        self.indices.extend((base, base + 1, base + 2))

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
        x0 = max(x0, 0.0)
        x1 = min(x1, 47.50)
        y0 = max(y0, 0.0)
        y1 = min(y1, 16.25)
        z0 = max(z0, -17.70)
        z1 = min(z1, 0.0)
        if x1 - x0 < 1e-4 or y1 - y0 < 1e-4 or z1 - z0 < 1e-4:
            return

        # 8 corners
        c000 = (x0, y0, z0)
        c100 = (x1, y0, z0)
        c110 = (x1, y1, z0)
        c010 = (x0, y1, z0)
        c001 = (x0, y0, z1)
        c101 = (x1, y0, z1)
        c111 = (x1, y1, z1)
        c011 = (x0, y1, z1)

        self.add_quad(c011, c111, c110, c010)  # +Y top
        self.add_quad(c000, c100, c101, c001)  # -Y bottom
        self.add_quad(c101, c100, c110, c111)  # +X
        self.add_quad(c000, c001, c011, c010)  # -X
        self.add_quad(c001, c101, c111, c011)  # +Z
        self.add_quad(c100, c000, c010, c110)  # -Z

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
        # Caps
        bot_c = (cx, y0, cz)
        top_c = (cx, y1, cz)
        for i in range(segs):
            j = (i + 1) % segs
            self.add_tri(bot_c, ring0[j], ring0[i])
            self.add_tri(top_c, ring1[i], ring1[j])

    def add_sphere(self, cx: float, cy: float, cz: float, radius: float, rings: int = 5, sectors: int = 8) -> None:
        verts: List[List[Vec3]] = []
        for r in range(rings + 1):
            phi = math.pi * r / rings
            sp, cp = math.sin(phi), math.cos(phi)
            row: List[Vec3] = []
            for s in range(sectors):
                theta = (2.0 * math.pi * s) / sectors
                row.append((cx + radius * sp * math.cos(theta), cy + radius * cp, cz + radius * sp * math.sin(theta)))
            verts.append(row)
        for r in range(rings):
            for s in range(sectors):
                ns = (s + 1) % sectors
                self.add_quad(verts[r][s], verts[r + 1][s], verts[r + 1][ns], verts[r][ns])


class SceneCollector:
    def __init__(self) -> None:
        self.materials: Dict[str, MaterialMeshBuilder] = {}

    def add_mat(self, name: str, color: Sequence[float], metallic: float = 0.0, roughness: float = 0.7) -> MaterialMeshBuilder:
        m = MaterialMeshBuilder(name, color, metallic, roughness)
        self.materials[name] = m
        return m

    def mat(self, name: str) -> MaterialMeshBuilder:
        return self.materials[name]


def build_musikverein() -> SceneCollector:
    sc = SceneCollector()

    plaster = sc.add_mat("plaster_cream", (0.86, 0.78, 0.62, 1.0), 0.0, 0.78)
    ivory = sc.add_mat("marble_ivory", (0.91, 0.86, 0.76, 1.0), 0.0, 0.55)
    gold = sc.add_mat("gold_leaf", (0.84, 0.66, 0.24, 1.0), 0.65, 0.35)
    gold_bright = sc.add_mat("gold_bright", (0.92, 0.78, 0.36, 1.0), 0.75, 0.28)
    oak = sc.add_mat("stage_oak", (0.76, 0.57, 0.34, 1.0), 0.0, 0.58)
    parquet = sc.add_mat("floor_parquet", (0.38, 0.24, 0.14, 1.0), 0.0, 0.62)
    walnut = sc.add_mat("walnut_dark", (0.28, 0.16, 0.09, 1.0), 0.0, 0.60)
    velvet = sc.add_mat("velvet_red", (0.58, 0.11, 0.15, 1.0), 0.0, 0.85)
    carpet = sc.add_mat("carpet_crimson", (0.42, 0.09, 0.12, 1.0), 0.0, 0.90)
    pipes = sc.add_mat("organ_pipes", (0.82, 0.76, 0.60, 1.0), 0.85, 0.26)
    glass = sc.add_mat("window_glass", (0.24, 0.31, 0.42, 1.0), 0.15, 0.18)
    glow = sc.add_mat("chandelier_glow", (0.95, 0.88, 0.64, 1.0), 0.0, 0.25)

    # Exact Musikverein.glb outer bounds: X=[0, 47.5], Y=[0, 16.25], Z=[-17.7, 0.0]
    W_Z0, W_Z1 = -17.70, 0.0
    Z_CENTER = -8.85
    PARTERRE_Z0, PARTERRE_Z1 = -15.10, -2.60

    # 1. Outer architectural shell (walls slightly recessed outward where wall frames exist, exact floor/ceiling bounds)
    parquet.add_box(13.20, 33.80, 0.0, 0.02, PARTERRE_Z0, PARTERRE_Z1)  # Main parterre oak floor (Y=0 at base)
    carpet.add_box(13.30, 33.70, 0.02, 0.035, Z_CENTER - 0.72, Z_CENTER + 0.72)  # Center aisle runner
    carpet.add_box(13.30, 33.70, 0.02, 0.035, -14.85, -14.15)  # Left side aisle runner
    carpet.add_box(13.30, 33.70, 0.02, 0.035, -3.55, -2.85)    # Right side aisle runner

    # Main perimeter walls (exact bounds at 0, 47.5, -17.7, 0)
    plaster.add_quad((0.0, 0.0, 0.0), (0.0, 16.25, 0.0), (0.0, 16.25, -17.70), (0.0, 0.0, -17.70))
    plaster.add_quad((47.50, 0.0, -17.70), (47.50, 16.25, -17.70), (47.50, 16.25, 0.0), (47.50, 0.0, 0.0))
    plaster.add_quad((0.0, 0.0, 0.0), (47.50, 0.0, 0.0), (47.50, 16.25, 0.0), (0.0, 16.25, 0.0))
    plaster.add_quad((47.50, 0.0, -17.70), (0.0, 0.0, -17.70), (0.0, 16.25, -17.70), (47.50, 16.25, -17.70))
    # Main ceiling plane at Y=16.25
    plaster.add_quad((0.0, 16.25, 0.0), (47.50, 16.25, 0.0), (47.50, 16.25, -17.70), (0.0, 16.25, -17.70))

    # Perimeter walnut dado wainscoting (lower wall trim)
    walnut.add_box(0.0, 42.0, 1.25, 2.15, -17.70, -17.56)
    walnut.add_box(0.0, 42.0, 1.25, 2.15, -0.14, 0.0)
    walnut.add_box(13.20, 37.80, 0.0, 1.25, -17.70, -17.56)
    walnut.add_box(13.20, 37.80, 0.0, 1.25, -0.14, 0.0)

    # 2. Stage deck & stepped orchestra risers (preserving exact floor heights for SampleStageFloorY!)
    # Front flat deck: X=[10.50, 13.20], Y=1.25 (flush at 1.25)
    oak.add_box(10.50, 13.20, 0.0, 1.25, -17.70, 0.0)
    # Stage front molded apron & gilt lip (kept <= 1.25 so deck top remains exact 1.25)
    walnut.add_box(13.12, 13.22, 0.0, 1.15, PARTERRE_Z0, PARTERRE_Z1)
    gold.add_box(13.15, 13.26, 1.15, 1.245, PARTERRE_Z0, PARTERRE_Z1)
    # Side stairs from parterre up to stage
    for st in range(5):
        sy0 = st * 0.25
        sy1 = (st + 1) * 0.25
        sx = 13.20 + (4 - st) * 0.28
        oak.add_box(13.20, sx + 0.28, sy0, sy1, -15.05, -14.15)
        oak.add_box(13.20, sx + 0.28, sy0, sy1, -3.55, -2.65)

    # Central stepped orchestra risers: X=[5.30, 10.50], Z=[-15.10, -2.60], rising cleanly from 1.25 to 3.00 m
    riser_levels = [
        (9.46, 10.50, 1.60),
        (8.42, 9.46, 1.95),
        (7.38, 8.42, 2.30),
        (6.34, 7.38, 2.65),
        (5.30, 6.34, 3.00),
    ]
    for rx0, rx1, ry in riser_levels:
        oak.add_box(rx0, rx1, 1.24, ry, -12.10, -5.60)
        walnut.add_box(rx1 - 0.04, rx1, ry - 0.10, ry, -12.10, -5.60)

    # Choir/side stepped extensions Z=[-17.7, -12.1] and [-5.6, 0.0], matching acoustic surfaces 96/100/99/103
    for i, (rx0, rx1, ry) in enumerate(riser_levels):
        oak.add_box(rx0, rx1, 1.24, ry, -17.70, -12.10)
        oak.add_box(rx0, rx1, 1.24, ry, -5.60, 0.0)

    # Rear stage platform (X=[4.60, 5.30], Y=3.25) & paneled stage rear wall (X=4.60, Y=[3.25, 5.25])
    oak.add_box(4.60, 5.30, 1.24, 3.25, -17.70, 0.0)
    walnut.add_box(4.48, 4.66, 3.25, 5.25, -17.70, 0.0)
    # Gilded panels on stage rear wall
    for pz in (-15.8, -13.0, -10.2, -7.5, -4.7, -1.9):
        gold.add_box(4.64, 4.70, 3.55, 4.95, pz - 0.9, pz + 0.9)

    # 3. Organ Loft & Golden Pipe Organ (X=[0, 5.4], Y=[5.25, 13.8], Z=[-13.6, -4.1])
    walnut.add_box(0.0, 5.40, 5.10, 5.25, -17.70, 0.0)
    # Organ balcony parapet facing +X at X=5.40, Y=[5.25, 6.30]
    ivory.add_box(5.26, 5.44, 5.25, 6.18, -15.10, -2.60)
    gold.add_box(5.24, 5.48, 6.18, 6.30, -15.10, -2.60)
    gold.add_box(5.42, 5.50, 5.35, 6.12, -14.80, -2.90)
    # Organ main case X=[0.0, 3.40], Y=[5.25, 12.25], Z=[-13.60, -4.10]
    walnut.add_box(0.0, 2.85, 5.25, 12.15, -13.60, -4.10)
    ivory.add_box(2.70, 3.42, 5.25, 7.15, -13.70, -4.00)  # Lower organ console base
    gold.add_box(2.85, 3.55, 7.05, 7.35, -13.80, -3.90)   # Cornice shelf below pipes
    gold.add_box(2.65, 3.55, 12.05, 12.45, -13.75, -3.95) # Upper organ crown cornice
    # Central tall organ gable & outer towers
    gold.add_box(2.70, 3.55, 12.45, 13.65, Z_CENTER - 1.45, Z_CENTER + 1.45)
    gold.add_box(2.70, 3.50, 12.45, 13.20, -13.35, -11.45)
    gold.add_box(2.70, 3.50, 12.45, 13.20, -6.25, -4.35)
    # 6 vertical gilded organ pilasters separating pipe bays
    for oz in (-13.55, -11.35, -9.85, -7.85, -6.35, -4.15):
        gold.add_box(2.80, 3.52, 7.15, 12.25, oz - 0.16, oz + 0.16)
    # Metallic cylindrical organ pipes across 5 bays
    pipe_bays = [
        (-13.25, -11.65, 7, 4.4),
        (-11.15, -10.05, 6, 3.6),
        (-9.65, -8.05, 9, 4.8),
        (-7.65, -6.55, 6, 3.6),
        (-6.05, -4.45, 7, 4.4),
    ]
    for z_a, z_b, count, h in pipe_bays:
        span = z_b - z_a
        rad = min(0.11, (span / max(count, 1)) * 0.36)
        for idx in range(count):
            t = (idx + 0.5) / count
            pz = z_a + t * span
            arch = 1.0 - 0.25 * abs(t - 0.5) * 2.0
            pipes.add_cylinder_y(3.15, pz, 7.35, 7.35 + h * arch, rad, rad * 0.92, segs=8)

    # 4. Lower Side Boxes (Z=[-2.6, 0] and [-17.7, -15.1], X=[13.2, 37.8], Y=1.25)
    for is_south in (True, False):
        bz0, bz1 = (-2.60, 0.0) if is_south else (-17.70, -15.10)
        parapet_z0, parapet_z1 = (-2.65, -2.45) if is_south else (-15.25, -15.05)
        # Box floor & front parapet (Y=0..2.10 matching surfaces 59/62/65/70)
        parquet.add_box(13.20, 37.80, 1.15, 1.25, bz0, bz1)
        ivory.add_box(13.20, 37.80, 0.0, 2.00, parapet_z0, parapet_z1)
        velvet.add_box(13.18, 37.82, 2.00, 2.12, parapet_z0 - 0.03, parapet_z1 + 0.03)
        gold.add_box(13.20, 37.80, 1.25, 1.38, parapet_z0 - 0.04, parapet_z1 + 0.04)
        # Box dividers every 2.7 m (9 boxes per side)
        for bx in [13.2 + k * 2.73 for k in range(10)]:
            walnut.add_box(bx - 0.05, bx + 0.05, 1.25, 2.25, bz0, bz1)

    # 5. Upper Side Galleries (Y=5.25, X=[5.4, 37.1]) + Gilded Coffered Balustrades (Y=5.25..6.30)
    for is_south in (True, False):
        gz0, gz1 = (-2.60, 0.0) if is_south else (-17.70, -15.10)
        pz0, pz1 = (-2.68, -2.44) if is_south else (-15.26, -15.02)
        inward_z = -2.72 if is_south else -14.98
        # Gallery floor + white soffit underneath
        ivory.add_box(5.40, 37.10, 5.10, 5.25, gz0, gz1)
        # Sculpted gallery parapet (Y=5.25..6.30)
        ivory.add_box(5.40, 37.10, 5.25, 6.18, pz0, pz1)
        gold.add_box(5.40, 37.10, 5.20, 5.38, pz0 - 0.06, pz1 + 0.06)
        velvet.add_box(5.40, 37.10, 6.18, 6.32, pz0 - 0.04, pz1 + 0.04)
        # Gilded decorative relief panels along balcony front
        for rx in [6.4 + k * 3.05 for k in range(10)]:
            gold.add_box(rx - 1.15, rx + 1.15, 5.45, 6.08, min(pz0, inward_z), max(pz1, inward_z))

    # 6. 16 Golden Caryatids supporting Upper Galleries (X=14.4..35.4, Y=2.10..5.25)
    caryatid_xs = [14.4 + k * 3.0 for k in range(8)]
    for cx in caryatid_xs:
        for is_south in (True, False):
            cz = -2.52 if is_south else -15.18
            # Pedestal (Y=2.10..2.75)
            ivory.add_box(cx - 0.28, cx + 0.28, 2.10, 2.65, cz - 0.24, cz + 0.24)
            gold.add_box(cx - 0.31, cx + 0.31, 2.65, 2.78, cz - 0.27, cz + 0.27)
            # Draped golden caryatid torso/column (Y=2.78..4.85)
            gold.add_cylinder_y(cx, cz, 2.78, 3.85, 0.18, 0.14, segs=8)
            gold.add_cylinder_y(cx, cz, 3.85, 4.55, 0.14, 0.19, segs=8)
            gold_bright.add_sphere(cx, 4.72, cz, 0.15, rings=4, sectors=8)
            # Ionic/Corinthian capital supporting balcony (Y=4.85..5.25)
            gold.add_box(cx - 0.28, cx + 0.28, 4.88, 5.25, cz - 0.26, cz + 0.26)

    # 7. Upper Side Wall Pilasters, Tall Clerestory Arched Windows & Upper Entablature
    window_xs = [8.2 + k * 3.55 for k in range(9)]
    for is_south in (True, False):
        wz0, wz1 = (-0.18, 0.0) if is_south else (-17.70, -17.52)
        iz = -0.14 if is_south else -17.56
        # Upper entablature & gilded frieze above windows (Y=14.55..16.25)
        ivory.add_box(0.0, 47.50, 14.55, 15.20, wz0 - (0.18 if is_south else 0.0), wz1 + (0.0 if is_south else 0.18))
        gold.add_box(0.0, 47.50, 15.20, 16.05, wz0 - (0.24 if is_south else 0.0), wz1 + (0.0 if is_south else 0.24))
        for wx in window_xs:
            # Pilaster flanking window
            ivory.add_box(wx - 1.78, wx - 1.32, 6.20, 14.55, wz0 - (0.14 if is_south else 0.0), wz1 + (0.0 if is_south else 0.14))
            gold.add_box(wx - 1.82, wx - 1.28, 13.95, 14.55, wz0 - (0.18 if is_south else 0.0), wz1 + (0.0 if is_south else 0.18))
            # Window frame & dark-blue glass
            gold.add_box(wx - 0.96, wx + 0.96, 7.15, 13.45, min(iz, wz0), max(iz, wz1))
            glass.add_box(wx - 0.80, wx + 0.80, 7.35, 13.25, iz - 0.02, iz + 0.02)
            # Mullions
            gold.add_box(wx - 0.04, wx + 0.04, 7.35, 13.25, iz - 0.04, iz + 0.04)
            gold.add_box(wx - 0.80, wx + 0.80, 10.25, 10.35, iz - 0.04, iz + 0.04)

    # 8. Rear Elevated Parterre & Rear Balconies (X=[33.6, 47.5])
    # Sloped rear parterre steps (X=33.6..37.8 rising Y=0..1.25 across Z=[-15.1, -2.6])
    for step in range(6):
        t0, t1 = step / 6.0, (step + 1) / 6.0
        sx0 = 33.60 + t0 * 4.20
        sx1 = 33.60 + t1 * 4.20
        sy = (step + 1) * (1.25 / 6.0)
        parquet.add_box(sx0, sx1, 0.0, sy, PARTERRE_Z0, PARTERRE_Z1)
    # Rear lower promenade X=[37.8, 42.0], Y=1.25 & back wall X=42.0, Y=[0, 5.25]
    parquet.add_box(37.80, 42.00, 0.0, 1.25, -17.70, 0.0)
    ivory.add_box(41.90, 42.15, 0.0, 5.25, -17.70, 0.0)
    # Rear first balcony X=[37.0, 43.0], sloped Y=5.25..7.55, parapet at X=37.0
    ivory.add_box(37.00, 37.20, 5.25, 6.20, PARTERRE_Z0, PARTERRE_Z1)
    velvet.add_box(36.96, 37.24, 6.20, 6.34, PARTERRE_Z0, PARTERRE_Z1)
    gold.add_box(36.94, 37.14, 5.38, 6.12, PARTERRE_Z0 + 0.2, PARTERRE_Z1 - 0.2)
    for step in range(5):
        sx0 = 37.10 + step * (5.90 / 5.0)
        sx1 = 37.10 + (step + 1) * (5.90 / 5.0)
        sy = 5.25 + step * (2.30 / 5.0)
        parquet.add_box(sx0, sx1, 5.05, sy, -17.70, 0.0)
    # Rear first balcony rear wall X=43.0, Y=[7.55, 10.45]
    ivory.add_box(42.90, 43.15, 7.55, 10.45, PARTERRE_Z0, PARTERRE_Z1)
    # Corner side balconies X=[43.0, 47.5] at Y=7.55 and Y=10.45
    ivory.add_box(43.00, 47.50, 7.35, 7.55, -2.60, 0.0)
    ivory.add_box(43.00, 47.50, 7.35, 7.55, -17.70, -15.10)
    # Second rear gallery X=[43.0, 47.5], Y=10.45..11.45, parapet at X=43.0
    ivory.add_box(43.00, 47.50, 10.30, 11.45, PARTERRE_Z0, PARTERRE_Z1)
    ivory.add_box(42.92, 43.16, 10.45, 11.50, -17.70, 0.0)
    gold.add_box(42.88, 43.10, 10.60, 11.42, -17.40, -0.30)

    # 9. Red Velvet Seating (leaving central aisle Z=[-9.65, -8.05] open for listener at Z=-8.85!)
    def add_seat_block(sx: float, sy: float, z_start: float, z_end: float, face_neg_x: bool = True) -> None:
        if z_end <= z_start + 0.35:
            return
        # Bench/seat block segmented cleanly into seats (~0.56 m pitch)
        count = max(1, int((z_end - z_start) / 0.56))
        pitch = (z_end - z_start) / count
        seat_w = pitch * 0.84
        back_x0, back_x1 = (sx + 0.34, sx + 0.46) if face_neg_x else (sx - 0.46, sx - 0.34)
        cushion_x0, cushion_x1 = (sx, sx + 0.40) if face_neg_x else (sx - 0.40, sx)
        for i in range(count):
            sz0 = z_start + i * pitch + 0.04
            sz1 = sz0 + seat_w
            velvet.add_box(cushion_x0, cushion_x1, sy + 0.36, sy + 0.48, sz0, sz1)
            velvet.add_box(back_x0, back_x1, sy + 0.42, sy + 0.90, sz0, sz1)
            walnut.add_box(cushion_x0, cushion_x1, sy, sy + 0.36, sz0 + 0.04, sz0 + 0.10)
            walnut.add_box(cushion_x0, cushion_x1, sy, sy + 0.36, sz1 - 0.10, sz1 - 0.04)

    # Parterre seating: 15 rows from X=15.0 to X=32.5 in left & right main banks (leaving center & side aisles clear)
    for r in range(15):
        rx = 15.0 + r * 1.15
        # Left bank (audience left = +Z: [-8.05, -3.65]) and right bank ([-14.05, -9.65])
        add_seat_block(rx, 0.02, -14.00, -9.70, face_neg_x=True)
        add_seat_block(rx, 0.02, -8.00, -3.70, face_neg_x=True)

    # Rear sloped parterre seating (4 rows)
    for r in range(4):
        rx = 34.0 + r * 0.95
        ry = (r + 1) * (1.25 / 6.0)
        add_seat_block(rx, ry, -14.00, -9.70, face_neg_x=True)
        add_seat_block(rx, ry, -8.00, -3.70, face_neg_x=True)

    # Lower side boxes front bench/seats
    for r in range(8):
        rx = 15.0 + r * 2.73
        add_seat_block(rx, 1.25, -17.30, -15.50, face_neg_x=True)
        add_seat_block(rx, 1.25, -2.20, -0.40, face_neg_x=True)

    # Upper side galleries 2 rows each side (X=14.0..35.5)
    for r in range(9):
        rx = 14.0 + r * 2.40
        add_seat_block(rx, 5.25, -17.35, -15.55, face_neg_x=True)
        add_seat_block(rx, 5.25, -2.15, -0.35, face_neg_x=True)

    # Rear first balcony seating (4 rows)
    for r in range(4):
        rx = 37.8 + r * 1.15
        ry = 5.25 + r * (2.30 / 5.0)
        add_seat_block(rx, ry, -14.20, -3.50, face_neg_x=True)

    # 10. Coffered Golden Ceiling (Y=15.70..16.25) & 6 Grand Crystal Chandeliers
    coffer_x_edges = [0.0 + k * (47.50 / 8.0) for k in range(9)]
    coffer_z_edges = [W_Z0 + k * ((W_Z1 - W_Z0) / 3.0) for k in range(4)]

    for bx in coffer_x_edges:
        gold.add_box(bx - 0.28, bx + 0.28, 15.72, 16.25, W_Z0, W_Z1)
    for bz in coffer_z_edges:
        gold.add_box(0.0, 47.50, 15.72, 16.25, bz - 0.28, bz + 0.28)

    for ix in range(8):
        cx = 0.5 * (coffer_x_edges[ix] + coffer_x_edges[ix + 1])
        for iz in range(3):
            cz = 0.5 * (coffer_z_edges[iz] + coffer_z_edges[iz + 1])
            gold_bright.add_box(cx - 1.10, cx + 1.10, 16.05, 16.24, cz - 1.10, cz + 1.10)
            ivory.add_box(cx - 0.80, cx + 0.80, 16.02, 16.20, cz - 0.80, cz + 0.80)

    # 6 Chandeliers along main nave (X = 16, 25, 34 at Z = -5.6 and -12.1)
    for chx in (16.0, 25.0, 34.0):
        for chz in (-5.6, -12.1):
            gold.add_cylinder_y(chx, chz, 13.60, 16.22, 0.08, 0.08, segs=6)  # Suspension rod
            gold_bright.add_cylinder_y(chx, chz, 13.35, 13.58, 1.05, 0.98, segs=12)  # Main gilt ring
            gold_bright.add_cylinder_y(chx, chz, 14.15, 14.32, 0.65, 0.60, segs=10)  # Upper tier
            for k in range(8):
                a = (2.0 * math.pi * k) / 8.0
                gx = chx + 0.98 * math.cos(a)
                gz = chz + 0.98 * math.sin(a)
                glow.add_sphere(gx, 13.52, gz, 0.16, rings=4, sectors=6)
            glow.add_sphere(chx, 13.05, chz, 0.28, rings=4, sectors=8)

    return sc


def pad4(b: bytes) -> bytes:
    rem = len(b) % 4
    if rem:
        return b + (b"\x00" * (4 - rem))
    return b


def write_glb(sc: SceneCollector, out_path: str) -> Tuple[int, int, int]:
    bin_chunks = bytearray()
    buffer_views = []
    accessors = []
    meshes = []
    materials = []
    nodes = []
    total_tris = 0

    for mat_idx, (mname, builder) in enumerate(sc.materials.items()):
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
        accessors.append({
            "bufferView": bv_pos,
            "componentType": 5126,
            "count": vcount,
            "type": "VEC3",
            "min": p_min,
            "max": p_max,
        })
        acc_nrm = len(accessors)
        accessors.append({
            "bufferView": bv_nrm,
            "componentType": 5126,
            "count": vcount,
            "type": "VEC3",
        })
        acc_idx = len(accessors)
        accessors.append({
            "bufferView": bv_idx,
            "componentType": 5125,
            "count": icount,
            "type": "SCALAR",
        })

        gltf_mat_idx = len(materials)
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
                "material": gltf_mat_idx,
            }],
        })

        nodes.append({"name": mname, "mesh": mesh_idx})

    gltf = {
        "asset": {"version": "2.0", "generator": "Auralizer Procedural Musikverein Visual Generator"},
        "scene": 0,
        "scenes": [{"name": "Musikverein_Visual", "nodes": list(range(len(nodes)))}],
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
    out_file = os.path.join("assets", "rooms", "Musikverein_visual.glb")
    collector = build_musikverein()
    submeshes, tris, nbytes = write_glb(collector, out_file)
    print(f"Generated {out_file}: {submeshes} submeshes, {tris} triangles, {nbytes / 1024.0:.1f} KiB")
