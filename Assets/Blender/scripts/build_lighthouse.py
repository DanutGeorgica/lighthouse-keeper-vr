"""Lighthouse Keeper - lighthouse tower (v2).

Three playable floors stacked in one octagonal stone tower:
    generator room  (floor top z = 7.33)
    control room    (floor top z = 10.33)  - same as the old model
    lantern room    (floor top z = 13.33)  - same as the old model
connected by two iron ladders through floor hatches. The part of the tower
below the generator floor is sealed (shuttered windows, decorative door).

Proportions follow old_lighthouse.py (tapered octagon, radius 4.0 -> 3.0 over
13.2 m, 0.32 m walls, same window and balcony positions), so everything placed
in the control and lantern rooms still fits.

Conventions: metres, Z up, side midlines at multiples of 45 deg, the front
(entrance + balcony door) faces -Y. Materials are flat colours plus three
procedural tileable textures (stone, whitewash, planks) written next to the FBX.

Rebuild (from the project folder):
    blender -b --factory-startup --python Assets/Blender/scripts/build_lighthouse.py -- \
        "Assets/Blender/lighthouse.blend" \
        "Assets/Models/Objects/lighthouse_v2/lighthouse_v2.fbx" \
        "Assets/Models/Objects/lighthouse_v2/Textures" \
        <preview folder>
"""

import bpy
import bmesh
import math
import os
import random
import sys
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT_BLEND, OUT_FBX, TEX_DIR, PREVIEW_DIR = [os.path.abspath(p) for p in argv[:4]]

# ---------------------------------------------------------------------------
# Dimensions
# ---------------------------------------------------------------------------
SIDES = 8
SEG = 2 * math.pi / SIDES
WALL_ANGLE = math.pi / 8          # octagon vertices at 22.5 + 45k deg
R_BASE, R_TOP, TOWER_H = 4.0, 3.0, 13.2
WALL = 0.32
SLAB = 0.18

GEN_Z, CTRL_Z, LANT_Z = 7.15, 10.15, 13.15   # slab bottoms
GEN_TOP, CTRL_TOP, LANT_TOP = GEN_Z + SLAB, CTRL_Z + SLAB, LANT_Z + SLAB
WALL_TOP = LANT_Z

FRONT_SIDE = 5                    # midline at -90 deg
LANTERN_R = 2.3                   # vertex radius of the lantern
GALLERY_R = 3.42
BALCONY_R = 4.75

HATCH_T, HATCH_D = 0.80, 0.75     # hatch size: along the wall / radial
HATCH_A = (math.radians(90), 2.15)   # control floor hatch (angle, radius)
HATCH_B = (math.radians(45), 1.55)   # lantern floor hatch
LADDER_OFFSET = 0.30              # ladder sits this far outward from the hatch centre

GEN_SIDE, DRUM_SIDE = 6, 4        # generator wall (-45 deg), fuel drum wall (-135 deg)
# exhaust pipe starts on top of the diesel generator's stack as it is placed in the scene
EXHAUST_ANGLE, EXHAUST_R, EXHAUST_Z = math.radians(-39.74), 2.255, GEN_TOP + 1.35

random.seed(7)


def R(z):
    """Outer vertex radius of the tapered tower at height z."""
    return R_BASE + (R_TOP - R_BASE) * max(0.0, min(1.0, z / TOWER_H))


def apothem(vertex_radius):
    return vertex_radius * math.cos(math.pi / SIDES)


def side_mid(side):
    return WALL_ANGLE + SEG * side + SEG / 2


def polar(r, a, z=0.0):
    return Vector((r * math.cos(a), r * math.sin(a), z))


# ---------------------------------------------------------------------------
# Procedural textures (tileable, sRGB)
# ---------------------------------------------------------------------------
def value_noise(period, seed):
    rnd = random.Random(seed)
    grid = [[rnd.random() for _ in range(period)] for _ in range(period)]

    def f(x, y):
        xi, yi = math.floor(x), math.floor(y)
        xf, yf = x - xi, y - yi
        x0, x1 = xi % period, (xi + 1) % period
        y0, y1 = yi % period, (yi + 1) % period
        sx, sy = xf * xf * (3 - 2 * xf), yf * yf * (3 - 2 * yf)
        a, b = grid[y0][x0], grid[y0][x1]
        c, d = grid[y1][x0], grid[y1][x1]
        top = a + (b - a) * sx
        return top + ((c + (d - c) * sx) - top) * sy
    return f


def save_image(name, size, pixel_fn):
    img = bpy.data.images.new(name, size, size, alpha=False)
    img.colorspace_settings.name = "sRGB"
    px = [0.0] * (size * size * 4)
    for y in range(size):
        v = (y + 0.5) / size
        for x in range(size):
            u = (x + 0.5) / size
            r, g, b = pixel_fn(u, v)
            i = (y * size + x) * 4
            px[i] = min(1.0, max(0.0, r))
            px[i + 1] = min(1.0, max(0.0, g))
            px[i + 2] = min(1.0, max(0.0, b))
            px[i + 3] = 1.0
    img.pixels = px
    path = os.path.join(TEX_DIR, name + ".png")
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    return img


def make_stone_texture(size=512):
    courses = 6
    rnd = random.Random(11)
    rows = []
    for _ in range(courses):
        widths = []
        while sum(widths) < 1.0:
            widths.append(rnd.uniform(0.22, 0.42))
        scale = 1.0 / sum(widths)
        edges, acc = [0.0], 0.0
        for w in widths:
            acc += w * scale
            edges.append(acc)
        tones = [(rnd.uniform(-0.07, 0.07), rnd.uniform(-0.015, 0.02)) for _ in widths]
        rows.append((rnd.random(), edges, tones))
    n1, n2, n3 = value_noise(8, 1), value_noise(32, 2), value_noise(40, 3)
    mortar_u, mortar_v = 0.0035, 0.024

    def px(u, v):
        ci = min(courses - 1, int(v * courses))
        vy = v * courses - ci
        offset, edges, tones = rows[ci]
        uu = (u + offset) % 1.0
        j = 0
        while j < len(edges) - 2 and uu > edges[j + 1]:
            j += 1
        left, right = edges[j], edges[j + 1]
        du = min(uu - left, right - uu)
        noise = 0.6 * n1(u * 8, v * 8) + 0.4 * n2(u * 32, v * 32) - 0.5
        if vy < mortar_v or du < mortar_u:
            m = 0.33 + noise * 0.06
            return (m, m * 0.99, m * 0.95)
        tone, warm = tones[j]
        base = 0.55 + tone + (vy - 0.5) * 0.06 + noise * 0.12
        edge = min(du / 0.012, (vy - mortar_v) / 0.08, (1 - vy) / 0.08, 1.0)
        base -= (1.0 - edge) * 0.035
        streak = (n3(u * 40, v * 3) - 0.5) * 0.07
        base += streak
        return (base + warm, base + 0.005, base - 0.03 - warm * 0.5)
    return save_image("T_Lighthouse_Stone", size, px)


