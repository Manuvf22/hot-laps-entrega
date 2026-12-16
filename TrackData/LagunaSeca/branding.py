"""Atlas de marcas para los carteles: una grilla de 2 × 4 baldosas de 1024 × 256 px (cartel 4:1).

Escribe en Assets/Art/Branding/ los logos originales, BrandingReal.png y BrandingNeutral.png (misma grilla, carteles
sin marcas, para una versión pública). El orden de las baldosas es el de TILES y lo repite BrandingAtlas.cs.
"""
import os
import shutil

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Assets", "Art", "Branding")
TW, TH, COLS, ROWS = 1024, 256, 2, 4
# (archivo del logo, color de fondo de la baldosa)
TILES = [
    ("WeatherTech_Raceway_Laguna_Seca_textlogo.png", (255, 255, 255)),
    ("Mazda_logo_2024.png", (255, 255, 255)),
    ("Bosch-logo.png", (255, 255, 255)),
    ("Yokohama_Unternehmen_logo.png", (255, 255, 255)),
    ("Yamaha_logo_text.png", (255, 255, 255)),
    ("GoPro_logo.png", (0, 0, 0)),
    ("Road_and_Track_Logo.png", (255, 255, 255)),
    (None, (200, 16, 30)),   # baldosa 7: franja roja lisa (bordes de pórtico y puentes)
]
NEUTRAL = [(40, 44, 52), (230, 230, 225), (24, 70, 140), (230, 230, 225), (40, 44, 52), (230, 230, 225), (24, 70, 140), (200, 16, 30)]


def main():
    os.makedirs(os.path.join(OUT, "logos"), exist_ok=True)
    real = Image.new("RGB", (TW * COLS, TH * ROWS), "white")
    neutral = Image.new("RGB", (TW * COLS, TH * ROWS), "white")
    for k, (name, bg) in enumerate(TILES):
        x, y = (k % COLS) * TW, (k // COLS) * TH
        tile = Image.new("RGB", (TW, TH), bg)
        if name:
            src = os.path.join(HERE, "logos", name)
            shutil.copy(src, os.path.join(OUT, "logos", name))
            logo = Image.open(src).convert("RGBA")
            logo.thumbnail((TW - 120, TH - 50), Image.LANCZOS)
            tile.paste(logo, ((TW - logo.width) // 2, (TH - logo.height) // 2), logo)
        real.paste(tile, (x, y))
        # Neutro: panel liso con una franja clara, sin texto ni marcas
        n = Image.new("RGB", (TW, TH), NEUTRAL[k])
        d = ImageDraw.Draw(n)
        light = tuple(min(255, c + 60) for c in NEUTRAL[k]) if sum(NEUTRAL[k]) < 400 else (60, 60, 60)
        d.rectangle([0, TH - 40, TW, TH - 24], fill=light)
        neutral.paste(n, (x, y))
    real.save(os.path.join(OUT, "BrandingReal.png"))
    neutral.save(os.path.join(OUT, "BrandingNeutral.png"))
    print("atlas", real.size)


if __name__ == "__main__":
    main()
