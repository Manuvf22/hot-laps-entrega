"""Trazado de Laguna Seca desde OSM: une las vías, proyecta a metros, remuestrea y suaviza.

Lo usa procesar.py. Unidades: metros; x = este, z = norte (como Unity: +z adelante, +x derecha).
"""
import json
import math

LAT0, LON0 = 36.584, -121.753   # origen de la proyección local
R_EARTH = 6371008.8             # m, radio medio


def load_ways(path):
    data = json.load(open(path, encoding="utf-8"))
    ways = []
    for e in data["elements"]:
        tags = e.get("tags", {})
        if tags.get("highway") != "raceway":
            continue
        if "pit" in tags.get("name", "").lower():
            continue   # sin pit lane
        ways.append([(p["lat"], p["lon"]) for p in e["geometry"]])
    return ways


def chain(ways):
    """Une las vías por sus extremos (son de un solo sentido, oneway=yes) hasta cerrar la vuelta."""
    remaining = [list(w) for w in ways]
    loop = remaining.pop(0)
    while remaining:
        end = loop[-1]
        for i, w in enumerate(remaining):
            if w[0] == end:
                loop += w[1:]
                remaining.pop(i)
                break
        else:
            raise RuntimeError(f"no cierra: quedan {len(remaining)} vías sueltas")
    if loop[0] != loop[-1]:
        raise RuntimeError("la vuelta no termina donde empieza")
    return loop[:-1]


def project(latlon):
    """Equirrectangular local: x = R·Δλ·cos φ0, z = R·Δφ (error < 1 mm en 2 km)."""
    c = math.cos(math.radians(LAT0))
    return [(R_EARTH * math.radians(lon - LON0) * c, R_EARTH * math.radians(lat - LAT0)) for lat, lon in latlon]


def unproject(x, z):
    c = math.cos(math.radians(LAT0))
    return LAT0 + math.degrees(z / R_EARTH), LON0 + math.degrees(x / (R_EARTH * c))


def resample_closed(pts, step):
    """Puntos a paso constante sobre la polilínea cerrada (interpolación lineal)."""
    n = len(pts)
    seg = [math.dist(pts[i], pts[(i + 1) % n]) for i in range(n)]
    total = sum(seg)
    count = round(total / step)
    step = total / count
    out, i, acc = [], 0, 0.0
    for k in range(count):
        s = k * step
        while acc + seg[i] < s:
            acc += seg[i]
            i += 1
        u = (s - acc) / seg[i]
        a, b = pts[i], pts[(i + 1) % n]
        out.append(tuple(a[d] + (b[d] - a[d]) * u for d in range(len(a))))
    return out


def smooth_closed(values, half_window):
    """Media móvil circular de 2·half_window + 1 muestras (sirve para listas de números o de tuplas)."""
    n = len(values)
    w = 2 * half_window + 1
    if isinstance(values[0], tuple):
        dims = len(values[0])
        return [tuple(sum(values[(i + k) % n][d] for k in range(-half_window, half_window + 1)) / w for d in range(dims))
                for i in range(n)]
    return [sum(values[(i + k) % n] for k in range(-half_window, half_window + 1)) / w for i in range(n)]


def smooth_xy(pts, half_window, passes):
    """
    Suavizado del ruido de OSM sin cortar las curvas: media móvil corta (±half_window·2 m) aplicada pocas veces.
    Una media de ±6 m saca los dientes de los nodos y mueve el vértice de una curva de radio R
    unos w²/(6R) m: 0,4 m para la horquilla (R ≈ 15 m), menos que el ancho de un piano.
    """
    for _ in range(passes):
        pts = smooth_closed(pts, half_window)
    return pts


def signed_area(pts):
    """Fórmula del área de Gauss en (x, z): positiva = antihorario visto desde arriba con x al este y z al norte."""
    n = len(pts)
    return 0.5 * sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n))