def make_plaster_texture(size=512):
    n1, n2, n3 = value_noise(6, 4), value_noise(48, 5), value_noise(3, 6)

    def px(u, v):
        noise = 0.55 * n1(u * 6, v * 6) + 0.45 * n2(u * 48, v * 48) - 0.5
        blotch = (n3(u * 3, v * 3) - 0.5) * 0.06
        course = -0.018 if (v * 6) % 1.0 < 0.02 else 0.0
        base = 0.80 + noise * 0.06 + blotch + course
        return (base, base - 0.02, base - 0.07)
    return save_image("T_Lighthouse_Whitewash", size, px)


def make_wood_texture(size=512):
    planks = 12
    rnd = random.Random(21)
    tones = [rnd.uniform(-0.05, 0.05) for _ in range(planks)]
    joints = [rnd.random() for _ in range(planks)]
    n1, n2 = value_noise(4, 7), value_noise(64, 8)

    def px(u, v):
        p = min(planks - 1, int(v * planks))
        py = v * planks - p
        if py < 0.045 or abs(u - joints[p]) < 0.003 or abs(u - joints[p]) > 0.997:
            return (0.13, 0.09, 0.06)
        warp = n1(u * 4, v * planks) * 2.0
        grain = 0.5 + 0.5 * math.sin(2 * math.pi * (py * 4 + warp))
        fine = n2(u * 64, v * 64) - 0.5
        k = 1.0 + tones[p] * 2 + (grain - 0.5) * 0.14 + fine * 0.08
        return (0.40 * k, 0.29 * k, 0.19 * k)
    return save_image("T_Lighthouse_Planks", size, px)


# ---------------------------------------------------------------------------
# Materials
# ---------------------------------------------------------------------------
def make_material(name, color, rough=0.8, metal=0.0, image=None, emit=None, alpha=None):
    m = bpy.data.materials.new(name)
    tree = m.node_tree
    b = tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if image is not None:
        tex = tree.nodes.new("ShaderNodeTexImage")
        tex.image = image
        tree.links.new(tex.outputs["Color"], b.inputs["Base Color"])
    if emit is not None:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = 3.0
    if alpha is not None:
        b.inputs["Alpha"].default_value = alpha
        m.surface_render_method = "BLENDED"
    return m


# ---------------------------------------------------------------------------
# Mesh building
# ---------------------------------------------------------------------------
TILE = {"stone": 2.0, "plaster": 2.0, "wood": 2.0}


