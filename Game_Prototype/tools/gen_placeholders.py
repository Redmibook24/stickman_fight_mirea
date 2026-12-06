# -*- coding: utf-8 -*-
"""
Генератор заглушек для прототипа: пиксельные спрайты. Звуки берутся из CC0-наборов, см. tools/import_audio.py.

Имена файлов совпадают с теми, что рисует художник (docs/Sprites.md). Готовый рисунок
просто кладётся поверх заглушки с тем же именем, код ничего менять не нужно.
Запуск:  python tools/gen_placeholders.py [--force]
Без --force существующие файлы не перезаписываются, чтобы не затереть нарисованное.
"""
import math
import os
import random
import sys

from PIL import Image, ImageDraw

ROOT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Game", "Resources")
SPR = os.path.join(ROOT, "Sprites")
FORCE = "--force" in sys.argv


def save(img, name):
    path = os.path.join(SPR, name + ".png")
    if os.path.exists(path) and not FORCE:
        return
    img.save(path)


def hexc(s, a=255):
    s = s.lstrip("#")
    return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4)) + (a,)


OUTLINE = hexc("#1a0f1f")


def blob(d, cx, cy, rx, ry, fill):
    d.ellipse([cx - rx, cy - ry, cx + rx, cy + ry], fill=fill, outline=OUTLINE)


def character(jacket, hair, skin, view, frame):
    """
    Вид три четверти (как в Enter the Gungeon): персонаж стоит, видно лицо, спину или профиль.
    Холст 32x32, ступни на 28-й строке, центр холста это точка привязки над тенью.
    view: down (лицом к камере), up (спиной), side (боком, смотрит вправо).
    """
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    leg = hexc("#5a4a7a")
    bob = 1 if frame % 2 == 1 else 0       # на шаге корпус чуть опускается
    step = [0, 2, 0, -2][frame % 4]
    # ноги
    if view == "side":
        d.rectangle([13 + step, 23, 15 + step, 28], fill=leg, outline=OUTLINE)
        d.rectangle([16 - step, 23, 18 - step, 28], fill=leg, outline=OUTLINE)
    else:
        d.rectangle([12, 23, 14, 28 - max(0, step)], fill=leg, outline=OUTLINE)
        d.rectangle([17, 23, 19, 28 - max(0, -step)], fill=leg, outline=OUTLINE)
    # корпус
    d.rectangle([10, 15 + bob, 21, 24], fill=jacket, outline=OUTLINE)
    # руки
    if view == "side":
        d.rectangle([15 - step, 16 + bob, 18 - step, 22 + bob], fill=jacket, outline=OUTLINE)
        d.rectangle([15 - step, 22 + bob, 18 - step, 24 + bob], fill=skin, outline=OUTLINE)
    else:
        d.rectangle([7, 16 + bob, 10, 22 + bob], fill=jacket, outline=OUTLINE)
        d.rectangle([21, 16 + bob, 24, 22 + bob], fill=jacket, outline=OUTLINE)
        d.rectangle([7, 22 + bob, 10, 24 + bob], fill=skin, outline=OUTLINE)
        d.rectangle([21, 22 + bob, 24, 24 + bob], fill=skin, outline=OUTLINE)
    # голова крупная, как у чиби-персонажей жанра
    hx0, hy0, hx1, hy1 = 9, 4 + bob, 22, 16 + bob
    if view == "up":
        d.rectangle([hx0, hy0, hx1, hy1], fill=hair, outline=OUTLINE)
    elif view == "down":
        d.rectangle([hx0, hy0, hx1, hy1], fill=skin, outline=OUTLINE)
        d.rectangle([hx0, hy0, hx1, hy0 + 4], fill=hair, outline=OUTLINE)
        d.rectangle([12, hy0 + 7, 13, hy0 + 8], fill=OUTLINE)
        d.rectangle([18, hy0 + 7, 19, hy0 + 8], fill=OUTLINE)
    else:
        d.rectangle([hx0, hy0, hx1, hy1], fill=skin, outline=OUTLINE)
        d.rectangle([hx0, hy0, hx1, hy0 + 4], fill=hair, outline=OUTLINE)
        d.rectangle([hx0, hy0, hx0 + 5, hy1], fill=hair, outline=OUTLINE)
        d.rectangle([19, hy0 + 7, 20, hy0 + 8], fill=OUTLINE)
    return img


