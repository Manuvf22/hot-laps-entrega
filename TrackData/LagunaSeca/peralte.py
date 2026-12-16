"""Peralte de Laguna Seca: inclinación lateral de cada punto a partir del relieve 3DEP.

Para cada punto de la línea central se lee la altura a ±6 m hacia los costados: s = (h_der − h_izq) / 12
(adimensional; positivo = el lado derecho más alto). Se suaviza (±16 m) y se limita a ±10 %.
Lo usa procesar.py; corrido solo, agrega "bank" al JSON ya generado.
"""
import json
import math
import os

from PIL import Image

import geo

HERE = os.path.dirname(os.path.abspath(__file__))
HALF = 6.0      # m a cada lado de la línea central
LIMIT = 0.10    # pendiente lateral máxima
SMOOTH = 8      # ventana de ±8 puntos (±16 m)


def load_dem():
    meta = json.load(open(os.path.join(HERE, "relieve", "dem_3dep.json"), encoding="utf-8"))
    img = Image.open(os.path.join(HERE, "relieve", "dem_3dep.tif"))
    w, h = img.size
    px = img.load()

    def height(x, z):
        lat, lon = geo.unproject(x, z)
        # Centros de píxel; la fila 0 es el norte. Interpolación bilineal.
        u = (lon - meta["west"]) / (meta["east"] - meta["west"]) * w - 0.5
        v = (meta["north"] - lat) / (meta["north"] - meta["south"]) * h - 0.5
        i, j = max(0, min(w - 2, int(u))), max(0, min(h - 2, int(v)))
        a, b = u - i, v - j
        top = px[i, j] * (1 - a) + px[i + 1, j] * a
        bottom = px[i, j + 1] * (1 - a) + px[i + 1, j + 1] * a
        return top * (1 - b) + bottom * b

    return height


def banks(xs, zs):
    height = load_dem()
    n = len(xs)
    raw = []
    for i in range(n):
        fx, fz = xs[(i + 2) % n] - xs[i - 2], zs[(i + 2) % n] - zs[i - 2]
        d = math.hypot(fx, fz)
        rx, rz = fz / d, -fx / d      # derecha = arriba × adelante
        right = height(xs[i] + rx * HALF, zs[i] + rz * HALF)
        left = height(xs[i] - rx * HALF, zs[i] - rz * HALF)
        raw.append((right - left) / (2 * HALF))
    smooth = geo.smooth_closed(raw, SMOOTH)
    return [max(-LIMIT, min(LIMIT, s)) for s in smooth]


if __name__ == "__main__":
    import procesar
    data = json.load(open(procesar.OUT, encoding="utf-8"))
    data["bank"] = [round(v, 4) for v in banks(data["x"], data["z"])]
    json.dump(data, open(procesar.OUT, "w", encoding="utf-8"))
    b = data["bank"]
    print(f"{len(b)} puntos, máx {100 * max(b):.1f} %, mín {100 * min(b):.1f} %")
    for name, s in zip(data["landmarkNames"], data["landmarkDistances"]):
        seg = [b[int(k / (procesar.STEP)) % len(b)] for k in range(int(s), int(s) + 120, 10)]
        print(f"{name} s={s:.0f}: media {100 * sum(seg) / len(seg):+.1f} %")