class Builder:
    """Collects faces for one object; each face gets a material key."""

    def __init__(self, name, keys):
        self.name = name
        self.keys = keys
        self.bm = bmesh.new()

    def _mat(self, f, key):
        f.material_index = self.keys.index(key)

    def face(self, pts, key, normal=None, smooth=False):
        vs = [self.bm.verts.new(p) for p in pts]
        f = self.bm.faces.new(vs)
        f.normal_update()
        if normal is not None and f.normal.dot(Vector(normal)) < 0:
            f.normal_flip()
        self._mat(f, key)
        f.smooth = smooth
        return f

    def closed(self, faces):
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)

    def box(self, center, size, key, axes=None):
        c = Vector(center)
        X, Y, Z = axes if axes else (Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1)))
        X, Y, Z = Vector(X).normalized(), Vector(Y).normalized(), Vector(Z).normalized()
        hx, hy, hz = size[0] / 2, size[1] / 2, size[2] / 2
        p = [c + X * sx * hx + Y * sy * hy + Z * sz * hz
             for sz in (-1, 1) for sy in (-1, 1) for sx in (-1, 1)]
        v = [self.bm.verts.new(q) for q in p]
        idx = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
        faces = []
        for f in idx:
            face = self.bm.faces.new([v[i] for i in f])
            self._mat(face, key)
            faces.append(face)
        self.closed(faces)
        return faces

    def cyl(self, p0, p1, radius, key, segs=8, caps=True, smooth=True, radius1=None):
        p0, p1 = Vector(p0), Vector(p1)
        axis = (p1 - p0)
        if axis.length < 1e-6:
            return []
        axis.normalize()
        ref = Vector((0, 0, 1)) if abs(axis.z) < 0.9 else Vector((1, 0, 0))
        u = axis.cross(ref).normalized()
        w = axis.cross(u).normalized()
        r1 = radius if radius1 is None else radius1
        ring0, ring1 = [], []
        for i in range(segs):
            a = 2 * math.pi * i / segs
            d = u * math.cos(a) + w * math.sin(a)
            ring0.append(self.bm.verts.new(p0 + d * radius))
            ring1.append(self.bm.verts.new(p1 + d * r1))
        faces = []
        for i in range(segs):
            j = (i + 1) % segs
            f = self.bm.faces.new((ring0[i], ring0[j], ring1[j], ring1[i]))
            f.smooth = smooth
            self._mat(f, key)
            faces.append(f)
        if caps:
            for ring in (ring0, ring1):
                f = self.bm.faces.new(ring)
                self._mat(f, key)
                faces.append(f)
        self.closed(faces)
        return faces

    def prism(self, poly, z0, z1, key, frame=None):
        """Extrude a 2D polygon (x, y) from z0 to z1; frame = (origin, X, Y, Z)."""
        def tf(x, y, z):
            if frame is None:
                return Vector((x, y, z))
            o, X, Y, Z = frame
            return Vector(o) + Vector(X) * x + Vector(Y) * y + Vector(Z) * z
        bottom = [self.bm.verts.new(tf(x, y, z0)) for x, y in poly]
        top = [self.bm.verts.new(tf(x, y, z1)) for x, y in poly]
        faces = [self.bm.faces.new(list(reversed(bottom))), self.bm.faces.new(top)]
        n = len(poly)
        for i in range(n):
            j = (i + 1) % n
            faces.append(self.bm.faces.new((bottom[i], bottom[j], top[j], top[i])))
        for f in faces:
            self._mat(f, key)
        self.closed(faces)
        return faces

    def ring(self, z0, z1, r_in0, r_out0, key, r_in1=None, r_out1=None, segs=SIDES, start=WALL_ANGLE):
        """Annulus between two polygons (vertex radii), optionally tapered."""
        r_in1 = r_in0 if r_in1 is None else r_in1
        r_out1 = r_out0 if r_out1 is None else r_out1
        loops = []
        for z, ri, ro in ((z0, r_in0, r_out0), (z1, r_in1, r_out1)):
            loops.append([self.bm.verts.new(polar(ro, start + 2 * math.pi * i / segs, z)) for i in range(segs)])
            loops.append([self.bm.verts.new(polar(ri, start + 2 * math.pi * i / segs, z)) for i in range(segs)])
        bo, bi, to, ti = loops
        faces = []
        for i in range(segs):
            j = (i + 1) % segs
            faces += [
                self.bm.faces.new((bo[i], bi[i], bi[j], bo[j])),
                self.bm.faces.new((to[i], to[j], ti[j], ti[i])),
                self.bm.faces.new((bo[i], bo[j], to[j], to[i])),
                self.bm.faces.new((bi[i], ti[i], ti[j], bi[j])),
            ]
        for f in faces:
            self._mat(f, key)
        self.closed(faces)
        return faces

    def disc(self, z0, z1, r0, key, r1=None, segs=SIDES, start=WALL_ANGLE):
        r1 = r0 if r1 is None else r1
        poly0 = [polar(r0, start + 2 * math.pi * i / segs) for i in range(segs)]
        poly1 = [polar(r1, start + 2 * math.pi * i / segs) for i in range(segs)]
        bottom = [self.bm.verts.new((p.x, p.y, z0)) for p in poly0]
        top = [self.bm.verts.new((p.x, p.y, z1)) for p in poly1]
        faces = [self.bm.faces.new(list(reversed(bottom))), self.bm.faces.new(top)]
        for i in range(segs):
            j = (i + 1) % segs
            faces.append(self.bm.faces.new((bottom[i], bottom[j], top[j], top[i])))
        for f in faces:
            self._mat(f, key)
        self.closed(faces)
        return faces

    def sphere(self, center, radius, key, seg=12, rings=8):
        verts = [self.bm.verts.new(Vector(center) + Vector((0, 0, -radius)))]
        grid = []
        for r in range(1, rings):
            phi = math.pi * r / rings - math.pi / 2
            row = []
            for s in range(seg):
                th = 2 * math.pi * s / seg
                row.append(self.bm.verts.new(Vector(center) + Vector((
                    radius * math.cos(phi) * math.cos(th),
                    radius * math.cos(phi) * math.sin(th),
                    radius * math.sin(phi)))))
            grid.append(row)
        top = self.bm.verts.new(Vector(center) + Vector((0, 0, radius)))
        faces = []
        for s in range(seg):
            t = (s + 1) % seg
            faces.append(self.bm.faces.new((verts[0], grid[0][t], grid[0][s])))
            faces.append(self.bm.faces.new((top, grid[-1][s], grid[-1][t])))
        for r in range(len(grid) - 1):
            for s in range(seg):
                t = (s + 1) % seg
                faces.append(self.bm.faces.new((grid[r][s], grid[r][t], grid[r + 1][t], grid[r + 1][s])))
        for f in faces:
            self._mat(f, key)
            f.smooth = True
        self.closed(faces)
        return faces

    def finish(self, mats, merge=False, parent=None):
        bm = self.bm
        if merge:
            bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
        uv = bm.loops.layers.uv.new("UVMap")
        for f in bm.faces:
            key = self.keys[f.material_index]
            tile = TILE.get(key, 1.0)
            n = f.normal
            if abs(n.z) > 0.6:
                for loop in f.loops:
                    co = loop.vert.co
                    loop[uv].uv = (co.x / tile, co.y / tile)
            else:
                t = Vector((-n.y, n.x, 0.0))
                t = t.normalized() if t.length > 1e-6 else Vector((1, 0, 0))
                for loop in f.loops:
                    co = loop.vert.co
                    loop[uv].uv = (co.dot(t) / tile, co.z / tile)
        me = bpy.data.meshes.new(self.name)
        bm.to_mesh(me)
        bm.free()
        obj = bpy.data.objects.new(self.name, me)
        for key in self.keys:
            me.materials.append(mats[key])
        bpy.context.scene.collection.objects.link(obj)
        if parent is not None:
            obj.parent = parent
        return obj


def empty(name, loc, parent=None):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "ARROWS"
    e.empty_display_size = 0.3
    e.location = loc
    bpy.context.scene.collection.objects.link(e)
    if parent is not None:
        e.parent = parent
    return e


# ---------------------------------------------------------------------------
# Tower wall with openings
# ---------------------------------------------------------------------------
def side_openings():
    """Per side: list of (z0, z1, width, kind)."""
    out = {s: [] for s in range(SIDES)}
    for s in range(SIDES):
        if s == FRONT_SIDE:
            out[s].append((0.0, 2.45, 1.05, "door"))
            out[s].append((CTRL_TOP, CTRL_TOP + 2.10, 0.95, "balcony_door"))
        else:
            out[s].append((3.45, 4.85, 0.55, "shutter"))
        if s in (0, 2, 3, 7):
            out[s].append((8.25, 9.25, 0.60, "gen_window"))
        if s in (3, 7):
            out[s].append((10.28, 12.03, 1.05, "control_window"))
    return out


def wall_point(side, u, depth, z):
    a0 = WALL_ANGLE + SEG * side
    r = R(z) - depth
    c0, c1 = polar(r, a0, z), polar(r, a0 + SEG, z)
    return c0 + (c1 - c0) * u


