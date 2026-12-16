"""Entorno de Laguna Seca en coordenadas del juego, para la decoración de la escena.

Lee el relieve 3DEP, la foto aérea NAIP y el OSM del entorno (todo en caché en esta carpeta) y escribe:
- Assets/Track/LagunaSeca/Entorno/entorno.json: grilla de altura, robles, muros, puentes y edificios.
- Assets/Art/LagunaSeca/naip_local.jpg: la foto aérea remuestreada a la grilla local (norte arriba).
Unidades: m; x = este, z = norte, y = altura sobre el y = 0 del juego (base_altura.txt).
"""
import json
import math
import os
import sys
import time
import urllib.parse
import urllib.request

import numpy as np
from PIL import Image

import geo

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.join(HERE, "..", "..")
OUT_JSON = os.path.join(ROOT, "Assets", "Track", "LagunaSeca", "Entorno", "entorno.json")
OUT_NAIP = os.path.join(ROOT, "Assets", "Art", "LagunaSeca", "naip_local.jpg")
UA = {"User-Agent": "hotlaps-sim-student/1.0"}
CELL = 5.0          # m, paso de la grilla de altura (el 3DEP viene a ~5 m)
TEX = 2048          # px de la foto aérea local


def bilinear(a, fx, fy):
    x0 = np.clip(np.floor(fx).astype(int), 0, a.shape[1] - 2)
    y0 = np.clip(np.floor(fy).astype(int), 0, a.shape[0] - 2)
    u = np.clip(fx - x0, 0, 1)
    v = np.clip(fy - y0, 0, 1)
    if a.ndim == 3:
        u = u[..., None]
        v = v[..., None]
    return (a[y0, x0] * (1 - u) * (1 - v) + a[y0, x0 + 1] * u * (1 - v)
            + a[y0 + 1, x0] * (1 - u) * v + a[y0 + 1, x0 + 1] * u * v)


def local_extent(m):
    """Rectángulo local (m) que cubre el área en lat/lon (la proyección es lineal: queda alineado a los ejes)."""
    x0, z0 = geo.project([(m["south"], m["west"])])[0]
    x1, z1 = geo.project([(m["north"], m["east"])])[0]
    return x0, z0, x1, z1


def sampler(m, shape):
    """De (x, z) locales a (columna, fila) del raster de m (norte arriba)."""
    H, W = shape[:2]

    def f(x, z):
        lat = geo.LAT0 + np.degrees(z / geo.R_EARTH)
        lon = geo.LON0 + np.degrees(x / (geo.R_EARTH * math.cos(math.radians(geo.LAT0))))
        fx = (lon - m["west"]) / (m["east"] - m["west"]) * W - 0.5
        fy = (m["north"] - lat) / (m["north"] - m["south"]) * H - 0.5
        return fx, fy
    return f


def naip_for(m):
    """Foto NAIP del mismo rectángulo que el relieve (caché en aerea/naip_entorno.jpg)."""
    path = os.path.join(HERE, "aerea", "naip_entorno.jpg")
    meta_path = os.path.join(HERE, "aerea", "naip_entorno.json")
    if os.path.exists(path):
        return np.asarray(Image.open(path).convert("RGB"), dtype=np.float32), json.load(open(meta_path))
    W = 2600
    px = (m["east"] - m["west"]) / W
    H = round((m["north"] - m["south"]) / px)
    q = dict(bbox=f"{m['west']},{m['south']},{m['east']},{m['north']}", bboxSR=4326, imageSR=4326,
             size=f"{W},{H}", format="jpg", f="image")
    url = "https://imagery.nationalmap.gov/arcgis/rest/services/USGSNAIPImagery/ImageServer/exportImage?" + urllib.parse.urlencode(q)
    for k in range(3):
        try:
            b = urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=300).read()
            if b[:2] == b"\xff\xd8":
                break
        except Exception as ex:   # noqa: BLE001
            print("NAIP falló", k, ex)
            time.sleep(20)
    open(path, "wb").write(b)
    meta = dict(west=m["west"], south=m["north"] - H * px, east=m["east"], north=m["north"], width=W, height=H, url=url)
    json.dump(meta, open(meta_path, "w"), indent=1)
    return np.asarray(Image.open(path).convert("RGB"), dtype=np.float32), meta


