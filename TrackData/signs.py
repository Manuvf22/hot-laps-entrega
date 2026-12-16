"""Atlas de carteles de pista: frenada (300/200/100/50), número de curva, nombres, sectores y pórtico.

Escribe Assets/Art/Signs/SignsAtlas.png (2048 × 2048) y SignsAtlas.json con el rectángulo UV de cada cartel
(u0, v0, u1, v1, con v desde abajo como en Unity). Lo lee CircuitSigns.cs.
"""
import json
import os

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "Assets", "Art", "Signs")
SIZE = 2048
SQ = 256          # cartel cuadrado
WIDE = (1024, 256)
FONT = "C:/Windows/Fonts/arialbd.ttf"


def text(d, box, s, fill, max_h):
    x0, y0, x1, y1 = box
    size = max_h
    while True:
        f = ImageFont.truetype(FONT, size)
        l, t, r, b = d.textbbox((0, 0), s, font=f)
        if r - l <= (x1 - x0) * 0.86 or size < 10:
            break
        size -= 4
    d.text(((x0 + x1 - (r - l)) / 2 - l, (y0 + y1 - (b - t)) / 2 - t), s, font=f, fill=fill)


def main():
    os.makedirs(OUT, exist_ok=True)
    img = Image.new("RGB", (SIZE, SIZE), (128, 128, 128))
    d = ImageDraw.Draw(img)
    rects = {}

    def put(name, x, y, w, h):
        rects[name] = [x / SIZE + 0.001, 1 - (y + h) / SIZE + 0.001, (x + w) / SIZE - 0.001, 1 - y / SIZE - 0.001]

    squares = ["300", "200", "100", "50"] + [str(i) for i in range(1, 21)] + ["8A"]
    for k, s in enumerate(squares):
        x, y = (k % 8) * SQ, (k // 8) * SQ
        dist = k < 4
        # Frenada: blanco con borde rojo y número negro; curva: blanco con número negro y borde negro.
        d.rectangle([x, y, x + SQ - 1, y + SQ - 1], fill=(245, 245, 242))
        d.rectangle([x + 6, y + 6, x + SQ - 7, y + SQ - 7], outline=(200, 20, 20) if dist else (20, 20, 20), width=14)
        text(d, (x + 20, y + 20, x + SQ - 20, y + SQ - 20), s, (15, 15, 15), 150 if len(s) < 3 else 120)
        put(("dist_" if dist else "turn_") + s, x, y, SQ, SQ)

    wides = [("name_ANDRETTI HAIRPIN", (20, 20, 22), (245, 245, 245)), ("name_CORKSCREW", (20, 20, 22), (245, 245, 245)),
             ("name_RAINEY CURVE", (20, 20, 22), (245, 245, 245)), ("sector_1", (250, 200, 20), (15, 15, 15)),
             ("sector_2", (250, 200, 20), (15, 15, 15)), ("sector_3", (250, 200, 20), (15, 15, 15)),
             ("gantry_HOT LAPS", (200, 16, 30), (255, 255, 255)), ("checker", None, None)]
    y0 = 4 * SQ
    for k, (name, bg, fg) in enumerate(wides):
        x, y = (k % 2) * WIDE[0], y0 + (k // 2) * WIDE[1]
        w, h = WIDE
        if name == "checker":
            c = 32
            for j in range(h // c):
                for i in range(w // c):
                    d.rectangle([x + i * c, y + j * c, x + i * c + c - 1, y + j * c + c - 1],
                                fill=(15, 15, 15) if (i + j) % 2 else (245, 245, 245))
        else:
            d.rectangle([x, y, x + w - 1, y + h - 1], fill=bg)
            label = name.split("_", 1)[1]
            if name.startswith("sector_"):
                label = "SECTOR " + label
            text(d, (x + 30, y + 30, x + w - 30, y + h - 30), label, fg, 150)
        put(name, x, y, w, h)
    img.save(os.path.join(OUT, "SignsAtlas.png"))
    json.dump(dict(names=list(rects), rects=[x for v in rects.values() for x in v]), open(os.path.join(OUT, "SignsAtlas.json"), "w"))
    print(len(rects), "carteles")


if __name__ == "__main__":
    main()
