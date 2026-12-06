using System;
using System.Collections.Generic;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Настройки игрока: ник, цвет ника, громкость, экран, тряска. Хранятся в PlayerPrefs
    /// на этом компьютере и применяются сразу при изменении.
    /// </summary>
    public static class Settings
    {
        public const int MaxNickLength = 14;

        public static string Nick
        {
            get
            {
                string n = PlayerPrefs.GetString("nick", "");
                if (string.IsNullOrWhiteSpace(n))
                {
                    // Первый запуск: случайный ник, чтобы в сети игроки сразу различались.
                    n = "Жердяй" + UnityEngine.Random.Range(10, 100);
                    PlayerPrefs.SetString("nick", n);
                }
                return n;
            }
            set
            {
                string n = (value ?? "").Replace("|", " ").Trim();
                if (n.Length > MaxNickLength)
                    n = n.Substring(0, MaxNickLength);
                if (n.Length > 0)
                    PlayerPrefs.SetString("nick", n);
            }
        }

        public static int NickColor
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("nick_color", 0), 0, Palette.NickColors.Length - 1);
            set => PlayerPrefs.SetInt("nick_color", value);
        }

        public static float Master { get => PlayerPrefs.GetFloat("vol_master", 0.9f); set { PlayerPrefs.SetFloat("vol_master", value); Apply(); } }
        public static float Music { get => PlayerPrefs.GetFloat("vol_music", 0.4f); set { PlayerPrefs.SetFloat("vol_music", value); Apply(); } }
        public static float Effects { get => PlayerPrefs.GetFloat("vol_sfx", 0.8f); set { PlayerPrefs.SetFloat("vol_sfx", value); Apply(); } }

        /// <summary>Сила тряски экрана, 0 выключает её (кого-то от тряски укачивает).</summary>
        public static float Shake { get => PlayerPrefs.GetFloat("shake", 1f); set => PlayerPrefs.SetFloat("shake", value); }

        public static bool Fullscreen
        {
            // По умолчанию полный экран: игра открывается как обычная игра, на весь монитор.
            get => PlayerPrefs.GetInt("fullscreen", 1) == 1;
            set { PlayerPrefs.SetInt("fullscreen", value ? 1 : 0); ApplyScreen(); }
        }

        public static bool VSync
        {
            get => PlayerPrefs.GetInt("vsync", 1) == 1;
            set { PlayerPrefs.SetInt("vsync", value ? 1 : 0); ApplyScreen(); }
        }

        public static readonly int[] FpsOptions = { 60, 120, 144, 240, 0 };
        public static int FpsLimit
        {
            get => PlayerPrefs.GetInt("fps", 120);
            set { PlayerPrefs.SetInt("fps", value); ApplyScreen(); }
        }

        /// <summary>Разрешение рабочего стола Windows: с ним игра запускается по умолчанию.</summary>
        public static Vector2Int Desktop => new Vector2Int(Display.main.systemWidth, Display.main.systemHeight);

        /// <summary>
        /// Разрешения монитора без повторов по частоте, от меньшего к большему. Разрешение рабочего
        /// стола есть всегда, даже если драйвер его не перечислил (бывает с экранами 16:10).
        /// </summary>
        public static List<Vector2Int> Resolutions()
        {
            var list = new List<Vector2Int>();
            foreach (var r in Screen.resolutions)
            {
                var v = new Vector2Int(r.width, r.height);
                if (v.x >= 960 && !list.Contains(v))
                    list.Add(v);
            }
            if (!list.Contains(Desktop) && Desktop.x > 0)
                list.Add(Desktop);
            if (list.Count == 0)
                list.Add(new Vector2Int(1280, 720));
            list.Sort((a, b) => (a.x * a.y).CompareTo(b.x * b.y));
            return list;
        }

        public static Vector2Int Resolution
        {
            get => new Vector2Int(PlayerPrefs.GetInt("res_w", Desktop.x), PlayerPrefs.GetInt("res_h", Desktop.y));
            set { PlayerPrefs.SetInt("res_w", value.x); PlayerPrefs.SetInt("res_h", value.y); ApplyScreen(); }
        }

        public static void Apply()
        {
            AudioListener.volume = Master;
            Sfx.Volume = Effects;
            Sfx.MusicVolume = Music;
            Sfx.ApplyVolumes();
        }

        /// <summary>
        /// Применяет экран. Ключи запуска -screen-width и -screen-fullscreen (проверочные прогоны,
        /// запись видео) важнее настроек: тогда размер окна не трогаем.
        /// </summary>
        public static void ApplyScreen()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "-capture") >= 0)
                return; // запись видео сама задаёт частоту кадров
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync || FpsLimit == 0 ? -1 : FpsLimit;
            foreach (string a in Environment.GetCommandLineArgs())
                if (a == "-screen-width" || a == "-screen-fullscreen")
                    return;
            var res = Resolution;
            Screen.SetResolution(res.x, res.y, Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        public static void Save() => PlayerPrefs.Save();

        public static string FpsLabel(int fps) => fps == 0 ? "без ограничения" : fps.ToString();

        public static T Next<T>(IList<T> options, T current)
        {
            int i = options.IndexOf(current);
            return options[(i + 1) % options.Count];
        }
    }
}