def main():
    base = float(open(os.path.join(HERE, "base_altura.txt")).read())
    track = json.load(open(os.path.join(ROOT, "Assets", "Resources", "Tracks", "laguna_seca.json")))
    tx, tz = np.array(track["x"]), np.array(track["z"])

    # --- Relieve: grilla local cada 5 m
    dem_meta = json.load(open(os.path.join(HERE, "relieve", "dem_3dep.json")))
    dem = np.asarray(Image.open(os.path.join(HERE, "relieve", "dem_3dep.tif")), dtype=np.float64)
    x0, z0, x1, z1 = local_extent(dem_meta)
    x0, z0 = math.ceil(x0 / CELL) * CELL + CELL, math.ceil(z0 / CELL) * CELL + CELL
    nx, nz = int((x1 - x0) / CELL) - 1, int((z1 - z0) / CELL) - 1
    gx, gz = np.meshgrid(x0 + CELL * np.arange(nx), z0 + CELL * np.arange(nz))
    heights = bilinear(dem, *sampler(dem_meta, dem.shape)(gx, gz)) - base

    # --- Foto aérea en la grilla local: TEX × TEX, fila 0 = norte
    img, naip_meta = naip_for(dem_meta)
    ex1, ez1 = x0 + CELL * (nx - 1), z0 + CELL * (nz - 1)
    ux = np.linspace(x0, ex1, TEX)
    uz = np.linspace(ez1, z0, TEX)
    mx, mz = np.meshgrid(ux, uz)
    local = bilinear(img, *sampler(naip_meta, img.shape)(mx, mz))
    os.makedirs(os.path.dirname(OUT_NAIP), exist_ok=True)
    Image.fromarray(np.clip(local, 0, 255).astype(np.uint8)).save(OUT_NAIP, quality=90)

    # --- Robles: copas verde oscuro en la foto (más oscuras que el pasto y con G ≥ R), cada 1 m
    step = 1.0
    cx = np.arange(x0, ex1, step)
    cz = np.arange(z0, ez1, step)
    mx, mz = np.meshgrid(cx, cz)
    c = bilinear(img, *sampler(naip_meta, img.shape)(mx, mz))
    r, g, b = c[..., 0], c[..., 1], c[..., 2]
    canopy = ((r + g + b) / 3 < 92) & (g >= r * 0.98) & (g > b)
    # Fracción de copa en un radio de ~3 m (caja de 7 × 7 m con suma acumulada)
    k = 3
    pad = np.pad(canopy.astype(np.float32), k)
    cs = pad.cumsum(0).cumsum(1)
    cs = np.pad(cs, ((1, 0), (1, 0)))
    frac = (cs[2 * k + 1:, 2 * k + 1:] - cs[:-2 * k - 1, 2 * k + 1:] - cs[2 * k + 1:, :-2 * k - 1] + cs[:-2 * k - 1, :-2 * k - 1]) / (2 * k + 1) ** 2
    rng = np.random.default_rng(7)
    trees = []
    pts = np.stack([tx, tz], 1)[::2]
    taken = np.zeros_like(canopy)
    order = np.argsort(-frac, axis=None)
    for idx in order:
        iz, ix = divmod(int(idx), frac.shape[1])
        f = frac[iz, ix]
        if f < 0.55:
            break
        if taken[iz, ix]:
            continue
        x, z = cx[ix], cz[iz]
        d = np.sqrt(((pts - (x, z)) ** 2).sum(1)).min()
        # Copa de 4 a 7 m de radio según qué tan llena está la zona; se marca ocupada para no superponer troncos
        radius = 4.0 + 3.0 * (f - 0.55) / 0.45 + rng.uniform(-0.5, 0.5)
        rr = int(radius * 0.9)
        taken[max(0, iz - rr):iz + rr + 1, max(0, ix - rr):ix + rr + 1] = True
        if d < 24 or d > 700:
            continue
        # Cerca de la pista van todos; lejos se ralean (y crecen un poco para tapar igual): rinde y casi no se nota.
        keep = 1.0 if d < 150 else 0.45 if d < 350 else 0.22
        if rng.random() > keep:
            continue
        if d >= 150:
            radius *= 1.0 + 0.25 * (d >= 350)
        trees.append([round(x, 1), round(z, 1), round(radius, 2), round(d, 1)])
    trees = np.array(trees)
    # El roble del Corkscrew: el de copa más grande a menos de 80 m de la cima (s del landmark "corkscrew")
    names = track["landmarkNames"]
    cork_s = track["landmarkDistances"][names.index("corkscrew")]
    ci = int(round(cork_s / 2.0)) % len(tx)
    dc = np.hypot(trees[:, 0] - tx[ci], trees[:, 1] - tz[ci])
    near = np.where(dc < 80)[0]
    big = int(near[np.argmax(trees[near, 2])]) if len(near) else -1

    # --- OSM: muros, puentes, edificios
    osm = json.load(open(os.path.join(HERE, "osm", "entorno_raw.json"), encoding="utf-8"))
    walls, bridges, buildings = [], [], []
    for e in osm["elements"]:
        if e["type"] != "way" or "geometry" not in e:
            continue
        t = e.get("tags", {})
        xy = geo.project([(p["lat"], p["lon"]) for p in e["geometry"]])
        flat = [round(v, 2) for p in xy for v in p]
        dmin = min(np.sqrt(((pts - p) ** 2).sum(1)).min() for p in xy)
        # Para vías largas con pocos nodos, la distancia a los tramos (no a los nodos)
        for (ax, az), (bx, bz) in zip(xy, xy[1:]):
            ab = np.array([bx - ax, bz - az])
            L2 = max(ab @ ab, 1e-9)
            tt = np.clip(((pts - (ax, az)) @ ab) / L2, 0, 1)
            dmin = min(dmin, np.sqrt(((pts - (np.array([ax, az]) + tt[:, None] * ab)) ** 2).sum(1)).min())
        if t.get("barrier") == "wall" and dmin < 80:
            walls.append(dict(id=e["id"], closed=t.get("area") == "yes", xz=flat))
        elif t.get("bridge") == "yes" and dmin < 15:
            bridges.append(dict(id=e["id"], kind=t.get("highway", "footway"), name=t.get("name", ""), xz=flat))
        elif "building" in t and dmin < 250:
            levels = float(t.get("building:levels", 0) or 0)
            kind = t["building"]
            h = levels * 3.2 if levels else (9.0 if kind == "grandstand" else 4.5)
            buildings.append(dict(id=e["id"], kind=kind, name=t.get("name", ""), height=round(h, 1), xz=flat[:-2]))

    out = dict(cell=CELL, x0=x0, z0=z0, nx=nx, nz=nz, heights=[round(float(v), 2) for v in heights.ravel()],
               texX0=x0, texZ0=z0, texX1=ex1, texZ1=ez1,
               treeX=trees[:, 0].tolist(), treeZ=trees[:, 1].tolist(), treeRadius=trees[:, 2].tolist(), bigOak=big,
               walls=walls, bridges=bridges, buildings=buildings)
    os.makedirs(os.path.dirname(OUT_JSON), exist_ok=True)
    json.dump(out, open(OUT_JSON, "w"))
    print(f"grilla {nx}×{nz} cada {CELL} m, x {x0:.0f}..{ex1:.0f}, z {z0:.0f}..{ez1:.0f}; altura {heights.min():.1f}..{heights.max():.1f} m")
    print(f"robles {len(trees)} (roble del Corkscrew: {big}, radio {trees[big, 2] if big >= 0 else 0:.1f} m); "
          f"muros {len(walls)}, puentes {len(bridges)}, edificios {len(buildings)}")
    # Control: relieve contra la pista
    f = sampler(dem_meta, dem.shape)(tx, tz)
    d = bilinear(dem, *f) - base - np.array(track["y"])
    print(f"relieve − pista: media {d.mean():.2f} m, desvío {d.std():.2f} m, máx |d| {np.abs(d).max():.2f} m")


if __name__ == "__main__":
    sys.exit(main())
