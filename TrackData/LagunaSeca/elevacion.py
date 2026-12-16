"""Altura del terreno: USGS EPQS (3DEP) con caché en elevacion_cache.json; si falla, OpenTopoData (SRTM 30 m)."""
import json
import os
import time
import urllib.request

CACHE = os.path.join(os.path.dirname(__file__), "elevacion_cache.json")
USER_AGENT = "HotLapsSimulator/1.0 (student project)"
MIN_INTERVAL = 0.2   # s entre consultas: máximo 5 por segundo


def _load():
    return json.load(open(CACHE, encoding="utf-8")) if os.path.exists(CACHE) else {}


def _save(cache):
    json.dump(cache, open(CACHE, "w", encoding="utf-8"), indent=0, sort_keys=True)


def _get(url):
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    with urllib.request.urlopen(req, timeout=30) as r:
        return json.loads(r.read().decode("utf-8"))


def usgs(lat, lon):
    url = f"https://epqs.nationalmap.gov/v1/json?x={lon:.7f}&y={lat:.7f}&units=Meters&wkid=4326"
    v = float(_get(url)["value"])
    if v < -1000:   # EPQS devuelve -1000000 si no hay dato
        raise ValueError("sin dato")
    return v


def opentopo(points):
    """Hasta 100 puntos por consulta, 1 consulta por segundo."""
    out = []
    for i in range(0, len(points), 100):
        chunk = "|".join(f"{lat:.7f},{lon:.7f}" for lat, lon in points[i:i + 100])
        out += [float(r["elevation"]) for r in _get(f"https://api.opentopodata.org/v1/srtm30m?locations={chunk}")["results"]]
        time.sleep(1.1)
    return out


def heights(points, log):
    """
    Altura (m) de cada (lat, lon). Devuelve (alturas, fuente). EPQS tarda varios segundos por consulta, así que
    van hasta 5 en paralelo con un turno común: cada consulta arranca al menos 0,2 s después de la anterior
    (máximo 5 por segundo). Cada punto tiene 3 intentos espaciados; si alguno no sale, se usa OpenTopoData.
    """
    import threading
    from concurrent.futures import ThreadPoolExecutor

    cache = _load()
    lock = threading.Lock()
    turn = [0.0]

    def fetch(p):
        lat, lon = p
        key = f"usgs:{lat:.6f},{lon:.6f}"
        if key in cache:
            return
        for attempt in range(3):
            with lock:
                wait = turn[0] + MIN_INTERVAL - time.time()
                if wait > 0:
                    time.sleep(wait)
                turn[0] = time.time()
            try:
                v = usgs(lat, lon)
                with lock:
                    cache[key] = v
                    if len(cache) % 50 == 0:
                        _save(cache)
                return
            except Exception as e:   # red, 5xx o sin dato
                log(f"USGS falló en {lat:.5f},{lon:.5f} (intento {attempt + 1}): {e}")
                time.sleep(5 * (attempt + 1))

    with ThreadPoolExecutor(max_workers=5) as pool:
        list(pool.map(fetch, points))
    _save(cache)
    keys = [f"usgs:{lat:.6f},{lon:.6f}" for lat, lon in points]
    missing = sum(k not in cache for k in keys)
    if missing:
        log(f"USGS: {missing} puntos sin dato después de 3 intentos; uso OpenTopoData (SRTM)")
        return _fallback(points, cache, log), "OpenTopoData SRTM 30 m"
    return [cache[k] for k in keys], "USGS 3DEP (EPQS)"


def _fallback(points, cache, log):
    keys = [f"srtm:{lat:.6f},{lon:.6f}" for lat, lon in points]
    todo = [p for p, k in zip(points, keys) if k not in cache]
    if todo:
        for p, h in zip(todo, opentopo(todo)):
            cache[f"srtm:{p[0]:.6f},{p[1]:.6f}"] = h
        _save(cache)
    return [cache[k] for k in keys]