def opening_u(side, z0, z1, width):
    zm = (z0 + z1) / 2
    length = 2 * R(zm) * math.sin(SEG / 2)
    half = (width / 2) / length
    return 0.5 - half, 0.5 + half


def build_tower(openings):
    b = Builder("LH_Tower", ["stone", "plaster"])
    for s in range(SIDES):
        mid = side_mid(s)
        out_n = Vector((math.cos(mid), math.sin(mid), 0))
        a0 = WALL_ANGLE + SEG * s
        tang = (polar(1, a0 + SEG) - polar(1, a0)).normalized()
        ranges = []
        for z0, z1, w, kind in openings[s]:
            ul, ur = opening_u(s, z0, z1, w)
            ranges.append((z0, z1, ul, ur))
        ub = sorted({0.0, 1.0, *[r[2] for r in ranges], *[r[3] for r in ranges]})
        zb = sorted({0.0, GEN_Z, WALL_TOP, *[r[0] for r in ranges], *[r[1] for r in ranges]})
        for zl, zh in zip(zb, zb[1:]):
            for ul, uh in zip(ub, ub[1:]):
                um, zm = (ul + uh) / 2, (zl + zh) / 2
                if any(r[0] < zm < r[1] and r[2] < um < r[3] for r in ranges):
                    continue
                b.face([wall_point(s, ul, 0, zl), wall_point(s, uh, 0, zl),
                        wall_point(s, uh, 0, zh), wall_point(s, ul, 0, zh)], "stone", out_n)
                if zl >= GEN_Z - 1e-6:
                    b.face([wall_point(s, ul, WALL, zl), wall_point(s, uh, WALL, zl),
                            wall_point(s, uh, WALL, zh), wall_point(s, ul, WALL, zh)], "plaster", -out_n)
        for z0, z1, ul, ur in ranges:
            for u, n in ((ul, tang), (ur, -tang)):
                b.face([wall_point(s, u, 0, z0), wall_point(s, u, WALL, z0),
                        wall_point(s, u, WALL, z1), wall_point(s, u, 0, z1)], "stone", n)
            for z, n in ((z1, Vector((0, 0, -1))), (z0, Vector((0, 0, 1)))):
                b.face([wall_point(s, ul, 0, z), wall_point(s, ur, 0, z),
                        wall_point(s, ur, WALL, z), wall_point(s, ul, WALL, z)], "stone", n)
    return b


# ---------------------------------------------------------------------------
# Helpers for hatches / beams
# ---------------------------------------------------------------------------
def hatch_frame(hatch):
    ang, r = hatch
    d = Vector((math.cos(ang), math.sin(ang), 0))
    t = Vector((-math.sin(ang), math.cos(ang), 0))
    return polar(r, ang), d, t


def in_hatch(p, hatch, margin):
    c, d, t = hatch_frame(hatch)
    q = Vector((p.x - c.x, p.y - c.y, 0))
    return abs(q.dot(t)) <= HATCH_T / 2 + margin and abs(q.dot(d)) <= HATCH_D / 2 + margin


def octagon_span(y, ap):
    lo, hi = -99.0, 99.0
    for k in range(SIDES):
        m = side_mid(k)
        cx, sy = math.cos(m), math.sin(m)
        rhs = ap - y * sy
        if cx > 1e-6:
            hi = min(hi, rhs / cx)
        elif cx < -1e-6:
            lo = max(lo, rhs / cx)
        elif rhs < 0:
            return None
    return (lo, hi) if hi > lo else None


def joists(b, z_bottom, ap, hatches, key):
    """Ceiling joists along X, clipped to the room and around hatches."""
    spacing, width, height = 0.75, 0.10, 0.18
    y = -ap + spacing / 2
    while y < ap:
        span = octagon_span(y, ap - 0.02)
        if span:
            lo, hi = span
            x, start = lo, None
            while x <= hi + 1e-6:
                blocked = any(in_hatch(Vector((x, yy, 0)), h, 0.05)
                              for h in hatches for yy in (y - width / 2, y, y + width / 2))
                if not blocked and start is None:
                    start = x
                if (blocked or x + 0.02 > hi) and start is not None:
                    end = x if blocked else hi
                    if end - start > 0.2:
                        b.box(((start + end) / 2, y, z_bottom - height / 2), (end - start, width, height), key)
                    start = None
                x += 0.02
        y += spacing


# ---------------------------------------------------------------------------
# Ladders and signs
# ---------------------------------------------------------------------------
def ladder(name, base, d, t, z0, z1, rung_top, mats, parent):
    b = Builder(name, ["iron"])
    o = Vector((base.x, base.y, 0))
    for side in (-1, 1):
        p = o + t * side * 0.25
        b.box((p.x, p.y, (z0 + z1) / 2), (0.02, 0.06, z1 - z0), "iron", axes=(t, d, Vector((0, 0, 1))))
        b.box((p.x + d.x * 0.02, p.y + d.y * 0.02, z0 + 0.01), (0.08, 0.14, 0.02), "iron",
              axes=(t, d, Vector((0, 0, 1))))
    z = z0 + 0.28
    while z < rung_top:
        b.cyl(o - t * 0.25 + Vector((0, 0, z)), o + t * 0.25 + Vector((0, 0, z)), 0.016, "iron", segs=8)
        z += 0.28
    return b.finish(mats, parent=parent)


def arrow_poly(up=True):
    pts = [(-0.018, -0.06), (0.018, -0.06), (0.018, 0.0), (0.05, 0.0), (0.0, 0.065), (-0.05, 0.0), (-0.018, 0.0)]
    return pts if up else [(x, -y) for x, y in reversed(pts)]


