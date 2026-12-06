# -*- coding: utf-8 -*-
"""
Запись геймплея для художника: игру проходит автопилот, каждый кадр сохраняется в PNG,
затем кадры склеиваются в MP4 (ffmpeg из пакета imageio-ffmpeg).
Запуск из папки Game_Prototype:  python tools/record_gameplay.py [выходной.mp4]
"""
import glob
import os
import shutil
import subprocess
import sys
import tempfile

import imageio_ffmpeg

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
EXE = os.path.join(ROOT, "Builds", "Windows", "StickmanFight.exe")
OUT = os.path.abspath(sys.argv[1]) if len(sys.argv) > 1 else os.path.join(ROOT, "Builds", "gameplay.mp4")
FPS = 30

frames = tempfile.mkdtemp(prefix="stickman_frames_")
log = os.path.join(frames, "player.log")
print("кадры:", frames)
subprocess.run([EXE, "-single", "-autopilot", "-rounds", "2", "-capture", frames, "-fps", str(FPS), "-quitafter", "600",
                "-screen-width", "1280", "-screen-height", "720", "-screen-fullscreen", "0", "-logFile", log],
               check=False, timeout=900)
count = len(glob.glob(os.path.join(frames, "frame_*.png")))
print("кадров записано:", count, f"({count / FPS:.0f} с)")
if count == 0:
    sys.exit("кадров нет, смотри " + log)

ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-framerate", str(FPS),
                "-i", os.path.join(frames, "frame_%05d.png"),
                "-c:v", "libx264", "-pix_fmt", "yuv420p", "-crf", "20", OUT], check=True)
print("видео:", OUT, f"{os.path.getsize(OUT) / 1e6:.1f} МБ")
with open(log, encoding="utf-8", errors="replace") as f:
    for line in f:
        if line.startswith("[Game "):
            print(line.rstrip())
shutil.rmtree(frames, ignore_errors=True)