def dead_body(jacket, hair, skin):
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.rectangle([9, 20, 22, 26], fill=jacket, outline=OUTLINE)
    d.rectangle([22, 21, 28, 25], fill=hexc("#5a4a7a"), outline=OUTLINE)
    d.rectangle([2, 19, 9, 27], fill=skin, outline=OUTLINE)
    d.rectangle([2, 19, 5, 27], fill=hair, outline=OUTLINE)
    d.rectangle([12, 17, 14, 20], fill=skin, outline=OUTLINE)
    return img


def roll(jacket, hair, frame):
    """Перекат: персонаж сжался в комок, комок поворачивается."""
    img = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    d.ellipse([8, 14, 23, 28], fill=jacket, outline=OUTLINE)
    ang = frame * 90
    cx = 15.5 + 4 * math.cos(math.radians(ang))
    cy = 21 + 4 * math.sin(math.radians(ang))
    d.ellipse([cx - 3, cy - 3, cx + 3, cy + 3], fill=hair, outline=OUTLINE)
    return img


def tree():
    """Дерево сбоку: ствол внизу по центру, крона над ним. Холст 32x48."""
    img = Image.new("RGBA", (32, 48), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    rnd = random.Random(3)
    d.rectangle([13, 30, 18, 46], fill=hexc("#6b4428"), outline=OUTLINE)
    dark, mid, light = hexc("#1f4d3a"), hexc("#2f7a4f"), hexc("#55b06a")
    d.ellipse([1, 1, 30, 36], fill=dark, outline=OUTLINE)
    for _ in range(12):
        x, y, r = rnd.randint(7, 24), rnd.randint(6, 28), rnd.randint(3, 6)
        d.ellipse([x - r, y - r, x + r, y + r], fill=mid)
    for _ in range(7):
        x, y, r = rnd.randint(8, 20), rnd.randint(5, 18), rnd.randint(2, 3)
        d.ellipse([x - r, y - r, x + r, y + r], fill=light)
    return img


def rect_sprite(w, h, fill, outline=OUTLINE):
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(img).rectangle([0, 0, w - 1, h - 1], fill=fill, outline=outline)
    return img


def weapon(kind):
    img = Image.new("RGBA", (16, 8), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    if kind == "bat":
        d.polygon([(0, 3), (13, 1), (15, 2), (15, 5), (13, 6), (0, 5)], fill=hexc("#d9a05b"), outline=OUTLINE)
    elif kind == "pistol":
        d.rectangle([3, 2, 13, 4], fill=hexc("#c8c8dc"), outline=OUTLINE)
        d.rectangle([3, 4, 6, 7], fill=hexc("#8a8aa0"), outline=OUTLINE)
    else:  # shotgun
        d.rectangle([0, 2, 15, 4], fill=hexc("#c8c8dc"), outline=OUTLINE)
        d.rectangle([0, 2, 6, 6], fill=hexc("#b07a3c"), outline=OUTLINE)
    return img


def blood(seed):
    img = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    rnd = random.Random(seed)
    for _ in range(7):
        x, y, r = rnd.randint(4, 11), rnd.randint(4, 11), rnd.randint(1, 4)
        d.ellipse([x - r, y - r, x + r, y + r], fill=hexc("#a3122a"))
    return img


def tile(base, accent, seed, bricks=False):
    img = Image.new("RGBA", (16, 16), hexc(base))
    d = ImageDraw.Draw(img)
    rnd = random.Random(seed)
    if bricks:
        for y in range(0, 16, 4):
            d.line([0, y, 15, y], fill=hexc(accent))
            off = 0 if (y // 4) % 2 == 0 else 4
            for x in range(off, 16, 8):
                d.line([x, y, x, y + 3], fill=hexc(accent))
    else:
        for _ in range(10):
            x, y = rnd.randint(0, 15), rnd.randint(0, 15)
            d.point((x, y), fill=hexc(accent))
    return img


def sprites():
    os.makedirs(SPR, exist_ok=True)
    skin = hexc("#f0b38a")
    looks = {
        "player": (hexc("#3fd0c9"), hexc("#3b2416")),
        "enemy": (hexc("#f2f2f2"), hexc("#141414")),
    }
    for who, (jacket, hair) in looks.items():
        for view in ("down", "up", "side"):
            for f in range(4):
                save(character(jacket, hair, skin, view, f), f"{who}_{view}_{f}")
        for f in range(4):
            save(roll(jacket, hair, f), f"{who}_roll_{f}")
        save(dead_body(jacket, hair, skin), f"{who}_dead")
    save(tree(), "tree")
    bullet = Image.new("RGBA", (6, 6), (0, 0, 0, 0))
    ImageDraw.Draw(bullet).ellipse([0, 0, 5, 5], fill=hexc("#fff3a0"))
    save(bullet, "bullet")
    shadow = Image.new("RGBA", (16, 6), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).ellipse([0, 0, 15, 5], fill=(0, 0, 0, 90))
    save(shadow, "shadow")
    for k in ("bat", "pistol", "shotgun"):
        save(weapon(k), f"weapon_{k}")
    for i in range(3):
        save(blood(i), f"blood_{i}")
    flash = Image.new("RGBA", (8, 8), (0, 0, 0, 0))
    ImageDraw.Draw(flash).polygon([(0, 2), (7, 4), (0, 6), (2, 4)], fill=hexc("#ffe066"))
    save(flash, "muzzle_flash")
    save(tile("#2f5a3a", "#3c7048", 1), "ground")
    save(tile("#6b2f5e", "#55244b", 2, bricks=True), "wall_front")
    top = tile("#9a4a8a", "#b05aa0", 5)
    ImageDraw.Draw(top).rectangle([0, 0, 15, 15], outline=hexc("#55244b"))
    save(top, "wall_top")
    save(tile("#3a2a4a", "#46345a", 4), "floor")
    # ящик в три четверти: светлая крышка сверху, передняя стенка снизу. Холст 16x20.
    crate = Image.new("RGBA", (16, 20), (0, 0, 0, 0))
    d = ImageDraw.Draw(crate)
    d.rectangle([0, 0, 15, 7], fill=hexc("#c08a52"), outline=OUTLINE)
    d.rectangle([0, 7, 15, 19], fill=hexc("#8a5a2e"), outline=OUTLINE)
    d.line([1, 8, 14, 18], fill=OUTLINE)
    d.line([14, 8, 1, 18], fill=OUTLINE)
    save(crate, "crate")
    med = rect_sprite(12, 12, hexc("#f2f2f2"))
    d = ImageDraw.Draw(med)
    d.rectangle([5, 2, 6, 9], fill=hexc("#e0283c"))
    d.rectangle([2, 5, 9, 6], fill=hexc("#e0283c"))
    save(med, "medkit")
    # бочка в три четверти: крышка-эллипс сверху, корпус с обручами. Холст 16x24.
    barrel = Image.new("RGBA", (16, 24), (0, 0, 0, 0))
    d = ImageDraw.Draw(barrel)
    d.rectangle([2, 6, 13, 22], fill=hexc("#c0392b"), outline=OUTLINE)
    d.ellipse([2, 2, 13, 10], fill=hexc("#e05a3f"), outline=OUTLINE)
    for y in (12, 18):
        d.line([2, y, 13, y], fill=hexc("#7a1f16"))
    d.rectangle([6, 13, 9, 16], fill=hexc("#ffe066"))
    save(barrel, "barrel")
    knife = Image.new("RGBA", (16, 8), (0, 0, 0, 0))
    d = ImageDraw.Draw(knife)
    d.rectangle([0, 3, 5, 5], fill=hexc("#5a3a22"), outline=OUTLINE)
    d.polygon([(6, 2), (15, 4), (6, 5)], fill=hexc("#dfe4ee"), outline=OUTLINE)
    save(knife, "weapon_knife")
    # взрыв: пять кадров, огненный шар растёт и тает
    for f in range(5):
        ex = Image.new("RGBA", (32, 32), (0, 0, 0, 0))
        d = ImageDraw.Draw(ex)
        r = 5 + f * 3
        fade = 255 - f * 45
        d.ellipse([16 - r, 16 - r, 16 + r, 16 + r], fill=(255, 140, 40, fade))
        d.ellipse([16 - r // 2, 16 - r // 2, 16 + r // 2, 16 + r // 2], fill=(255, 240, 150, fade))
        save(ex, f"explosion_{f}")
    cross = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    d = ImageDraw.Draw(cross)
    pink = hexc("#ff3d9a")
    d.ellipse([3, 3, 12, 12], outline=pink)
    for a, b in (((7, 0), (8, 4)), ((7, 11), (8, 15)), ((0, 7), (4, 8)), ((11, 7), (15, 8))):
        d.rectangle([a, b], fill=pink)
    save(cross, "crosshair")


if __name__ == "__main__":
    sprites()
    print("ok:", SPR)
