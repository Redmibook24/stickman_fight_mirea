# -*- coding: utf-8 -*-
"""
Импорт спрайтов художника из папки srites7ups (репозиторий команды) в игру.
Раскладывает файлы под имена, которые ждёт код (Assets/Game/Resources/Sprites, docs/Sprites.md),
убирает заглушки ракурсов, которых у художника нет, и делает из его врага два вида врагов
выживания (бегун, громила) сменой цвета, чтобы они были в том же стиле.

Запуск:  python tools/import_sprites.py <путь к srites7ups>
"""
import colorsys
import glob
import os
import shutil
import sys

from PIL import Image

SRC = sys.argv[1]
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Game", "Resources", "Sprites")

# файл художника -> имя в игре
SINGLE = {
    "crosshair.png": "crosshair",
    "shadow.png": "shadow",
    "bld_sp/blood_0.png": "blood_0",
    "bld_sp/blood_1.png": "blood_1",
    "bld_sp/blood_2.png": "blood_2",
    "enemy/enemy_dead.png": "enemy_dead",
    "player/player_dead.png": "player_dead",
    "environment/crate.png": "crate",
    "environment/medkit12.png": "medkit",
    "environment/tree.png": "tree",
    "tiles/floor1.png": "floor",
    "tiles/ground.png": "ground",
    "tiles/wall_front.png": "wall_front",
    "tiles/wall_top.png": "wall_top",
    "weapons/bullet.png": "bullet",
    "weapons/muzzle_flash.png": "muzzle_flash",
    "weapons/weapon_bat.png": "weapon_bat",
    "weapons/weapon_pistol.png": "weapon_pistol",
    "weapons/weapon_shotgun.png": "weapon_shotgun",
}

# анимации: папка художника, шаблон имени кадра с 1, имя в игре (кадры с 0)
ANIMS = [
    ("player/player_move", "player_run{}.png", "player_down"),
    ("player/player_idle", "player_idle{}.png", "player_idle"),
    ("player/player_roll", "player_roll{}.png", "player_roll"),
    ("enemy/enemy_move", "enemy_run{}.png", "enemy_down"),
    ("enemy/enemy_idle", "enemy_idle{}.png", "enemy_idle"),
    ("enemy/enemy_roll", "enemy_roll{}.png", "enemy_roll"),
]


def remove(pattern):
    for p in glob.glob(os.path.join(OUT, pattern)):
        os.remove(p)
        meta = p + ".meta"
        if os.path.exists(meta):
            os.remove(meta)


def recolor(img, body_hue, body_sat, body_light, eye=None):
    """Перекраска тела существа с сохранением светотени; контур (тёмные пиксели) не трогаем."""
    img = img.convert("RGBA")
    px = img.load()
    for y in range(img.height):
        for x in range(img.width):
            r, g, b, a = px[x, y]
            if a == 0:
                continue
            h, l, s = colorsys.rgb_to_hls(r / 255, g / 255, b / 255)
            if eye and s > 0.6 and 0.1 < h < 0.2:  # жёлтые глаза и кисти
                px[x, y] = eye + (a,)
                continue
            if l < 0.18:  # контур
                continue
            nr, ng, nb = colorsys.hls_to_rgb(body_hue, min(1, l * body_light), body_sat)
            px[x, y] = (int(nr * 255), int(ng * 255), int(nb * 255), a)
    return img


def main():
    os.makedirs(OUT, exist_ok=True)
    for src, name in SINGLE.items():
        shutil.copyfile(os.path.join(SRC, src), os.path.join(OUT, name + ".png"))
    # У художника персонажи нарисованы лицом к камере: заглушки спины и бока убираем,
    # тогда игра берёт фронтальные кадры для всех направлений.
    for who in ("player", "enemy"):
        for view in ("down", "up", "side", "roll", "idle"):
            remove(f"{who}_{view}_*.png")
    count = len(SINGLE)
    for folder, pattern, name in ANIMS:
        i = 1
        while os.path.exists(os.path.join(SRC, folder, pattern.format(i))):
            shutil.copyfile(os.path.join(SRC, folder, pattern.format(i)), os.path.join(OUT, f"{name}_{i - 1}.png"))
            i += 1
            count += 1

    # Враги выживания в стиле художника: бегун зеленовато-трупный с красными глазами,
    # громила тёмно-красный. Размер громилы игра увеличивает сама.
    variants = {
        "runner": dict(body_hue=0.27, body_sat=0.28, body_light=0.95, eye=(230, 60, 60)),
        "brute": dict(body_hue=0.0, body_sat=0.45, body_light=0.75, eye=(255, 200, 40)),
    }
    for kind, opts in variants.items():
        remove(f"{kind}_*.png")
        for base in ("enemy_down", "enemy_idle", "enemy_roll"):
            for p in sorted(glob.glob(os.path.join(OUT, base + "_*.png"))):
                frame = os.path.basename(p)[len(base) + 1:-4]
                view = base.split("_")[1]
                recolor(Image.open(p), **opts).save(os.path.join(OUT, f"{kind}_{view}_{frame}.png"))
                count += 1
        recolor(Image.open(os.path.join(OUT, "enemy_dead.png")), **opts).save(os.path.join(OUT, f"{kind}_dead.png"))
        count += 1
    print("спрайтов разложено:", count)


if __name__ == "__main__":
    main()
