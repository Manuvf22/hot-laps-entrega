"""
Laguna Seca para Hot Laps: de osm_raw.json (Overpass, highway=raceway) a Assets/Resources/Tracks/laguna_seca.json.

  python procesar.py

Pasos: unir las vías del circuito (sin pit lane), proyectar a metros, remuestrear cada 2 m, suavizar el ruido,
pedir la altura cada 10 m (USGS EPQS, con caché), suavizar la altura (~20 m), ubicar meta y sectores, validar y
guardar los números en validacion.txt. Los datos no se ajustan para que den: si algo no da, se informa.
"""
import json
import math
import os
import sys

import elevacion
import geo
import peralte

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Assets", "Resources", "Tracks", "laguna_seca.json")
STEP = 2.0            # m entre puntos de la línea central
HEIGHT_EVERY = 5      # una consulta de altura cada 5 puntos = 10 m
WIDTH = 12.0          # m
FINISH_BEFORE_T1 = 250.0   # m
START_BEFORE_FINISH = 100.0  # la línea central arranca 100 m antes de la meta
KAPPA_TURN = 1 / 200  # 1/m: umbral de curva (el mismo de los pianos)

log_lines = []


def log(msg):
    print(msg)
    log_lines.append(msg)


def curvature(pts):
    """κ (1/m, + = derecha) con el cambio de rumbo entre ±10 m: κ = Δh / Δs."""
    n = len(pts)

    def heading(i):
        a, b = pts[(i - 1) % n], pts[(i + 1) % n]
        return math.atan2(b[0] - a[0], b[1] - a[1])   # 0 = norte, + = horario

    k = 5
    out = []
    for i in range(n):
        d = heading((i + k) % n) - heading((i - k) % n)
        d = (d + math.pi) % (2 * math.pi) - math.pi
        out.append(d / (2 * k * STEP))
    return out


def turns(kap):
    """Tramos con |κ| > 1/200 m: (inicio, fin) en índices, ángulo total (°) y radio mínimo (m)."""
    n, out, i = len(kap), [], 0
    # Arranca en una recta para no partir una curva en dos.
    start = next(j for j in range(n) if abs(kap[j]) < KAPPA_TURN)
    inturn = False
    for step in range(n + 1):
        j = (start + step) % n
        big = abs(kap[j]) > KAPPA_TURN
        if big and not inturn:
            st, inturn = step, True
        elif inturn and not big:
            idx = [(start + q) % n for q in range(st, step)]
            ang = math.degrees(sum(kap[q] for q in idx) * STEP)
            if abs(ang) > 12:
                out.append({"a": idx[0], "b": idx[-1], "ang": ang, "rmin": 1 / max(abs(kap[q]) for q in idx)})
            inturn = False
    # Dos tramos del mismo sentido separados por menos de 30 m son una sola curva (Rainey tiene un respiro en el medio).
    merged = []
    for c in out:
        if merged and (c["a"] - merged[-1]["b"]) % n * STEP < 30 and (c["ang"] > 0) == (merged[-1]["ang"] > 0):
            m = merged[-1]
            m["b"], m["ang"], m["rmin"] = c["b"], m["ang"] + c["ang"], min(m["rmin"], c["rmin"])
        else:
            merged.append(dict(c))
    return merged


