# -*- coding: utf-8 -*-
"""
Спрайты, которых нет в наборе художника: бочка, нож, взрыв. Нарисованы в его стиле:
тёмный контур, приглушённые цвета, жёлтые акценты. Остальные спрайты приходят из
tools/import_sprites.py. Звуки берутся из CC0-наборов, см. tools/import_audio.py.
Запуск:  python tools/gen_placeholders.py [--force]
Без --force существующие файлы не перезаписываются, чтобы не затереть нарисованное.
"""
import os
import sys

from PIL import Image, ImageDraw

ROOT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Game", "Resources")
SPR = os.path.join(ROOT, "Sprites")
FORCE = "--force" in sys.argv

OUTLINE = (24, 20, 16, 255)
YELLOW = (245, 226, 60, 255)


def save(img, name):
    path = os.path.join(SPR, name + ".png")
    if os.path.exists(path) and not FORCE:
        return
    img.save(path)


def barrel():
    """Бочка 16x24: тёмно-красный корпус, оливковые обручи, жёлтый знак опасности."""
    img = Image.new("RGBA", (16, 24), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rectangle([2, 6, 13, 22], fill=(120, 40, 36, 255), outline=OUTLINE)
    d.rectangle([3, 7, 5, 21], fill=(150, 56, 46, 255))          # блик слева
    d.ellipse([2, 2, 13, 10], fill=(150, 60, 50, 255), outline=OUTLINE)
    d.ellipse([5, 4, 10, 8], fill=(96, 32, 30, 255))             # горловина
    for y in (11, 18):
        d.line([2, y, 13, y], fill=(98, 104, 52, 255))
    d.polygon([(8, 12), (11, 17), (5, 17)], fill=YELLOW, outline=OUTLINE)
    return img


def knife():
    img = Image.new("RGBA", (16, 8), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rectangle([0, 3, 5, 5], fill=(92, 66, 40, 255), outline=OUTLINE)
    d.polygon([(6, 2), (15, 4), (6, 5)], fill=(216, 212, 190, 255), outline=OUTLINE)
    return img


def explosion(f):
    """Пять кадров: жёлтая вспышка, оранжевый шар с контуром, тёмный дым."""
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    r = 5 + f * 3
    if f < 3:
        d.ellipse([16 - r, 16 - r, 16 + r, 16 + r], fill=(230, 120, 40, 255), outline=OUTLINE)
        d.ellipse([16 - r // 2, 16 - r // 2, 16 + r // 2, 16 + r // 2], fill=YELLOW)
    else:
        smoke = (60, 50, 60, 200 - (f - 3) * 80)
        for dx, dy in ((-4, -2), (4, -3), (0, 4)):
            d.ellipse([16 + dx - r // 2, 16 + dy - r // 2, 16 + dx + r // 2, 16 + dy + r // 2], fill=smoke)
    return img


def sprites():
    os.makedirs(SPR, exist_ok=True)
    save(barrel(), "barrel")
    save(knife(), "weapon_knife")
    for f in range(5):
        save(explosion(f), f"explosion_{f}")


if __name__ == "__main__":
    sprites()
    print("ok:", SPR)
