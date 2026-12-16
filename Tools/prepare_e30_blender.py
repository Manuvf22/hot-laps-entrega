# Prepara el modelo del E30 (Fase 9i). Uso:
# blender -b --factory-startup --python Tools/prepare_e30_blender.py -- "<glb>" "<salida>/E30.fbx" '{"Interior":0.4,"Coloured":0.3,"Paint":1.0,"GrilleNoAlpha":0.25,"_wheel":0.4}'
import bpy, bmesh, sys, os, json
from mathutils import Vector, Matrix
args = sys.argv[sys.argv.index("--")+1:]
glb, out_fbx, ratios_json = args[0], args[1], args[2] if len(args) > 2 else "{}"
ratios = json.loads(ratios_json)
WHEELBASE = 2.562
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=glb)
objs = list(bpy.data.objects)

def wheel_of(o):
    p = o
    while p:
        for k in ("Front L", "Front R", "Rear L", "Rear R"):
            if p.name == "3DWheel " + k: return k
        p = p.parent
    return None

meshes = [o for o in objs if o.type == 'MESH']
groups = {}
for o in meshes:
    if "Engine_Geo" in o.name: groups.setdefault("_delete", []).append(o); continue
    w = wheel_of(o)
    groups.setdefault(w or "Body", []).append(o)

# Aplanar: matriz de mundo dentro de la malla, sin padres
bpy.context.view_layer.update()
for o in meshes:
    mw = o.matrix_world.copy()
    o.parent = None
    o.matrix_world = mw
bpy.context.view_layer.update()
for o in meshes:
    if o.data.users > 1: o.data = o.data.copy()
    o.data.transform(o.matrix_world)
    o.matrix_world = Matrix.Identity(4)
for o in objs:
    if o.type != 'MESH': bpy.data.objects.remove(o, do_unlink=True)
for o in groups.get("_delete", []): bpy.data.objects.remove(o, do_unlink=True)

