# -*- coding: utf-8 -*-
"""Лист всех спрайтов с подписями, увеличенный в 4 раза: docs/sprites_sheet.png."""
import os

from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.join(os.path.dirname(__file__), "..")
SPR = os.path.join(ROOT, "Assets", "Game", "Resources", "Sprites")
OUT = os.path.join(ROOT, "docs", "sprites_sheet.png")
SCALE, CELL, COLS = 4, 220, 6

names = sorted(f[:-4] for f in os.listdir(SPR) if f.endswith(".png"))
rows = (len(names) + COLS - 1) // COLS
sheet = Image.new("RGBA", (COLS * CELL, rows * CELL), (26, 15, 31, 255))
draw = ImageDraw.Draw(sheet)
try:
    font = ImageFont.truetype("arial.ttf", 18)
except OSError:
    font = ImageFont.load_default()

for i, name in enumerate(names):
    img = Image.open(os.path.join(SPR, name + ".png")).convert("RGBA")
    img = img.resize((img.width * SCALE, img.height * SCALE), Image.NEAREST)
    cx, cy = (i % COLS) * CELL, (i // COLS) * CELL
    sheet.alpha_composite(img, (cx + (CELL - img.width) // 2, cy + (CELL - 30 - img.height) // 2))
    src = Image.open(os.path.join(SPR, name + ".png"))
    label = f"{name}  {src.width}x{src.height}"
    w = draw.textlength(label, font=font)
    draw.text((cx + (CELL - w) / 2, cy + CELL - 30), label, fill=(247, 241, 255), font=font)

os.makedirs(os.path.dirname(OUT), exist_ok=True)
sheet.save(OUT)
print(OUT)
