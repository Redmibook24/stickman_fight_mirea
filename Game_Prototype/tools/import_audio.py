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


SFX = {
    # оружие
    "shot_pistol": [retro("Weapons/Single Shot Sounds", f"sfx_weapon_singleshot{i}.wav") for i in (10, 13, 17, 21)],
    "shot_shotgun": [retro("Weapons/Shotgun", f"sfx_weapon_shotgun{i}.wav") for i in (1, 3)],
    "shell": [kenney("impact-sounds", f"impactMetal_light_00{i}.ogg") for i in range(5)],
    "empty": [retro("Weapons/Out of Ammo", f"sfx_wpn_noammo{i}.wav") for i in (1, 2, 3)],
    "swing": [retro("Weapons/Melee", f"sfx_wpn_sword{i}.wav") for i in (1, 2, 3)],
    "punch": [kenney("impact-sounds", f"impactPunch_medium_00{i}.ogg") for i in range(5)],
    "bat_hit": [kenney("impact-sounds", f"impactPunch_heavy_00{i}.ogg") for i in range(5)],
    "hit_wall": [kenney("impact-sounds", f"impactPlate_light_00{i}.ogg") for i in range(5)],
    # бойцы
    "hit": [retro("General Sounds/Simple Damage Sounds", f"sfx_damage_hit{i}.wav") for i in (1, 3, 7, 10)],
    "hurt": [retro("General Sounds/Negative Sounds", f"sfx_sounds_damage{i}.wav") for i in (1, 2, 3)],
    "death": [retro("Death Screams/Human", f"sfx_deathscream_human{i}.wav") for i in (4, 6, 8, 9, 11)],
    "player_death": [retro("Death Screams/Human", "sfx_deathscream_human13.wav")],
    "alert": [kenney("digital-audio", "highUp.ogg")],
    "step_grass": [kenney("impact-sounds", f"footstep_grass_00{i}.ogg") for i in range(5)],
    "step_floor": [kenney("impact-sounds", f"footstep_wood_00{i}.ogg") for i in range(5)],
    "roll": [kenney("rpg-audio", f"cloth{i}.ogg") for i in range(1, 5)],
    # предметы и очки
    "pickup_gun": [retro("Weapons/Out of Ammo", "sfx_wpn_reload.wav")],
    "pickup_melee": [kenney("rpg-audio", f"drawKnife{i}.ogg") for i in range(1, 4)],
    "heal": [retro("General Sounds/Positive Sounds", "sfx_sounds_powerup2.wav")],
    "score": [retro("General Sounds/Coins", f"sfx_coin_double{i}.wav") for i in (1, 2, 3)],
    "clear": [retro("General Sounds/Fanfares", "sfx_sounds_fanfare1.wav")],
    "fail": [retro("General Sounds/Negative Sounds", "sfx_sounds_negative2.wav")],
    # интерфейс
    "ui_hover": [retro("General Sounds/Menu Sounds", "sfx_menu_move1.wav")],
    "ui_click": [retro("General Sounds/Menu Sounds", "sfx_menu_select2.wav")],
    "ui_back": [kenney("interface-sounds", "back_001.ogg")],
    "pause_in": [retro("General Sounds/Pause Sounds", "sfx_sounds_pause3_in.wav")],
    "pause_out": [retro("General Sounds/Pause Sounds", "sfx_sounds_pause3_out.wav")],
}

MUSIC = {
    "music_menu": chip("Title Screen"),
    "music_game_0": chip("Level 1"),
    "music_game_1": chip("Level 2"),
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
