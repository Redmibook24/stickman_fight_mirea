# -*- coding: utf-8 -*-
"""
Раскладывает свободные звуки (CC0) по событиям игры: Assets/Game/Resources/Audio/<событие>_<n>.
Несколько вариантов одного события игра выбирает случайно, чтобы частые звуки не надоедали.
Музыка перекодируется в OGG (ffmpeg из imageio-ffmpeg), иначе WAV-треки весят по 10 МБ.

Источники (все CC0, список и ссылки в docs/Audio_Credits.md):
  kenney_*  наборы Kenney: impact-sounds, rpg-audio, digital-audio, interface-sounds
  retro     The Essential Retro Video Game Sound Effects Collection, Juhani Junkala
  chip      5 Chiptunes (Action), Juhani Junkala

Запуск: python tools/import_audio.py <папка с распакованными наборами>
В папке ожидаются x_impact-sounds, x_rpg-audio, x_digital-audio, x_interface-sounds, x_retro, x_chip.
"""
import glob
import os
import shutil
import subprocess
import sys

import imageio_ffmpeg

SRC = sys.argv[1]
OUT = os.path.join(os.path.dirname(__file__), "..", "Assets", "Game", "Resources", "Audio")
RETRO = glob.glob(os.path.join(glob.escape(SRC), "x_retro", "*"))[0]
CHIP = os.path.join(SRC, "x_chip")


def kenney(pack, name):
    return os.path.join(SRC, "x_" + pack, "Audio", name)


def retro(folder, name):
    return os.path.join(RETRO, folder, name)


def chip(name):
    return os.path.join(CHIP, f"Juhani Junkala [Retro Game Music Pack] {name}.wav")


# Выбор команды по странице прослушивания (06.12.2026). Для шагов, гильз и попаданий в стену
# оставлены пять вариаций того же звука: они звучат часто, и одинаковый повтор режет слух.
SFX = {
    # оружие
    "shot_pistol": [retro("Weapons/Single Shot Sounds", "sfx_weapon_singleshot21.wav")],
    "shot_shotgun": [retro("Weapons/Shotgun", "sfx_weapon_shotgun3.wav")],
    "shell": [kenney("impact-sounds", f"impactTin_medium_00{i}.ogg") for i in range(5)],
    "empty": [kenney("rpg-audio", "metalClick.ogg")],
    "swing": [retro("Weapons/Melee", "sfx_wpn_sword3.wav")],
    "punch": [retro("Weapons/Melee", "sfx_wpn_punch1.wav")],
    "bat_hit": [retro("Weapons/Melee", "sfx_wpn_punch3.wav")],
    "hit_wall": [kenney("impact-sounds", f"impactPlate_light_00{i}.ogg") for i in range(5)],
    "explosion": [retro("Explosions/Medium Length", f"sfx_exp_medium{i}.wav") for i in (2, 5)],
    # бойцы
    "hit": [retro("General Sounds/Simple Damage Sounds", "sfx_damage_hit1.wav")],
    "hurt": [retro("General Sounds/Negative Sounds", "sfx_sounds_damage1.wav")],
    "death": [retro("Death Screams/Human", "sfx_deathscream_human4.wav")],
    "player_death": [retro("General Sounds/Negative Sounds", "sfx_sounds_negative1.wav")],
    "alert": [kenney("digital-audio", "highUp.ogg")],
    "step_grass": [kenney("impact-sounds", f"footstep_grass_00{i}.ogg") for i in range(5)],
    "step_floor": [kenney("impact-sounds", f"footstep_concrete_00{i}.ogg") for i in range(5)],
    "roll": [kenney("rpg-audio", "cloth1.ogg")],
    # предметы и очки
    "pickup_gun": [kenney("rpg-audio", "metalLatch.ogg")],
    "pickup_melee": [kenney("rpg-audio", "drawKnife2.ogg")],
    "heal": [retro("General Sounds/Positive Sounds", "sfx_sounds_powerup2.wav")],
    "score": [retro("General Sounds/Coins", "sfx_coin_double1.wav")],
    "clear": [retro("General Sounds/Fanfares", "sfx_sounds_fanfare3.wav")],
    "fail": [retro("General Sounds/Negative Sounds", "sfx_sounds_negative2.wav")],
    # интерфейс
    "ui_hover": [kenney("interface-sounds", "tick_001.ogg")],
    "ui_click": [retro("General Sounds/Menu Sounds", "sfx_menu_select2.wav")],
    "ui_back": [kenney("interface-sounds", "back_001.ogg")],
    "pause_in": [retro("General Sounds/Pause Sounds", "sfx_sounds_pause5_in.wav")],
    "pause_out": [retro("General Sounds/Pause Sounds", "sfx_sounds_pause5_out.wav")],
}

MUSIC = {
    "music_menu": chip("Title Screen"),
    "music_game": chip("Level 1"),
}


def main():
    os.makedirs(OUT, exist_ok=True)
    # Старые синтезированные заглушки больше не нужны.
    for f in os.listdir(OUT):
        os.remove(os.path.join(OUT, f))
    count = 0
    for event, files in SFX.items():
        for i, src in enumerate(files):
            if not os.path.exists(src):
                sys.exit("нет файла: " + src)
            ext = os.path.splitext(src)[1]
            shutil.copyfile(src, os.path.join(OUT, f"{event}_{i}{ext}"))
            count += 1
    ffmpeg = imageio_ffmpeg.get_ffmpeg_exe()
    for name, src in MUSIC.items():
        subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-i", src, "-c:a", "libvorbis", "-q:a", "4",
                        os.path.join(OUT, name + ".ogg")], check=True)
        count += 1
    size = sum(os.path.getsize(os.path.join(OUT, f)) for f in os.listdir(OUT))
    print(f"событий {len(SFX)}, файлов {count}, {size / 1e6:.1f} МБ")


if __name__ == "__main__":
    main()
