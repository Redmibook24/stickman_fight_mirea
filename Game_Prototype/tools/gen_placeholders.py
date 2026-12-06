# -*- coding: utf-8 -*-
"""
Генератор заглушек для прототипа: пиксельные спрайты и звуки.

Имена файлов совпадают с теми, что рисует художник (docs/Sprites.md). Готовый рисунок
просто кладётся поверх заглушки с тем же именем, код ничего менять не нужно.
Запуск:  python tools/gen_placeholders.py [--force]
Без --force существующие файлы не перезаписываются, чтобы не затереть нарисованное.
"""
import math
import os
import random
import struct
import sys
import wave

from PIL import Image, ImageDraw

ROOT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Game", "Resources")
SPR = os.path.join(ROOT, "Sprites")
AUD = os.path.join(ROOT, "Audio")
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
    cross = Image.new("RGBA", (16, 16), (0, 0, 0, 0))
    d = ImageDraw.Draw(cross)
    pink = hexc("#ff3d9a")
    d.ellipse([3, 3, 12, 12], outline=pink)
    for a, b in (((7, 0), (8, 4)), ((7, 11), (8, 15)), ((0, 7), (4, 8)), ((11, 7), (15, 8))):
        d.rectangle([a, b], fill=pink)
    save(cross, "crosshair")


# ---------------- звук ----------------
RATE = 22050


def write_wav(name, samples):
    path = os.path.join(AUD, name + ".wav")
    if os.path.exists(path) and not FORCE:
        return
    with wave.open(path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(b"".join(struct.pack("<h", int(max(-1, min(1, s)) * 32000)) for s in samples))


def noise_burst(dur, decay, lowpass=0.5, seed=1):
    rnd = random.Random(seed)
    out, prev = [], 0.0
    n = int(RATE * dur)
    for i in range(n):
        v = rnd.uniform(-1, 1)
        prev = prev + lowpass * (v - prev)
        out.append(prev * math.exp(-i / (RATE * decay)))
    return out


def tone(freq0, freq1, dur, decay, shape="sin"):
    out, ph = [], 0.0
    n = int(RATE * dur)
    for i in range(n):
        f = freq0 + (freq1 - freq0) * i / n
        ph += 2 * math.pi * f / RATE
        v = math.sin(ph) if shape == "sin" else (1.0 if math.sin(ph) > 0 else -1.0) * 0.6
        out.append(v * math.exp(-i / (RATE * decay)))
    return out


def mix(*parts):
    n = max(len(p) for p in parts)
    return [sum(p[i] if i < len(p) else 0 for p in parts) for i in range(n)]


def music():
    """Короткий синтвейв-луп 8 тактов: бас, бочка, хэт. Только для атмосферы прототипа."""
    bpm, bars = 112, 8
    beat = 60 / bpm
    n = int(RATE * beat * 4 * bars)
    out = [0.0] * n
    roots = [55.0, 55.0, 65.41, 49.0, 55.0, 55.0, 73.42, 61.74]
    for bar in range(bars):
        for step in range(8):
            t0 = int(RATE * (bar * 4 + step * 0.5) * beat)
            f = roots[bar] * (2 if step % 4 == 3 else 1)
            for i, v in enumerate(tone(f, f, beat * 0.45, 0.12, "sq")):
                if t0 + i < n:
                    out[t0 + i] += v * 0.22
        for b in range(4):
            t0 = int(RATE * (bar * 4 + b) * beat)
            for i, v in enumerate(tone(120, 40, 0.18, 0.06)):
                if t0 + i < n:
                    out[t0 + i] += v * 0.5
            th = t0 + int(RATE * beat * 0.5)
            for i, v in enumerate(noise_burst(0.05, 0.012, 0.9, seed=b)):
                if th + i < n:
                    out[th + i] += v * 0.12
    return out


def sounds():
    os.makedirs(AUD, exist_ok=True)
    write_wav("shot_pistol", mix(noise_burst(0.25, 0.05, 0.6), tone(180, 60, 0.15, 0.04)))
    write_wav("shot_shotgun", mix(noise_burst(0.45, 0.1, 0.4, 2), tone(120, 40, 0.3, 0.08)))
    write_wav("swing", noise_burst(0.18, 0.08, 0.15, 3))
    write_wav("hit", mix(noise_burst(0.15, 0.04, 0.3, 4), tone(220, 90, 0.12, 0.03)))
    write_wav("hit_wall", noise_burst(0.08, 0.02, 0.8, 5))
    write_wav("death", mix(noise_burst(0.4, 0.12, 0.2, 6), tone(300, 60, 0.4, 0.15)))
    write_wav("pickup", tone(660, 990, 0.12, 0.08))
    write_wav("empty", tone(1200, 1200, 0.03, 0.01, "sq"))
    write_wav("clear", mix(tone(440, 440, 0.6, 0.3), tone(554, 554, 0.6, 0.3), tone(659, 659, 0.8, 0.4)))
    write_wav("music", music())


if __name__ == "__main__":
    sprites()
    sounds()
    print("ok:", SPR, AUD)
