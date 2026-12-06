# -*- coding: utf-8 -*-
"""
Видео геймплея по минуте на каждый режим. Играют автопилоты: в выживании один,
в PvP и захвате точки хост с записью и второй игрок, который находит игру поиском в сети.
Запуск из папки Game_Prototype:  python tools/record_modes.py <папка для mp4> [survival,pvp,koth]
"""
import glob
import os
import shutil
import subprocess
import sys
import tempfile
import time

import imageio_ffmpeg

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
EXE = os.path.join(ROOT, "Builds", "Windows", "StickmanFight.exe")
OUT = os.path.abspath(sys.argv[1]) if len(sys.argv) > 1 else os.path.join(ROOT, "Builds")
FPS, SECONDS = 30, 60
MODES = [("survival", "выживание"), ("pvp", "каждый_за_себя"), ("koth", "захват_точки")]
WINDOW = ["-screen-width", "1280", "-screen-height", "720", "-screen-fullscreen", "0"]

ONLY = sys.argv[2].split(",") if len(sys.argv) > 2 else None  # например: pvp,koth

for mode, title in MODES:
    if ONLY and mode not in ONLY:
        continue
    frames = tempfile.mkdtemp(prefix="stickman_" + mode + "_")
    rec = ["-capture", frames, "-fps", str(FPS), "-realtime", "-quitafter", str(SECONDS + 2), "-autopilot",
           "-nick", "Тень", "-color", "0", "-rounds", "5"] + WINDOW
    if mode == "survival":
        host = subprocess.Popen([EXE, "-single"] + rec)
        client = None
    else:
        host = subprocess.Popen([EXE, "-host", "-mode", mode, "-port", "7795", "-logFile", os.path.join(frames, "host.log")] + rec)
        time.sleep(3)  # хост успевает подняться, клиент находит его с первого поиска
        client = subprocess.Popen([EXE, "-findjoin", "-logFile", os.path.join(frames, "client.log"), "-autopilot", "-quitafter", str(SECONDS + 8),
                                   "-nick", "Кость", "-color", "1", "-screen-width", "640", "-screen-height", "360",
                                   "-screen-fullscreen", "0"])
    host.wait(timeout=SECONDS + 120)
    if client:
        client.wait(timeout=60)
    count = len(glob.glob(os.path.join(frames, "frame_*.png")))
    out = os.path.join(OUT, f"геймплей_{title}.mp4")
    # Кадры снимаются в реальном времени, но запись тормозит игру: фактическая частота ниже 30.
    # Склеиваем с ней же, чтобы минута игры была минутой видео, а не ускорялась.
    real_fps = max(10.0, count / (SECONDS + 2))
    subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-y", "-loglevel", "error", "-framerate", f"{real_fps:.2f}",
                    "-i", os.path.join(frames, "frame_%05d.png"), "-t", str(SECONDS),
                    "-r", str(FPS), "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "20", out], check=True)
    print(f"{title}: кадров {count} ({count / FPS:.0f} с), {out} {os.path.getsize(out) / 1e6:.1f} МБ")
    for log in ("host.log", "client.log"):
        p = os.path.join(frames, log)
        if os.path.exists(p):
            for line in open(p, encoding="utf-8", errors="replace"):
                if "профиль" in line or "ником" in line:
                    print("  ", log, line.strip())
    shutil.rmtree(frames, ignore_errors=True)
