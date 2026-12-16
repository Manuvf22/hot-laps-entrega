"""Equipa al piloto (hombre y mujer): arnés de 6 puntos, collar HANS, puños de guante, caña de las botas y costuras del
buzo como mapa de normales. Parte de Tools/modelos/piloto/base/*.fbx (los modelos sin equipar) y escribe sobre
Assets/Resources/Pilot, sin tocar el esqueleto ni los nombres de huesos.

  blender -b --factory-startup --python Tools/prepare_pilot_blender.py
"""
import math
import os

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
BASE = os.path.join(ROOT, "Tools", "modelos", "piloto", "base")
OUT = os.path.join(ROOT, "Assets", "Resources", "Pilot")


def mesh(name):
    return next(o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith(name))


class Surface:
    """Las mallas sobre las que se apoya una pieza, con los pesos de cada vértice."""

    def __init__(self, *objects):
        self.points, self.faces, self.weights = [], [], []
        for o in objects:
            start = len(self.points)
            names = [g.name for g in o.vertex_groups]
            for v in o.data.vertices:
                self.points.append(o.matrix_world @ v.co)
                self.weights.append({names[g.group]: g.weight for g in v.groups if g.weight > 0})
            self.faces += [[start + i for i in p.vertices] for p in o.data.polygons]
        self.tree = BVHTree.FromPolygons(self.points, self.faces)

    def ray(self, origin, direction):
        hit, normal, face, _ = self.tree.ray_cast(Vector(origin), Vector(direction))
        return (hit, normal if normal.dot(Vector(direction)) < 0 else -normal) if hit else None

    def weights_at(self, point):
        _, _, face, _ = self.tree.find_nearest(point)
        i = min(self.faces[face], key=lambda k: (self.points[k] - point).length_squared)
        return self.weights[i]