def sign(name, pos, facing, right, up, mats, parent, scale=1.0, tilt=0.0):
    """Brass arrow plaque. tilt (radians) leans the face upwards."""
    b = Builder(name, ["brass", "iron"])
    flat_n = Vector(facing).normalized()
    X = Vector(right).normalized()
    world_up = Vector((0, 0, 1))
    face_n = flat_n * math.cos(tilt) + world_up * math.sin(tilt)
    Z = world_up * math.cos(tilt) - flat_n * math.sin(tilt)
    b.box(pos, (0.16 * scale, 0.012, 0.20 * scale), "brass", axes=(X, face_n, Z))
    # raised arrow in front of the plate (polygon in the X/Z plane, extruded along the facing)
    origin = Vector(pos) + face_n * 0.006
    b.prism([(x * scale, y * scale) for x, y in arrow_poly(up)], 0.0, 0.006, "iron", frame=(origin, X, Z, face_n))
    # four rivets
    for sx in (-1, 1):
        for sz in (-1, 1):
            c = Vector(pos) + X * sx * 0.06 * scale + Z * sz * 0.08 * scale + face_n * 0.006
            b.cyl(c, c + face_n * 0.004, 0.006, "iron", segs=6)
    return b.finish(mats, parent=parent)


# ---------------------------------------------------------------------------
# Build
# ---------------------------------------------------------------------------
def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    os.makedirs(TEX_DIR, exist_ok=True)

    stone_img = make_stone_texture()
    plaster_img = make_plaster_texture()
    wood_img = make_wood_texture()

    mats = {
        "stone": make_material("M_LH_Stone", (1, 1, 1), 0.9, image=stone_img),
        "plaster": make_material("M_LH_Whitewash", (1, 1, 1), 0.92, image=plaster_img),
        "wood": make_material("M_LH_Planks", (1, 1, 1), 0.8, image=wood_img),
        "trim": make_material("M_LH_StoneDark", (0.14, 0.15, 0.15), 0.9),
        "beam": make_material("M_LH_WoodDark", (0.10, 0.065, 0.04), 0.85),
        "iron": make_material("M_LH_Iron", (0.07, 0.065, 0.06), 0.6, 0.5),
        "glass": make_material("M_LH_Glass", (0.18, 0.29, 0.31), 0.1, alpha=0.35),
        "roof": make_material("M_LH_RoofRed", (0.30, 0.05, 0.03), 0.7, 0.2),
        "shutter": make_material("M_LH_Shutter", (0.12, 0.20, 0.20), 0.85),
        "brass": make_material("M_LH_Brass", (0.55, 0.40, 0.12), 0.4, 0.85),
    }

    root = empty("lighthouse_v2", (0, 0, 0))
    up = Vector((0, 0, 1))
    openings = side_openings()

    # --- tower shell ------------------------------------------------------
    build_tower(openings).finish(mats, merge=True, parent=root)

    # --- foundation, plinth, string courses, cornice, balcony, gallery ----
    trim = Builder("LH_Trim", ["trim", "stone"])
    trim.disc(-0.6, 0.2, 4.6, "trim", r1=4.45)
    trim.ring(0.2, 0.62, R(0.2) - 0.05, R(0.2) + 0.12, "trim", r_out1=R(0.62) + 0.06)
    trim.ring(GEN_Z - 0.18, GEN_Z, R(GEN_Z) - 0.05, R(GEN_Z) + 0.07, "trim")
    trim.ring(WALL_TOP - 0.22, WALL_TOP, R(WALL_TOP) - 0.05, R(WALL_TOP) + 0.2, "trim",
              r_in1=R(WALL_TOP) - 0.05, r_out1=R(WALL_TOP) + 0.26)
    # balcony deck (top flush with the control floor) and its corbels
    trim.ring(CTRL_TOP - 0.2, CTRL_TOP, R(CTRL_TOP) - 0.1, BALCONY_R, "trim")
    # lantern gallery deck
    trim.ring(LANT_Z, LANT_TOP, LANTERN_R - 0.02, GALLERY_R, "trim")
    for s in range(SIDES):
        mid = side_mid(s)
        n = Vector((math.cos(mid), math.sin(mid), 0))
        a0 = WALL_ANGLE + SEG * s
        tang = (polar(1, a0 + SEG) - polar(1, a0)).normalized()
        for u in (0.28, 0.72):
            base = wall_point(s, u, 0, CTRL_TOP - 0.2)
            depth = apothem(BALCONY_R) - apothem(R(CTRL_TOP)) - 0.1
            trim.prism([(0.0, 0.0), (depth, 0.0), (0.0, -0.65)], -0.09, 0.09, "trim",
                       frame=(base, n, up, tang))
        for u in (0.5,):
            base = wall_point(s, u, 0, WALL_TOP - 0.22)
            trim.prism([(0.0, 0.0), (0.38, 0.0), (0.0, -0.35)], -0.08, 0.08, "trim",
                       frame=(base, n, up, tang))
    # sills under windows, frame for the entrance
    for s in range(SIDES):
        mid = side_mid(s)
        n = Vector((math.cos(mid), math.sin(mid), 0))
        a0 = WALL_ANGLE + SEG * s
        tang = (polar(1, a0 + SEG) - polar(1, a0)).normalized()
        for z0, z1, w, kind in openings[s]:
            if kind in ("gen_window", "control_window", "shutter"):
                c = wall_point(s, 0.5, 0.0, z0) + n * 0.02
                trim.box((c.x, c.y, z0 - 0.04), (w + 0.18, 0.2, 0.08), "trim", axes=(tang, n, up))
            if kind == "door":
                for side in (-1, 1):
                    c = wall_point(s, 0.5, 0.0, 1.3) + tang * side * (w / 2 + 0.14) + n * 0.05
                    trim.box((c.x, c.y, 1.33), (0.28, 0.2, 2.6), "trim", axes=(tang, n, up))
                c = wall_point(s, 0.5, 0.0, 2.6) + n * 0.05
                trim.box((c.x, c.y, 2.62), (w + 0.62, 0.22, 0.34), "trim", axes=(tang, n, up))
                c = polar(apothem(4.45) + 0.35, mid, 0)
                trim.box((c.x, c.y, 0.08), (1.5, 0.8, 0.24), "trim", axes=(tang, n, up))
    trim.finish(mats, parent=root)

    # --- floors with hatches ---------------------------------------------
    floors = Builder("LH_Floors", ["wood"])
    floors.disc(GEN_Z, GEN_TOP, R(GEN_Z) - WALL + 0.05, "wood")
    floors.disc(CTRL_Z, CTRL_TOP, R(CTRL_Z) - WALL + 0.05, "wood")
    floors.disc(LANT_Z + 0.002, LANT_TOP, LANTERN_R, "wood")
    floor_obj = floors.finish(mats, parent=root)
    for hatch, z0, z1 in ((HATCH_A, CTRL_Z - 0.1, CTRL_TOP + 0.1), (HATCH_B, LANT_Z - 0.1, LANT_TOP + 0.1)):
        c, d, t = hatch_frame(hatch)
        cut = Builder("cutter", ["wood"])
        cut.box((c.x, c.y, (z0 + z1) / 2), (HATCH_T, HATCH_D, z1 - z0), "wood", axes=(t, d, up))
        cutter = cut.finish(mats)
        mod = floor_obj.modifiers.new("Hatch", "BOOLEAN")
        mod.operation = "DIFFERENCE"
        mod.object = cutter
        bpy.context.view_layer.objects.active = floor_obj
        bpy.ops.object.modifier_apply(modifier="Hatch")
        bpy.data.objects.remove(cutter, do_unlink=True)
    # re-project floor UVs after the booleans
    bm = bmesh.new()
    bm.from_mesh(floor_obj.data)
    uv = bm.loops.layers.uv.active
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            if abs(f.normal.z) > 0.6:
                loop[uv].uv = (co.x / 2.0, co.y / 2.0)
    bm.to_mesh(floor_obj.data)
    bm.free()

    # --- ceiling joists ----------------------------------------------------
    beams = Builder("LH_Joists", ["beam"])
    joists(beams, CTRL_Z, apothem(R(CTRL_Z) - WALL), [HATCH_A], "beam")
    joists(beams, LANT_Z, apothem(R(LANT_Z) - WALL), [HATCH_B], "beam")
    beams.finish(mats, parent=root)

    # --- ironwork: window frames, railings, hatch guards -----------------
    iron = Builder("LH_Ironwork", ["iron"])
    glass = Builder("LH_Glass", ["glass"])
    wood = Builder("LH_Woodwork", ["shutter", "beam", "iron"])
    for s in range(SIDES):
        mid = side_mid(s)
        n = Vector((math.cos(mid), math.sin(mid), 0))
        a0 = WALL_ANGLE + SEG * s
        tang = (polar(1, a0 + SEG) - polar(1, a0)).normalized()
        for z0, z1, w, kind in openings[s]:
            h = z1 - z0
            zc = (z0 + z1) / 2
            if kind in ("gen_window", "control_window"):
                c = wall_point(s, 0.5, WALL * 0.55, zc)
                glass.box((c.x, c.y, zc), (w, 0.02, h), "glass", axes=(tang, n, up))
                f = 0.06
                for side in (-1, 1):
                    q = c + tang * side * (w / 2 - f / 2)
                    iron.box((q.x, q.y, zc), (f, 0.06, h), "iron", axes=(tang, n, up))
                for side in (-1, 1):
                    iron.box((c.x, c.y, zc + side * (h / 2 - f / 2)), (w, 0.06, f), "iron", axes=(tang, n, up))
                iron.box((c.x, c.y, zc), (0.03, 0.05, h), "iron", axes=(tang, n, up))
                iron.box((c.x, c.y, zc + (0.15 if kind == "control_window" else 0.0)), (w, 0.05, 0.03), "iron",
                         axes=(tang, n, up))
            if kind == "shutter":
                c = wall_point(s, 0.5, 0.07, zc)
                leaf = w / 2 - 0.006
                for side in (-1, 1):
                    lc = c + tang * side * (leaf / 2 + 0.003)
                    for plank in (-1, 1):
                        pc = lc + tang * plank * (leaf / 4)
                        wood.box((pc.x, pc.y, zc), (leaf / 2 - 0.006, 0.04, h - 0.02), "shutter", axes=(tang, n, up))
                    for bz in (-0.45, 0.45):
                        bc = lc + n * 0.025
                        wood.box((bc.x, bc.y, zc + bz), (leaf - 0.02, 0.02, 0.09), "shutter", axes=(tang, n, up))
                        hc = c + tang * side * (w / 2 - 0.1) + n * 0.038
                        wood.box((hc.x, hc.y, zc + bz), (0.2, 0.008, 0.035), "iron", axes=(tang, n, up))
            if kind == "door":
                c = wall_point(s, 0.5, 0.14, 1.32)
                for i in range(5):
                    off = (i - 2) * (w / 5)
                    pc = c + tang * off
                    wood.box((pc.x, pc.y, 1.32), (w / 5 - 0.008, 0.06, 2.24), "beam", axes=(tang, n, up))
                for bz in (0.55, 1.9):
                    bc = c + n * 0.035
                    wood.box((bc.x, bc.y, bz), (w - 0.06, 0.012, 0.06), "iron", axes=(tang, n, up))
                rc = c + tang * 0.35 + n * 0.05
                iron.cyl(rc + Vector((0, 0, 1.15)), rc + n * 0.02 + Vector((0, 0, 1.15)), 0.045, "iron", segs=10)
            if kind == "balcony_door":
                c = wall_point(s, 0.5, WALL / 2, zc)
                for side in (-1, 1):
                    q = c + tang * side * (w / 2 - 0.04)
                    wood.box((q.x, q.y, zc), (0.08, WALL + 0.04, h), "beam", axes=(tang, n, up))
                wood.box((c.x, c.y, z1 - 0.04), (w, WALL + 0.04, 0.08), "beam", axes=(tang, n, up))

    # balcony railing
    rail_r = BALCONY_R - 0.08
    corners = [polar(rail_r, WALL_ANGLE + SEG * i) for i in range(SIDES)]
    for i in range(SIDES):
        p0, p1 = corners[i], corners[(i + 1) % SIDES]
        for k in range(3):
            q = p0 + (p1 - p0) * (k / 3)
            iron.cyl(q + Vector((0, 0, CTRL_TOP)), q + Vector((0, 0, CTRL_TOP + 1.1)), 0.025, "iron", segs=8)
        for hz in (0.12, 0.55, 1.1):
            iron.cyl(p0 + Vector((0, 0, CTRL_TOP + hz)), p1 + Vector((0, 0, CTRL_TOP + hz)),
                     0.03 if hz > 1 else 0.018, "iron", segs=8)
    # gallery railing
    rail_r = GALLERY_R - 0.06
    corners = [polar(rail_r, WALL_ANGLE + SEG * i) for i in range(SIDES)]
    for i in range(SIDES):
        p0, p1 = corners[i], corners[(i + 1) % SIDES]
        for k in range(2):
            q = p0 + (p1 - p0) * (k / 2)
            iron.cyl(q + Vector((0, 0, LANT_TOP)), q + Vector((0, 0, LANT_TOP + 1.0)), 0.022, "iron", segs=8)
        for hz in (0.5, 1.0):
            iron.cyl(p0 + Vector((0, 0, LANT_TOP + hz)), p1 + Vector((0, 0, LANT_TOP + hz)), 0.022, "iron", segs=8)

    # hatch trims and guard rails (the ladder side faces the wall)
    for hatch, top in ((HATCH_A, CTRL_TOP), (HATCH_B, LANT_TOP)):
        c, d, t = hatch_frame(hatch)
        for side in (-1, 1):
            q = c + t * side * (HATCH_T / 2 + 0.025)
            iron.box((q.x, q.y, top + 0.006), (0.05, HATCH_D + 0.1, 0.012), "iron", axes=(t, d, up))
            q = c + d * side * (HATCH_D / 2 + 0.025)
            iron.box((q.x, q.y, top + 0.006), (HATCH_T, 0.05, 0.012), "iron", axes=(t, d, up))
        for side in (-1, 1):
            p0 = c + t * side * (HATCH_T / 2 + 0.05) - d * (HATCH_D / 2)
            p1 = c + t * side * (HATCH_T / 2 + 0.05) + d * (HATCH_D / 2)
            for p in (p0, p1):
                iron.cyl(p + Vector((0, 0, top)), p + Vector((0, 0, top + 1.0)), 0.022, "iron", segs=8)
            for hz in (0.5, 1.0):
                iron.cyl(p0 + Vector((0, 0, top + hz)), p1 + Vector((0, 0, top + hz)), 0.022, "iron", segs=8)
        # room side: closed too (the ladder side stays open; the player teleports)
        p0 = c - t * (HATCH_T / 2 + 0.05) - d * (HATCH_D / 2)
        p1 = c + t * (HATCH_T / 2 + 0.05) - d * (HATCH_D / 2)
        for hz in (0.5, 1.0):
            iron.cyl(p0 + Vector((0, 0, top + hz)), p1 + Vector((0, 0, top + hz)), 0.022, "iron", segs=8)

    # generator exhaust: up the wall and out through it
    gmid = EXHAUST_ANGLE
    gn = Vector((math.cos(gmid), math.sin(gmid), 0))
    inlet_z, bend_z = EXHAUST_Z, GEN_TOP + 2.05
    r_in = EXHAUST_R
    r_out = apothem(R(bend_z)) / math.cos(gmid - side_mid(GEN_SIDE)) + 0.30
    ex = Builder("LH_Exhaust", ["iron"])
    p_in = polar(r_in, gmid, inlet_z)
    p_bend = polar(r_in, gmid, bend_z)
    p_out = polar(r_out, gmid, bend_z)
    ex.cyl(p_in, p_bend, 0.045, "iron", segs=10)
    ex.cyl(p_in - Vector((0, 0, 0.02)), p_in + Vector((0, 0, 0.02)), 0.075, "iron", segs=10)
    ex.cyl(p_bend - gn * 0.045, p_out, 0.045, "iron", segs=10)
    ex.cyl(p_out + gn * 0.045 + Vector((0, 0, 0.0)), p_out + Vector((0, 0, -0.25)) + gn * 0.0, 0.045, "iron", segs=10)
    ex.cyl(p_out + Vector((0, 0, -0.22)), p_out + Vector((0, 0, -0.30)), 0.07, "iron", segs=10)
    wall_n = Vector((math.cos(side_mid(GEN_SIDE)), math.sin(side_mid(GEN_SIDE)), 0))
    plate = polar((apothem(R(bend_z) - WALL) - 0.005) / math.cos(gmid - side_mid(GEN_SIDE)), gmid, bend_z)
    ex.box(plate, (0.22, 0.01, 0.22), "iron", axes=(Vector((-wall_n.y, wall_n.x, 0)), wall_n, up))
    ex.finish(mats, parent=root)
    empty("Exhaust_Inlet", p_in, root)
    empty("Exhaust_Outlet", p_out + Vector((0, 0, -0.32)), root)
    empty("Spot_Generator", polar(apothem(R(GEN_TOP) - WALL) - 0.95, gmid, GEN_TOP), root)
    empty("Spot_FuelDrum", polar(apothem(R(GEN_TOP) - WALL) - 0.75, side_mid(DRUM_SIDE), GEN_TOP), root)

    # generator room lamp mounts: the game's ceiling_light prefab goes here, on the
    # underside of the control floor, between two joists
    for i, a in enumerate((side_mid(7) + 0.35, side_mid(3) - 0.35)):
        p = polar(1.15, a, 0)
        empty("Lamp_Gen_%d" % (i + 1), (p.x, p.y, CTRL_Z), root)

    iron.finish(mats, parent=root)
    glass_lantern(glass)
    glass.finish(mats, parent=root)
    wood.finish(mats, parent=root)

    # --- lantern -----------------------------------------------------------
    lantern = Builder("LH_Lantern", ["iron", "roof"])
    knee_top = LANT_TOP + 0.55
    lantern.ring(LANT_TOP, knee_top, LANTERN_R - 0.12, LANTERN_R, "iron")
    glass_top = LANT_TOP + 2.88
    for i in range(SIDES):
        a = WALL_ANGLE + SEG * i
        c = polar(LANTERN_R - 0.04, a)
        lantern.box((c.x, c.y, (knee_top + glass_top) / 2), (0.09, 0.09, glass_top - knee_top), "iron",
                    axes=(Vector((-math.sin(a), math.cos(a), 0)), Vector((math.cos(a), math.sin(a), 0)), up))
    lantern.ring(knee_top - 0.02, knee_top + 0.06, LANTERN_R - 0.1, LANTERN_R + 0.02, "iron")
    lantern.ring(LANT_TOP + 1.75, LANT_TOP + 1.80, LANTERN_R - 0.08, LANTERN_R - 0.01, "iron")
    lantern.ring(glass_top, glass_top + 0.14, LANTERN_R - 0.1, LANTERN_R + 0.04, "iron")
    lantern.disc(glass_top + 0.12, glass_top + 0.16, LANTERN_R - 0.05, "iron")
    roof_z = glass_top + 0.14
    lantern.ring(roof_z, roof_z + 0.16, LANTERN_R - 0.02, LANTERN_R + 0.3, "roof")
    lantern.disc(roof_z + 0.16, roof_z + 2.0, LANTERN_R + 0.26, "roof", r1=0.26)
    for i in range(SIDES):
        a = WALL_ANGLE + SEG * i
        lantern.cyl(polar(LANTERN_R + 0.27, a, roof_z + 0.18), polar(0.27, a, roof_z + 2.0), 0.03, "iron", segs=6)
    lantern.cyl(Vector((0, 0, roof_z + 1.98)), Vector((0, 0, roof_z + 2.2)), 0.12, "roof", segs=10)
    lantern.sphere((0, 0, roof_z + 2.42), 0.24, "roof", seg=14, rings=10)
    lantern.cyl(Vector((0, 0, roof_z + 2.6)), Vector((0, 0, roof_z + 3.5)), 0.015, "iron", segs=6)
    lantern.finish(mats, parent=root)

    # --- ladders, signs, anchors -----------------------------------------
    for tag, hatch, bottom, top in (("A", HATCH_A, GEN_TOP, CTRL_TOP), ("B", HATCH_B, CTRL_TOP, LANT_TOP)):
        c, d, t = hatch_frame(hatch)
        base = c + d * LADDER_OFFSET
        ladder("LH_Ladder_" + tag, base, d, t, bottom, top + 1.05, top - 0.05, mats, root)
        sign("LH_Sign_%s_Up" % tag, base + t * 0.40 - d * 0.02 + Vector((0, 0, bottom + 1.25)), -d, -t, True, mats, root)
        if tag == "A":
            post = c + t * (HATCH_T / 2 + 0.05) - d * (HATCH_D / 2) - d * 0.03
            sign("LH_Sign_A_Down", Vector((post.x, post.y, top + 0.95)), -d, -t, False, mats, root)
        else:
            # The lens leaves no room in front of this hatch: one plaque on each
            # side rail instead, facing the walkway from both directions.
            for name, out in (("LH_Sign_B_Down", t), ("LH_Sign_B_Down_2", -t)):
                q = c + out * (HATCH_T / 2 + 0.05 + 0.036)
                sign(name, Vector((q.x, q.y, top + 1.0)), out, Vector((-out.y, out.x, 0)), False, mats, root,
                     scale=1.25, tilt=math.radians(20))
        empty("Hatch_" + tag, (c.x, c.y, top), root)
        stand = c - d * 0.75
        if tag == "A":
            empty("Anchor_A_Bottom", (stand.x, stand.y, bottom), root)
            empty("Anchor_A_Top", (stand.x, stand.y, top), root)
        else:
            low = c - d * 0.55
            empty("Anchor_B_Bottom", (low.x, low.y, bottom), root)
            side = polar(1.55, hatch[0] + math.radians(38), top)
            empty("Anchor_B_Top", side, root)

    # flat shading except where a primitive asked for smooth
    bpy.ops.wm.save_as_mainfile(filepath=OUT_BLEND)
    for o in scene.objects:
        o.select_set(True)
    os.makedirs(os.path.dirname(OUT_FBX), exist_ok=True)
    bpy.ops.export_scene.fbx(filepath=OUT_FBX, use_selection=False, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_UNITS", use_mesh_modifiers=True,
                             object_types={"MESH", "EMPTY"}, add_leaf_bones=False,
                             mesh_smooth_type="FACE", path_mode="STRIP")
    render_previews(scene)