def main():
    # 1) Trazado
    loop = geo.chain(geo.load_ways(os.path.join(HERE, "osm_raw.json")))
    raw = geo.project(loop)
    raw_len = sum(math.dist(raw[i], raw[(i + 1) % len(raw)]) for i in range(len(raw)))
    pts = geo.resample_closed(raw, STEP)
    pts = geo.smooth_xy(pts, 3, 1)
    n = len(pts)
    log(f"OSM: {len(loop)} nodos, largo crudo {raw_len:.1f} m; remuestreo cada {STEP} m y media móvil de ±6 m: {n} puntos")

    # 2) Curvas, en el orden de la vuelta a partir de la primera recta.
    kap = curvature(pts)
    tr = turns(kap)
    # Nombres por orden de carrera: el giro de más de 180° es la Andretti (T2). Antes viene la horquilla T11 y la T10.
    t2 = max(range(len(tr)), key=lambda q: abs(tr[q]["ang"]) if tr[q]["ang"] < 0 else 0)
    names = ["T2", "T3", "T4", "T5", "T6", "T7", "T8", "T8A", "T9", "T10", "T11"]
    order = tr[t2:] + tr[:t2]
    named = {}
    for i, t in enumerate(order):
        named[names[i] if i < len(names) else f"X{i}"] = t
    for k, t in named.items():
        log(f"  {k}: s≈{t['a'] * STEP:.0f}–{t['b'] * STEP:.0f} m, {t['ang']:+.0f}° ({'der' if t['ang'] > 0 else 'izq'}), Rmín {t['rmin']:.0f} m")

    # T1: el quiebre a la izquierda de la recta principal, entre T11 y T2 (κ más negativa en ese tramo).
    a, b = named["T11"]["b"], named["T2"]["a"]
    span = [(a + q) % n for q in range(((b - a) % n) + 1)]
    t1 = min(span, key=lambda q: kap[q])
    log(f"  T1: quiebre en s≈{t1 * STEP:.0f} m, Rmín {1 / abs(kap[t1]):.0f} m")

    # 3) Meta 250 m antes del T1; la línea central arranca 100 m antes de la meta.
    finish_i = (t1 - round(FINISH_BEFORE_T1 / STEP)) % n
    first = (finish_i - round(START_BEFORE_FINISH / STEP)) % n
    pts0 = pts
    pts = pts[first:] + pts[:first]
    kap = kap[first:] + kap[:first]

    def shift(i):
        return ((i - first) % n) * STEP

    finish = shift(finish_i)
    split1 = shift(named["T4"]["b"])
    split2 = shift(named["T8A"]["b"])
    log(f"Meta s = {finish:.0f} m; S1 hasta salida T4 s = {split1:.0f} m; S2 hasta salida 8A s = {split2:.0f} m")

    # 4) Altura cada 10 m (USGS) interpolada a 2 m y suavizada con ventana de ~20 m (±5 puntos = 22 m).
    query = [geo.unproject(*pts0[i]) for i in range(0, n, HEIGHT_EVERY)]   # antes de rotar: puntos fijos para la caché
    hq, source = elevacion.heights(query, log)
    log(f"Altura: {len(hq)} puntos de {source}")
    h = []
    for i in range(n):
        q, u = divmod(i, HEIGHT_EVERY)
        h0, h1 = hq[q % len(hq)], hq[(q + 1) % len(hq)]
        h.append(h0 + (h1 - h0) * u / HEIGHT_EVERY)
    h = geo.smooth_closed(h, 5)
    base = min(h)
    # Altura real (m sobre el nivel del mar) del y = 0 de Unity: la usa la decoración para el relieve de alrededor.
    open(os.path.join(HERE, "base_altura.txt"), "w").write(f"{base:.3f}\n")
    y = [v - base for v in h]
    y = y[first:] + y[:first]

    # 5) Validación
    length = sum(math.dist((pts[i][0], y[i], pts[i][1]), (pts[(i + 1) % n][0], y[(i + 1) % n], pts[(i + 1) % n][1]))
                 for i in range(n))
    drop = max(y) - min(y)
    area = geo.signed_area(pts)
    # Pendiente con base de 10 m: (y(s+10) − y(s)) / 10.
    slopes = [(y[(i + 5) % n] - y[i]) / 10.0 for i in range(n)]
    max_up = max(slopes)
    max_down = min(slopes)
    i_steep = max(range(n), key=lambda i: abs(slopes[i]))
    # Corkscrew: mayor bajada en 140 m arrancando cerca de la entrada del T8.
    c0 = (named["T8"]["a"] - first) % n
    cork = max(((y[(c0 + d) % n] - y[(c0 + d + 70) % n]), d) for d in range(-30, 16))
    cork_drop, cork_d = cork
    cork_start = ((c0 + cork_d) % n) * STEP
    # T6: subida en los 300 m antes de la salida del T6.
    t6b = (named["T6"]["b"] - first) % n
    climb_t6 = y[t6b] - y[(t6b - 150) % n]
    # Autointersecciones: distancia mínima entre puntos separados más de 60 m por la pista.
    skip = round(60 / STEP)
    sep, at = float("inf"), (0, 0)
    for i in range(n):
        for j in range(i + skip, n):
            if n - (j - i) < skip:
                break
            d = math.dist(pts[i], pts[j])
            if d < sep:
                sep, at = d, (i, j)

    checks = [
        ("Largo (m)", f"{length:.1f}", "3602 ±2 % (3530–3674)", 3530 <= length <= 3674),
        ("Desnivel total (m)", f"{drop:.1f}", "55 ±8", 47 <= drop <= 63),
        ("Bajada del Corkscrew en 140 m (m)", f"{cork_drop:.1f} desde s = {cork_start:.0f}", "~18", 14 <= cork_drop <= 22),
        ("Sentido", "antihorario" if area > 0 else "horario", "antihorario", area > 0),
        ("Separación mínima entre tramos (m)", f"{sep:.1f} (s = {at[0] * STEP:.0f} y {at[1] * STEP:.0f})",
         f"> {WIDTH:.0f} (sin autointersecciones)", sep > WIDTH),
        ("Pendiente máxima (%)", f"{100 * max(max_up, -max_down):.1f} (sube {100 * max_up:.1f}, baja {100 * -max_down:.1f}; s = {i_steep * STEP:.0f})",
         "< 20", max(max_up, -max_down) < 0.20),
    ]
    log("")
    log("Validación (WeatherTech Raceway Laguna Seca):")
    ok = True
    for name, value, target, good in checks:
        log(f"  [{'OK' if good else 'NO'}] {name}: {value}  (objetivo {target})")
        ok &= good
    log(f"  Subida al T6 (150 puntos = 300 m antes de su salida): {climb_t6:+.1f} m")
    log(f"  Altura sobre el punto más bajo: meta {y[round(finish / STEP)]:.1f} m, máx {max(y):.1f} m")
    log(f"  Fuente de altura: {source}")

    # 6) Zonas de tierra: afuera de cada curva cerrada (Rmín < 60 m y más de 45°). Afuera de una izquierda es la derecha.
    dirt = []
    for k, t in named.items():
        if t["rmin"] < 60 and abs(t["ang"]) > 45:
            s0, s1 = shift(t["a"]), shift(t["b"])
            if s1 < s0:
                s1 += n * STEP
            left_turn = t["ang"] < 0
            zone = {"Start": s0, "End": s1, "Left": not left_turn, "Right": left_turn}
            dirt.append(zone)
            if s1 > n * STEP:   # parte la zona en dos si cruza el inicio de la línea central
                zone["End"] = n * STEP
                dirt.append({"Start": 0.0, "End": s1 - n * STEP, "Left": not left_turn, "Right": left_turn})
            log(f"  Tierra afuera de {k}: s {s0:.0f}–{s1:.0f} m, lado {'derecho' if left_turn else 'izquierdo'}")

    data = {
        "id": "laguna_seca",
        "name": "Laguna Seca",
        "width": WIDTH,
        "finish": finish, "split1": split1, "split2": split2,
        "x": [round(p[0], 3) for p in pts],
        "y": [round(v, 3) for v in y],
        "z": [round(p[1], 3) for p in pts],
        "bank": [round(v, 4) for v in peralte.banks([p[0] for p in pts], [p[1] for p in pts])],   # pendiente lateral
        "dirt": dirt,
        "barrierLeft": True, "barrierRight": True,
        # Para los tests: entrada del Corkscrew (inicio de su mayor bajada en 140 m) y salida del T6.
        "landmarkNames": ["corkscrew", "t6Exit"] + [f"{k}" for k in named],
        "landmarkDistances": [cork_start, t6b * STEP] + [shift(t["a"]) for t in named.values()],
    }
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    json.dump(data, open(OUT, "w", encoding="utf-8"))
    with open(os.path.join(HERE, "validacion.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(log_lines) + "\n")
    log(f"Guardado {os.path.normpath(OUT)}")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