def skinned(name, verts, faces, weights, material, armature):
    data = bpy.data.meshes.new(name)
    data.from_pydata(verts, [], faces)
    data.materials.append(bpy.data.materials.get(material) or bpy.data.materials.new(material))
    for p in data.polygons:
        p.use_smooth = False
    o = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(o)
    for i, w in enumerate(weights):
        total = sum(w.values()) or 1.0
        for bone, value in w.items():
            group = o.vertex_groups.get(bone) or o.vertex_groups.new(name=bone)
            group.add([i], value / total, "REPLACE")
    o.parent = armature
    o.modifiers.new("Armature", "ARMATURE").object = armature
    bm = bmesh.new()
    bm.from_mesh(data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(data)
    bm.free()
    return o


class Builder:
    def __init__(self):
        self.verts, self.faces, self.weights = [], [], []

    def add(self, verts, faces, weights):
        start = len(self.verts)
        self.verts += verts
        self.weights += weights
        self.faces += [[start + i for i in f] for f in faces]

    def strap(self, surface, path, width, lift, thickness=0.004, step=0.018):
        """Cinta apoyada sobre el cuerpo. path: (origen del rayo, dirección) de cada punto guía."""
        samples = []
        for (o0, d0), (o1, d1) in zip(path, path[1:]):
            o0, d0, o1, d1 = Vector(o0), Vector(d0), Vector(o1), Vector(d1)
            n = max(1, int((o1 - o0).length / step))
            for k in range(n):
                samples.append((o0.lerp(o1, k / n), d0.lerp(d1, k / n).normalized()))
        samples.append((Vector(path[-1][0]), Vector(path[-1][1]).normalized()))
        line = []
        for origin, direction in samples:
            hit = surface.ray(origin, direction)
            if hit:
                line.append((hit[0] - direction * lift, -direction, surface.weights_at(hit[0])))
        if len(line) < 2:
            return
        # Suavizado: la cinta queda tensa, no copia cada arruga
        for _ in range(3):
            line = [line[0]] + [((line[i - 1][0] + line[i][0] * 2 + line[i + 1][0]) / 4, line[i][1], line[i][2])
                                for i in range(1, len(line) - 1)] + [line[-1]]
        verts, faces, weights = [], [], []
        for i, (p, out, w) in enumerate(line):
            along = (line[min(i + 1, len(line) - 1)][0] - line[max(i - 1, 0)][0]).normalized()
            side = along.cross(out).normalized() * width / 2
            # La mitad de cada borde también se apoya en la superficie
            for offset, up in ((-side, 0), (side, 0), (side, thickness), (-side, thickness)):
                q = p + offset
                hit = surface.ray(q + out * 0.06, -out)
                if hit and abs((hit[0] - p).dot(out)) < 0.035:
                    q = hit[0] + out * max(lift, (p - hit[0]).dot(out))
                verts.append(q + out * up)
                weights.append(w)
        for i in range(len(line) - 1):
            a, b = i * 4, i * 4 + 4
            for k in range(4):
                faces.append([a + k, a + (k + 1) % 4, b + (k + 1) % 4, b + k])
        faces += [[0, 1, 2, 3], [(len(line) - 1) * 4 + k for k in (3, 2, 1, 0)]]
        self.add(verts, faces, weights)

    def tube(self, surface, start, end, lift, rings=5, sides=18, flare=0.0, max_radius=0.09):
        """Manga cerrada alrededor de un miembro, entre dos puntos de su eje (puños y cañas)."""
        start, end = Vector(start), Vector(end)
        axis = (end - start).normalized()
        u = axis.orthogonal().normalized()
        v = axis.cross(u)
        verts, faces, weights = [], [], []
        for r in range(rings):
            t = r / (rings - 1)
            c = start.lerp(end, t)
            radii = []
            for s in range(sides):
                d = u * math.cos(s * 2 * math.pi / sides) + v * math.sin(s * 2 * math.pi / sides)
                hit = surface.tree.ray_cast(c, d, max_radius)
                radii.append(hit[3] if hit[0] else None)
            known = sorted(x for x in radii if x)
            middle = known[len(known) // 2] if known else 0.035
            for s in range(sides):
                d = u * math.cos(s * 2 * math.pi / sides) + v * math.sin(s * 2 * math.pi / sides)
                radius = max(radii[s] or middle, middle * 0.9) + lift + flare * t
                p = c + d * radius
                verts.append(p)
                weights.append(surface.weights_at(c + d * (radius - lift)))
        for r in range(rings - 1):
            for s in range(sides):
                a, b = r * sides + s, r * sides + (s + 1) % sides
                faces.append([a, b, b + sides, a + sides])
        self.add(verts, faces, weights)


def slim(o, amount):
    """Menos relleno de motociclista: la tela se acerca al cuerpo, sin mover los bordes abiertos."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.normal_update()
    border = {v.index for e in bm.edges if e.is_boundary for v in e.verts}
    near = set(border)
    for e in bm.edges:
        if e.verts[0].index in border or e.verts[1].index in border:
            near.update(v.index for v in e.verts)
    for v in bm.verts:
        k = 0.0 if v.index in border else 0.5 if v.index in near else 1.0
        v.co -= v.normal * amount * k
    bm.to_mesh(o.data)
    bm.free()


def flatten_knees(o, bone):
    """Sin rodilleras de moto: en la zona de la rodilla la pierna no sobresale de lo que mide arriba y abajo."""
    for side in ("Left", "Right"):
        hip, knee, foot = bone[side + "UpLeg"], bone[side + "Leg"], bone[side + "Foot"]

        def polar(co):
            a, b = (hip, knee) if co.z > knee.z else (knee, foot)
            axis = a.lerp(b, (co.z - a.z) / (b.z - a.z))
            return axis, co - axis

        leg = [v for v in o.data.vertices if (v.co.x > 0) == (knee.x > 0)]
        ring = sorted(polar(o.matrix_world @ v.co)[1].length for v in leg if 0.16 < abs((o.matrix_world @ v.co).z - knee.z) < 0.24)
        limit = ring[int(len(ring) * 0.6)] * 1.04
        world = o.matrix_world.inverted()
        for v in leg:
            co = o.matrix_world @ v.co
            if abs(co.z - knee.z) < 0.17:
                axis, out = polar(co)
                if out.length > limit:
                    v.co = world @ (axis + out * (limit / out.length))


def equip(armature, female):
    bone = {b.name: armature.matrix_world @ b.head_local for b in armature.data.bones}
    top, bottom, shoes, skin = mesh("Wolf3D_Outfit_Top"), mesh("Wolf3D_Outfit_Bottom"), mesh("Wolf3D_Outfit_Footwear"), mesh("Wolf3D_Body")
    if not female:
        slim(top, 0.009)
        slim(bottom, 0.005)
        flatten_knees(bottom, bone)
    torso = Surface(top, bottom)
    hips, neck, shoulder = bone["Hips"].z, bone["Neck"].z, bone["LeftShoulder"].z

    front, back, down = (0, 1, 0), (0, -1, 0), (0, 0, -1)
    f = lambda x, z: ((x, -0.6, z), front)
    b = lambda x, z: ((x, 0.6, z), back)
    d = lambda x, y: ((x, y, neck + 0.35), down)

    belts = Builder()
    buckle_z = hips + 0.075
    for s in (-1, 1):
        # Hombros: de la espalda, por encima del HANS, a la hebilla
        belts.strap(torso, [b(s * 0.085, shoulder - 0.16), b(s * 0.085, shoulder - 0.04), d(s * 0.085, 0.045),
                            d(s * 0.082, -0.005), f(s * 0.08, shoulder - 0.05), f(s * 0.065, shoulder - 0.2),
                            f(s * 0.03, buckle_z + 0.03)], 0.062, 0.025)
        # Abdominales
        belts.strap(torso, [((s * 0.24, -0.02, hips + 0.04), (-s, 0, 0)), ((s * 0.22, -0.2, hips + 0.05), (-s, 0.9, 0)),
                            f(s * 0.09, buckle_z - 0.005), f(s * 0.035, buckle_z)], 0.06, 0.009)
        # Entrepierna (5.º y 6.º punto)
        belts.strap(torso, [f(s * 0.028, buckle_z - 0.02), f(s * 0.045, hips - 0.03), f(s * 0.06, hips - 0.1)], 0.038, 0.008)
    skinned("Harness", belts.verts, belts.faces, belts.weights, "Harness", armature)

    hit = torso.ray((0, -0.6, buckle_z), front)
    center = hit[0] + Vector((0, -0.022, 0))
    verts, faces = [], []
    n = 20
    for depth, radius in ((0.0, 0.046), (0.016, 0.042)):
        verts += [center + Vector((math.cos(i * 2 * math.pi / n) * radius, -depth, math.sin(i * 2 * math.pi / n) * radius)) for i in range(n)]
    faces += [[i, (i + 1) % n, (i + 1) % n + n, i + n] for i in range(n)]
    faces += [list(range(n, 2 * n))]
    skinned("Buckle", verts, faces, [torso.weights_at(center)] * len(verts), "Buckle", armature)

    hans = Builder()
    for s in (-1, 1):
        hans.strap(torso, [d(s * 0.062, 0.075), d(s * 0.075, 0.035), d(s * 0.078, -0.01), f(s * 0.075, shoulder - 0.07),
                           f(s * 0.06, shoulder - 0.15)], 0.05, 0.005, thickness=0.008)
    # Collar rígido detrás del cuello: arco alto que une las dos patas
    weights = torso.weights_at(Vector((0, 0.09, neck - 0.01)))
    arc, faces, m = [], [], 14
    cy = bone["Neck"].y
    for i in range(m + 1):
        a = -0.25 + (math.pi + 0.5) * i / m      # de un hombro al otro por detrás
        x, y = math.cos(a) * 0.082, cy + math.sin(a) * 0.08
        high = 0.045 + 0.04 * max(0.0, math.sin(a))
        for dx, dz in ((1.0, -0.02), (1.14, -0.02), (1.14, high), (1.0, high)):
            arc.append(Vector((x * dx, cy + (y - cy) * dx, neck - 0.005 + dz)))
    for i in range(m):
        k = i * 4
        faces += [[k + j, k + (j + 1) % 4, k + 4 + (j + 1) % 4, k + 4 + j] for j in range(4)]
    faces += [[0, 1, 2, 3], [m * 4 + j for j in (3, 2, 1, 0)]]
    hans.add(arc, faces, [weights] * len(arc))
    skinned("Hans", hans.verts, hans.faces, hans.weights, "Hans", armature)

    cuffs, boots = Builder(), Builder()
    hand_surface, leg_surface = Surface(skin, top), Surface(bottom, shoes)
    for side in ("Left", "Right"):
        wrist, elbow = bone[side + "Hand"], bone[side + "ForeArm"]
        along = (elbow - wrist).normalized()
        cuffs.tube(hand_surface, wrist - along * 0.012, wrist + along * 0.085, 0.004, flare=0.006, max_radius=0.07)
        foot, knee = bone[side + "Foot"], bone[side + "Leg"]
        up = (knee - foot).normalized()
        boots.tube(leg_surface, foot - up * 0.035, foot + up * 0.13, 0.005, rings=6, flare=0.003)
    skinned("GloveCuffs", cuffs.verts, cuffs.faces, cuffs.weights, "GloveCuff", armature)
    skinned("BootShafts", boots.verts, boots.faces, boots.weights, "Boot", armature)


# ---------- Costuras ----------

def seam_height(p, bone, is_top):
    """Altura (m) del relieve en cada punto del buzo: surcos de costura con puntadas a los lados."""
    hips, shoulder, knee = bone["Hips"].z, bone["LeftShoulder"].z, bone["LeftLeg"].z
    x, y, z = p[:, 0], p[:, 1], p[:, 2]
    ax = np.abs(x)
    far = np.full(len(p), 1.0)
    seams = []   # (distancia, coordenada a lo largo)

    def seam(dist, along, mask):
        seams.append((np.where(mask, np.abs(dist), far), along))

    if is_top:
        torso = ax < 0.17
        seam(x, z, torso & (y < 0))                                              # cierre del frente
        seam(ax - 0.11 - 0.05 * np.clip((z - hips) / 0.45, 0, 1), z, torso & (z < shoulder - 0.08))   # paneles laterales
        seam(z - (hips + 0.11), x, ax < 0.2)                                     # cintura
        seam(z - (hips + 0.145), x, ax < 0.2)
        seam(z - (shoulder - 0.13) + 0.25 * ax, x, torso)                        # canesú
        a, b = np.array(bone["LeftArm"]), np.array(bone["LeftForeArm"])
        q = np.stack([ax, y, z], 1)
        t = np.clip(((q - a) @ (b - a)) / ((b - a) @ (b - a)), 0, 1)
        d = q - (a + t[:, None] * (b - a))
        arm = ax > 0.14
        seam(d[:, 1], z, arm)                                                     # costura a lo largo del brazo
        seam(np.linalg.norm(q - a, axis=1) - 0.085, z + y, ax > 0.1)              # sisa
    else:
        seam(x, z, z > hips - 0.12)
        lx = np.abs(ax - (bone["LeftUpLeg"].x + (bone["LeftFoot"].x - bone["LeftUpLeg"].x) * np.clip((hips - z) / (hips - bone["LeftFoot"].z), 0, 1)))
        seam(lx, z, (y < 0) & (z < hips - 0.1))                                  # raya del frente de cada pierna
        seam(z - (knee + 0.085), x, np.ones(len(p), bool))                        # rodilleras
        seam(z - (knee - 0.085), x, np.ones(len(p), bool))
        seam(y - 0.0, z, (z < hips - 0.05) & (ax > 0.14))                         # costado
    height = np.zeros(len(p))
    for dist, along in seams:
        groove = -0.0022 * np.exp(-(dist / 0.0035) ** 2)
        padding = 0.0012 * np.exp(-((dist - 0.010) / 0.0045) ** 2)
        stitch = 0.0009 * np.exp(-((dist - 0.0065) / 0.0016) ** 2) * (np.sin(along * 2 * math.pi / 0.009) > 0)
        h = groove + padding + stitch
        height = np.where(np.abs(h) > np.abs(height), h, height)
    return height


def bake_seams(o, bone, is_top, base_normal, path, size=1024):
    data = o.data
    data.calc_loop_triangles()
    uv = data.uv_layers.active.data
    pos = np.zeros((size, size, 3))
    covered = np.zeros((size, size), bool)
    scale = np.zeros((size, size, 2))        # m por píxel en u y en v
    for tri in data.loop_triangles:
        t = np.array([uv[i].uv for i in tri.loops]) % 1.0 * size
        q = np.array([o.matrix_world @ data.vertices[i].co for i in tri.vertices])
        lo = np.maximum(np.floor(t.min(0) - 1).astype(int), 0)
        hi = np.minimum(np.ceil(t.max(0) + 1).astype(int), size - 1)
        if (hi - lo).max() > size / 2:
            continue
        gx, gy = np.meshgrid(np.arange(lo[0], hi[0] + 1) + 0.5, np.arange(lo[1], hi[1] + 1) + 0.5)
        m = np.array([t[1] - t[0], t[2] - t[0]]).T
        det = np.linalg.det(m)
        if abs(det) < 1e-9:
            continue
        inv = np.linalg.inv(m)
        rel = np.stack([gx - t[0][0], gy - t[0][1]], -1) @ inv.T
        u, v = rel[..., 0], rel[..., 1]
        inside = (u >= -0.03) & (v >= -0.03) & (u + v <= 1.03)
        ix, iy = (gx - 0.5).astype(int)[inside], (gy - 0.5).astype(int)[inside]
        pos[iy, ix] = q[0] + u[inside, None] * (q[1] - q[0]) + v[inside, None] * (q[2] - q[0])
        covered[iy, ix] = True
        jac = np.array([q[1] - q[0], q[2] - q[0]]).T @ inv     # d posición / d píxel
        scale[iy, ix] = np.linalg.norm(jac, axis=0)

    height = np.zeros((size, size))
    height[covered] = seam_height(pos[covered], bone, is_top)
    gu = np.zeros_like(height)
    gv = np.zeros_like(height)
    gu[:, 1:-1] = (height[:, 2:] - height[:, :-2]) / 2
    gv[1:-1] = (height[2:] - height[:-2]) / 2
    inner = covered.copy()
    inner[1:-1, 1:-1] &= covered[2:, 1:-1] & covered[:-2, 1:-1] & covered[1:-1, 2:] & covered[1:-1, :-2]
    step = np.maximum(scale, 2e-4)
    nx = np.where(inner, -np.clip(gu / step[..., 0], -1.2, 1.2), 0)
    ny = np.where(inner, -np.clip(gv / step[..., 1], -1.2, 1.2), 0)

    base = bpy.data.images.load(base_normal)
    base.colorspace_settings.name = "Non-Color"
    base.scale(size, size)
    pixels = np.array(base.pixels[:], np.float32).reshape(size, size, 4)    # fila 0 = v 0
    n = pixels[..., :3] * 2 - 1
    n[..., 0] += nx
    n[..., 1] += ny
    n /= np.linalg.norm(n, axis=2, keepdims=True)
    pixels[..., :3] = n * 0.5 + 0.5
    pixels[..., 3] = 1
    out = bpy.data.images.new("seams", size, size, alpha=True)
    out.colorspace_settings.name = "Non-Color"
    out.pixels = pixels.ravel()
    out.filepath_raw = path
    out.file_format = "JPEG"
    out.save()


def find(folder, *needles):
    return next(os.path.join(folder, f) for f in sorted(os.listdir(folder))
                if f.endswith("-N.jpg") and all(n in f for n in needles))


for name, female in (("Man", False), ("Woman", True)):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=os.path.join(BASE, name + ".fbx"))
    armature = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    bone = {b.name: armature.matrix_world @ b.head_local for b in armature.data.bones}
    folder = os.path.join(OUT, name)
    for part, is_top in (("top", True), ("bottom", False)):
        o = mesh("Wolf3D_Outfit_" + part.title())
        bake_seams(o, bone, is_top, find(folder, "outfit", part), os.path.join(folder, f"seams_{part}-N.jpg"))
    equip(armature, female)
    bpy.ops.export_scene.fbx(filepath=os.path.join(folder, name + ".fbx"), object_types={"ARMATURE", "MESH"},
                             add_leaf_bones=False, bake_anim=False, apply_scale_options="FBX_SCALE_ALL",
                             mesh_smooth_type="FACE", path_mode="STRIP")
    print("LISTO", name, {o.name: len(o.data.vertices) for o in bpy.data.objects if o.type == "MESH" and not o.name.startswith("Wolf")})
