"""Candidato (c) del motor del MX-5: loops a partir de un Ford Escort Mk3 1985 (1.6, 4 cilindros) a fondo,
"auto5.wav" de escortmarius en Freesound, CC0. Mismo procedimiento que loops.py. Uso: python loops_escort.py
El ralentí se toma del MX-5 (no hay ralentí limpio en esta grabación)."""
import itertools, shutil
import numpy as np
import loops
from loops import HERE, OUT, HOP, load, track, constant_pitch, make_loop, save
import os

loops.OUT = os.path.join(HERE, "..", "..", "Assets", "Resources", "Engine", "mx5_b")


def main():
    x = load("escort_auto5_aceleracion.mp3")
    times, freqs = track(x, 14.6, 47.0)
    slope = np.gradient(freqs, times)
    print("rango de encendido: %.0f a %.0f Hz (%.0f a %.0f rpm)" % (freqs.min(), freqs.max(), freqs.min() * 30, freqs.max() * 30))
    for rpm in range(2500, 7001, 500):
        target = rpm / 30
        for tolerance in (0.12, 0.18, 0.3, 0.45):
            mask = (slope > -8) & (np.abs(freqs / target - 1) < tolerance)
            runs = [sum(1 for _ in g) * HOP / loops.SR for k, g in itertools.groupby(mask) if k]
            if sum(r for r in runs if r > 0.15) > 1.0:
                break
        else:
            print("sin material para", rpm)
            continue
        y = constant_pitch(x, times, freqs, mask, target)
        save(f"on_{rpm}", make_loop(y, target, 0.13))
        # Sin carga: la misma muestra pasada por un pasa bajos (soltar el acelerador apaga los agudos) y más baja
        a = 1 - np.exp(-2 * np.pi * 900 / loops.SR)
        soft = np.copy(y)
        acc = 0.0
        for i in range(len(soft)):
            acc += a * (soft[i] - acc)
            soft[i] = acc
        save(f"off_{rpm}", make_loop(soft, target, 0.085))
    for name in ("on_1325", "off_1325"):
        shutil.copy(os.path.join(OUT, name + ".wav"), os.path.join(loops.OUT, name + ".wav"))


if __name__ == "__main__":
    main()