def join(lst, name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in lst: o.select_set(True)
    bpy.context.view_layer.objects.active = lst[0]
    if len(lst) > 1: bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name; o.data.name = name
    return o

def center(o):
    vs = [v.co for v in o.data.vertices]
    mn = Vector([min(v[i] for v in vs) for i in range(3)]); mx = Vector([max(v[i] for v in vs) for i in range(3)])
    return (mn + mx) / 2, mn, mx

names = {"Front L": "Wheel_FL", "Front R": "Wheel_FR", "Rear L": "Wheel_RL", "Rear R": "Wheel_RR"}
wheels = {names[k]: join(groups[k], names[k]) for k in names}
body = join(groups["Body"], "Body")

# Ejes: el largo es el eje con mayor distancia entre ejes delantero y trasero
cf = (center(wheels["Wheel_FL"])[0] + center(wheels["Wheel_FR"])[0]) / 2
cr = (center(wheels["Wheel_RL"])[0] + center(wheels["Wheel_RR"])[0]) / 2
d = cf - cr
print("RAW front-rear", tuple(round(x, 4) for x in d))
ax = max(range(3), key=lambda i: abs(d[i]))
s = WHEELBASE / abs(d[ax])
# Rotación que lleva el frente a -Y (Blender) y arriba a +Z
fwd = Vector([0, 0, 0]); fwd[ax] = 1 if d[ax] > 0 else -1
up = Vector((0, 0, 1))
right = fwd.cross(up)
R = Matrix((-right, -fwd, up)).to_4x4()   # filas x, y, z; det = +1 (sin espejar): frente -Y, derecha -X
mid = (cf + cr) / 2
for o in [body] + list(wheels.values()):
    o.data.transform(Matrix.Translation(-mid))
    o.data.transform(R)
    o.data.transform(Matrix.Scale(s, 4))
# Piso: el punto más bajo de las ruedas
low = min(center(w)[1].z for w in wheels.values())
for o in [body] + list(wheels.values()):
    o.data.transform(Matrix.Translation((0, 0, -low)))
# Centro lateral: promedio de las ruedas
cx = sum(center(w)[0].x for w in wheels.values()) / 4
for o in [body] + list(wheels.values()):
    o.data.transform(Matrix.Translation((-cx, 0, 0)))
# Pivote de cada rueda en su centro
for n, w in wheels.items():
    c = center(w)[0]
    w.data.transform(Matrix.Translation(-c))
    w.location = c
    print("WHEEL", n, tuple(round(x, 3) for x in c), "radius", round((center(w)[2].z - center(w)[1].z) / 2, 4),
          "width", round(center(w)[2].x - center(w)[1].x, 3))

# Separar Body por material y diezmar cada pieza
bpy.ops.object.select_all(action='DESELECT')
body.select_set(True); bpy.context.view_layer.objects.active = body
bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.separate(type='MATERIAL'); bpy.ops.object.mode_set(mode='OBJECT')
parts = [o for o in bpy.data.objects if o.type == 'MESH' and o.name.startswith("Body")]

def tris(o): return sum(len(p.vertices) - 2 for p in o.data.polygons)
def decimate(o, r):
    if r >= 0.999: return
    m = o.modifiers.new("dec", 'DECIMATE'); m.ratio = r; m.use_collapse_triangulate = True
    bpy.context.view_layer.objects.active = o
    bpy.ops.object.modifier_apply(modifier=m.name)

for o in parts:
    key = o.data.materials[0].name if o.data.materials else ""
    r = 1.0
    for k, v in ratios.items():
        if k in key: r = v
    decimate(o, r)
for w in wheels.values(): decimate(w, ratios.get("_wheel", 1.0))

# Faros: la capa emisiva se parte en adelante (faros) y atrás (pilotos) por la posición de cada cara
for o in parts:
    mat = o.data.materials[0] if o.data.materials else None
    if mat and "LightEmissive" in mat.name:
        clear = mat.copy(); clear.name = "E30_LightClear"
        mat.name = "E30_LightRear"
        o.data.materials.append(clear)
        for p in o.data.polygons:
            if p.center.y < 0: p.material_index = 1   # -Y es el frente
for o in parts:
    mat = o.data.materials[0] if o.data.materials else None
    if mat and mat.name == "red_glass": mat.name = "E30_TailGlass"

body = join(parts, "Body")

# Volante: las piezas sueltas del interior con centro a menos de 0,1 m del aro (medido en este espacio: x = +0,335,
# y = −0,32, z = 0,80; −Y es el frente) y de menos de 0,42 m. Va a su propio objeto con el pivote en el centro
# y el eje Z local en la columna (normal del aro = autovector de menor varianza de sus vértices).
import numpy as np
WHEEL_C = Vector((0.335, -0.32, 0.80))
bm = bmesh.new(); bm.from_mesh(body.data); bm.faces.ensure_lookup_table()
seen = set(); pick = []
for f in bm.faces:
    if f.index in seen: continue
    stack = [f]; comp = []; seen.add(f.index)
    while stack:
        g = stack.pop(); comp.append(g)
        for e in g.edges:
            for h in e.link_faces:
                if h.index not in seen: seen.add(h.index); stack.append(h)
    vs = {v for g in comp for v in g.verts}
    mn = Vector([min(v.co[i] for v in vs) for i in range(3)]); mx = Vector([max(v.co[i] for v in vs) for i in range(3)])
    if ((mn + mx) / 2 - WHEEL_C).length < 0.1 and max(mx - mn) < 0.42: pick.extend(g.index for g in comp)
bm.free()
if pick:
    for p in body.data.polygons: p.select = False
    for i in pick: body.data.polygons[i].select = True
    bpy.ops.object.select_all(action='DESELECT'); body.select_set(True); bpy.context.view_layer.objects.active = body
    bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.separate(type='SELECTED'); bpy.ops.object.mode_set(mode='OBJECT')
    sw = next(o for o in bpy.context.selected_objects if o != body); sw.name = "SteeringWheel"
    pts = np.array([v.co[:] for v in sw.data.vertices]); c = pts.mean(axis=0)
    w, vecs = np.linalg.eigh(np.cov((pts - c).T))
    n = Vector(vecs[:, 0]).normalized()
    if n.y > 0: n = -n                               # columna hacia el frente (−Y)
    x = (Vector((1, 0, 0)) - n * n.x).normalized(); y = n.cross(x)
    R = Matrix((x, y, n)).transposed().to_4x4()      # columnas = ejes locales
    M = Matrix.Translation(Vector(c)) @ R
    sw.data.transform(M.inverted()); sw.matrix_world = M
    print("STEER", len(pick), "faces, centro", [round(v, 3) for v in c], "columna", [round(v, 3) for v in n])
    wheels["SteeringWheel"] = sw
total = tris(body) + sum(tris(w) for w in wheels.values())
for o in [body] + list(wheels.values()):
    print("TRIS", o.name, tris(o))
print("TOTAL", total, "MATS", len(body.data.materials) + 1)
vs = [v.co for v in body.data.vertices]
print("BODY min", [round(min(v[i] for v in vs), 3) for i in range(3)], "max", [round(max(v[i] for v in vs), 3) for i in range(3)])
# El FBX solo lleva texturas conectadas directo al Base Color: se saltea el nodo de mezcla (textura · factor del glTF)
for m in bpy.data.materials:
    if not m.use_nodes: continue
    bsdf = next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'), None)
    if bsdf is None or not bsdf.inputs['Base Color'].links: continue
    src = bsdf.inputs['Base Color'].links[0].from_node
    if src.type == 'TEX_IMAGE': continue
    tex = next((l.from_node for i in src.inputs for l in i.links if l.from_node.type == 'TEX_IMAGE'), None)
    if tex: m.node_tree.links.new(tex.outputs['Color'], bsdf.inputs['Base Color']); print("RELINK", m.name, tex.image.name)
os.makedirs(os.path.dirname(out_fbx), exist_ok=True)
texdir = os.path.join(os.path.dirname(out_fbx), "Textures"); os.makedirs(texdir, exist_ok=True)
for img in bpy.data.images:
    if img.size[0] == 0: continue
    fn = bpy.path.clean_name(img.name) + ".png"
    img.filepath_raw = os.path.join(texdir, fn); img.file_format = 'PNG'; img.save()
    if img.packed_file: img.unpack(method='REMOVE')
    img.filepath = os.path.join(texdir, fn)
bpy.ops.export_scene.fbx(filepath=out_fbx, use_selection=False, object_types={'MESH'}, apply_unit_scale=True,
    apply_scale_options='FBX_SCALE_UNITS', bake_space_transform=True, axis_forward='-Z', axis_up='Y',
    mesh_smooth_type='FACE', use_mesh_modifiers=True, path_mode='RELATIVE', embed_textures=False, add_leaf_bones=False,
    bake_anim=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.splitext(out_fbx)[0] + "_work.blend")