def glass_lantern(glass):
    up = Vector((0, 0, 1))
    knee_top = LANT_TOP + 0.55
    glass_top = LANT_TOP + 2.88
    width = 2 * LANTERN_R * math.sin(SEG / 2) - 0.1
    for s in range(SIDES):
        mid = side_mid(s)
        n = Vector((math.cos(mid), math.sin(mid), 0))
        c = polar(apothem(LANTERN_R) - 0.03, mid)
        glass.box((c.x, c.y, (knee_top + glass_top) / 2), (width, 0.02, glass_top - knee_top), "glass",
                  axes=(Vector((-n.y, n.x, 0)), n, up))


def render_previews(scene):
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    world = bpy.data.worlds.new("W")
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.42, 0.45, 0.5, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.9
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 3.5
    sun.rotation_euler = (math.radians(55), 0, math.radians(-35))
    scene.collection.objects.link(sun)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1100, 900

    def shot(name, loc, target, lens=35, hide=()):
        for o in scene.objects:
            o.hide_render = o.name in hide
        cam.location = loc
        cam.data.lens = lens
        cam.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(PREVIEW_DIR, name + ".png")
        bpy.ops.render.render(write_still=True)

    shot("lh_exterior", (22, -26, 12), (0, 0, 8), 40)
    shot("lh_top", (9, -9, 15.5), (0, 0, 12.5), 30)
    # interior cutaways: hide the tower shell and trim, look in from outside
    lamp = bpy.data.objects.new("Fill", bpy.data.lights.new("Fill", "POINT"))
    lamp.data.energy = 600
    lamp.location = (0, 0, 9.4)
    scene.collection.objects.link(lamp)
    hide = ("LH_Tower", "LH_Trim", "LH_Glass", "LH_Woodwork")
    shot("lh_cut_generator", (7.5, -7.5, 9.6), (0, 0.4, 8.1), 24, hide)
    lamp.location = (0, 0, 12.4)
    shot("lh_cut_control", (7.5, -7.5, 12.6), (0, 0.4, 11.2), 24, hide)
    lamp.location = (0, 0, 15.2)
    shot("lh_cut_lantern", (6.0, -6.0, 16.2), (0, 0.4, 14.0), 26, hide)


build()
print("DONE")
