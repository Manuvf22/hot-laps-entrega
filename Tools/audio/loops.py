"""Arma los loops del motor del MX-5 (Assets/Resources/Engine/mx5) a partir de las grabaciones de fuentes/.

Cuatro cilindros en cuatro tiempos: la frecuencia de encendido es f = rpm/30. Se sigue f en la grabación, se
"des-acelera" cada tramo (remuestreo sobre la fase del motor) para que quede a tono constante y se cierra el loop
con un fundido. Uso: python loops.py   (necesita ffmpeg, numpy y scipy)
"""
import itertools, os, subprocess, tempfile
import numpy as np
from scipy.io import wavfile

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Assets", "Resources", "Engine", "mx5")
SR = 44100
HOP = 256
WIN = 4096
NFFT = 1 << 16


def load(name):
    with tempfile.TemporaryDirectory() as tmp:
        wav = os.path.join(tmp, "a.wav")
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", os.path.join(HERE, "fuentes", name),
                        "-ac", "1", "-ar", str(SR), wav], check=True)
        sr, x = wavfile.read(wav)
    return x.astype(np.float64) / 32768


def track(x, start, stop):
    """f de encendido (Hz) cada HOP muestras entre start y stop (s): la cresta continua más fuerte del espectrograma
    entre 45 y 265 Hz (programación dinámica: se premia la amplitud y se castigan los saltos)."""
    lo, hi = int(45 * NFFT / SR), int(265 * NFFT / SR)
    frames = range(int(start * SR), int(stop * SR), HOP)
    window = np.hanning(WIN)
    spec = np.array([np.abs(np.fft.rfft(x[i - WIN // 2:i + WIN // 2] * window, NFFT))[lo:hi] for i in frames])
    spec = np.sqrt(spec / spec.max(axis=1, keepdims=True))
    jumps = np.arange(-6, 7)
    score = spec[0].copy()
    back = np.zeros(spec.shape, int)
    for t in range(1, len(spec)):
        options = np.array([np.roll(score, j) - 0.02 * abs(j) for j in jumps])
        for n, j in enumerate(jumps):          # np.roll da la vuelta: esos bordes no valen
            if j > 0:
                options[n, :j] = -np.inf
            elif j < 0:
                options[n, j:] = -np.inf
        best = np.argmax(options, axis=0)
        back[t] = np.arange(hi - lo) - jumps[best]
        score = options[best, np.arange(hi - lo)] + spec[t]
    path = [int(np.argmax(score))]
    for t in range(len(spec) - 1, 0, -1):
        path.append(back[t][path[-1]])
    path = np.array(path[::-1])
    a, b, c = (np.log(spec[np.arange(len(path)), np.clip(path + d, 0, hi - lo - 1)] + 1e-9) for d in (-1, 0, 1))
    delta = np.clip(0.5 * (a - c) / (a - 2 * b + c - 1e-12), -0.5, 0.5)    # interpolación parabólica
    freqs = (path + lo + delta) * SR / NFFT
    smooth = np.convolve(np.pad(freqs, 4, mode="edge"), np.ones(9) / 9, mode="valid")
    return np.array(frames) / SR, smooth


def constant_pitch(x, times, freqs, mask, target):
    """Tramos donde mask es verdadero, remuestreados a f = target y unidos con fundidos de potencia constante."""
    fade = int(0.04 * SR)
    pieces, i = [], 0
    while i < len(mask):
        if not mask[i]:
            i += 1
            continue
        j = i
        while j < len(mask) and mask[j]:
            j += 1
        if j - i > 8:
            t = np.arange(int(times[i] * SR), int(times[j - 1] * SR))
            f = np.interp(t / SR, times, freqs)
            phase = np.cumsum(f) / SR                     # ciclos de encendido
            out_phase = np.arange(phase[0], phase[-1], target / SR)
            src = np.interp(out_phase, phase, t)
            pieces.append(np.interp(src, np.arange(len(x)), x))
        i = j
    pieces = [p for p in pieces if len(p) > 3 * fade]
    pieces.sort(key=len, reverse=True)
    out = pieces[0]
    ramp = np.linspace(0, np.pi / 2, fade)
    period = SR / target
    for p in pieces[1:6]:
        # Se alinea la fase del tramo nuevo con la cola del anterior (máxima correlación dentro de un ciclo de motor)
        tail = out[-fade:]
        lags = range(0, min(int(4 * period), len(p) - fade))
        lag = max(lags, key=lambda d: float(np.dot(tail, p[d:d + fade])))
        p = p[lag:]
        out = np.concatenate([out[:-fade], tail * np.cos(ramp) + p[:fade] * np.sin(ramp), p[fade:]])
    return out


def make_loop(y, target, rms, seconds=1.2):
    """Loop de un número entero de ciclos de motor (4 encendidos) que empieza en un cruce por cero."""
    cycle = 4 * SR / target
    fade = int(min(0.12 * SR, len(y) * 0.2))
    cycles = max(2, int(min(seconds * SR, len(y) - fade - cycle) / cycle))
    n = int(round(cycles * cycle))
    zero = np.where((y[:-1] < 0) & (y[1:] >= 0))[0]
    start = int(zero[0]) + 1
    # La cola que sigue al final se funde con el principio: el salto del loop queda entre muestras contiguas
    best = min(range(-int(cycle / 8), int(cycle / 8)),
               key=lambda d: float(np.sum((y[start:start + fade] - y[start + n + d:start + n + d + fade]) ** 2)))
    n += best
    loop = y[start:start + n].copy()
    ramp = np.linspace(0, np.pi / 2, fade)
    loop[:fade] = y[start:start + fade] * np.sin(ramp) + y[start + n:start + n + fade] * np.cos(ramp)
    loop -= loop.mean()
    loop *= rms / np.sqrt(np.mean(loop ** 2))             # volumen parejo entre muestras
    return np.tanh(loop / 0.9) * 0.9                      # sin recortes


def save(name, data):
    os.makedirs(OUT, exist_ok=True)
    wavfile.write(os.path.join(OUT, name + ".wav"), SR, (data * 32767).astype(np.int16))
    print(name, f"{len(data) / SR:.2f} s")


def main():
    rev = load("mx5_eunos_revving.mp3")
    times, freqs = track(rev, 3.5, 33.0)
    slope = np.gradient(freqs, times)                     # Hz/s: positivo acelerando
    for rpm in range(2000, 7001, 500):
        target = rpm / 30
        for name, side, rms in (("on", slope > -8, 0.13), ("off", slope < 8, 0.085)):
            # Cuanto más lejos del tono pedido, más se deforma el timbre: se abre solo hasta juntar ~1,5 s útiles
            for tolerance in (0.12, 0.18, 0.3, 0.45):
                mask = side & (np.abs(freqs / target - 1) < tolerance)
                runs = [sum(1 for _ in g) * HOP / SR for k, g in itertools.groupby(mask) if k]
                if sum(r for r in runs if r > 0.15) > 1.5:
                    break
            save(f"{name}_{rpm}", make_loop(constant_pitch(rev, times, freqs, mask, target), target, rms))

    idle = load("mx5_start_stop_interior.mp3")           # ralentí a ~1325 rpm, desde el puesto del conductor
    times, freqs = track(idle, 7.0, 9.6)
    target = 1325 / 30
    y = constant_pitch(idle, times, freqs, np.ones(len(times), bool), target)
    save("on_1325", make_loop(y, target, 0.09))
    save("off_1325", make_loop(y, target, 0.085))


if __name__ == "__main__":
    main()
