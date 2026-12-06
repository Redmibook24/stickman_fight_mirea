using System.Collections.Generic;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Палитра прототипа. Неоновые розовый и бирюзовый на тёмно-фиолетовом фоне:
    /// контрастно и читается сверху, а художнику задаёт общий тон для спрайтов.
    /// </summary>
    public static class Palette
    {
        public static readonly Color Background = new Color32(0x1a, 0x0f, 0x1f, 0xff);
        public static readonly Color Pink = new Color32(0xff, 0x3d, 0x9a, 0xff);
        public static readonly Color Cyan = new Color32(0x3f, 0xd0, 0xc9, 0xff);
        public static readonly Color Yellow = new Color32(0xff, 0xe0, 0x66, 0xff);
        public static readonly Color Blood = new Color32(0xa3, 0x12, 0x2a, 0xff);
        public static readonly Color Text = new Color32(0xf7, 0xf1, 0xff, 0xff);
        public static readonly Color Dim = new Color32(0x9a, 0x8a, 0xb0, 0xff);
        public static readonly Color Player2 = new Color(1f, 0.75f, 0.45f);
    }

    /// <summary>
    /// Спрайты грузятся по имени файла из Resources/Sprites. Так художник заменяет картинку,
    /// просто положив PNG с тем же именем, без правки сцены и префабов.
    /// </summary>
    public static class Art
    {
        public const float PixelsPerUnit = 16f;

        static readonly Dictionary<string, Sprite> s_Cache = new Dictionary<string, Sprite>();
        static readonly Dictionary<string, Sprite[]> s_Frames = new Dictionary<string, Sprite[]>();
        static Sprite s_Missing;
        static Material s_Unlit;

        /// <summary>Неосвещаемый материал спрайтов: в сцене нет 2D-света, цвета берутся как нарисованы.</summary>
        public static Material SpriteMaterial
        {
            get
            {
                // Материал лежит в Resources: шейдер, найденный только по имени, сборка выбросила бы.
                if (s_Unlit == null)
                    s_Unlit = Resources.Load<Material>("SpriteUnlit");
                if (s_Unlit == null)
                {
                    var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                    if (shader == null)
                        shader = Shader.Find("Sprites/Default");
                    s_Unlit = new Material(shader);
                }
                return s_Unlit;
            }
        }

        public static Sprite Get(string name)
        {
            if (s_Cache.TryGetValue(name, out var s))
                return s;
            s = Resources.Load<Sprite>("Sprites/" + name);
            if (s == null)
            {
                Debug.LogWarning($"[Art] нет спрайта {name}, рисуем пустой квадрат");
                s = Missing();
            }
            s_Cache[name] = s;
            return s;
        }

        /// <summary>Кадры анимации name_0, name_1 ... подряд, пока файлы есть.</summary>
        public static Sprite[] Frames(string name)
        {
            if (s_Frames.TryGetValue(name, out var frames))
                return frames;
            var list = new List<Sprite>();
            for (int i = 0; i < 32; i++)
            {
                var s = Resources.Load<Sprite>($"Sprites/{name}_{i}");
                if (s == null)
                    break;
                list.Add(s);
            }
            if (list.Count == 0)
                list.Add(Get(name));
            frames = list.ToArray();
            s_Frames[name] = frames;
            return frames;
        }

        /// <summary>Как Frames, но для необязательных анимаций: null, если художник их ещё не нарисовал.</summary>
        public static Sprite[] TryFrames(string name)
        {
            return Resources.Load<Sprite>($"Sprites/{name}_0") != null ? Frames(name) : null;
        }

        public static SpriteRenderer Renderer(Transform parent, string name, string sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = SpriteMaterial;
            sr.sprite = sprite != null ? Get(sprite) : null;
            sr.sortingOrder = order;
            return sr;
        }

        static Sprite Missing()
        {
            if (s_Missing == null)
            {
                var tex = new Texture2D(16, 16) { filterMode = FilterMode.Point };
                var px = new Color[256];
                for (int i = 0; i < px.Length; i++)
                    px[i] = Color.magenta;
                tex.SetPixels(px);
                tex.Apply();
                s_Missing = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), PixelsPerUnit);
            }
            return s_Missing;
        }
    }

    /// <summary>
    /// Порядок отрисовки. Пол, кровь и трупы лежат ниже всего; всё, что стоит (бойцы, стены,
    /// ящики, деревья), сортируется по глубине: чем ниже на экране, тем ближе к камере.
    /// </summary>
    public static class Layers
    {
        /// <summary>Глубина для предмета, стоящего в точке y. Шаг 4 оставляет место оружию и вспышке.</summary>
        public static int Depth(float y) => 1000 - Mathf.RoundToInt(y * 16f) * 4;

        public const int Ground = -100;
        public const int Decal = -50;
        public const int Pickup = -20;
        public const int Corpse = -10;
        public const int Character = 10;
        public const int Weapon = 11;
        public const int Bullet = 20;
        public const int Wall = 30;
        public const int Tree = 40;
        public const int Flash = 50;
    }

    /// <summary>Звуки: пул источников, чтобы частая стрельба не обрывала предыдущие выстрелы.</summary>
    public static class Sfx
    {
        static readonly Dictionary<string, AudioClip> s_Clips = new Dictionary<string, AudioClip>();
        static AudioSource[] s_Pool;
        static int s_Next;
        static AudioSource s_Music;

        public static float Volume = 0.8f;

        static void Ensure()
        {
            if (s_Pool != null && s_Pool[0] != null)
                return;
            var host = new GameObject("Sfx");
            Object.DontDestroyOnLoad(host);
            s_Pool = new AudioSource[16];
            for (int i = 0; i < s_Pool.Length; i++)
            {
                s_Pool[i] = host.AddComponent<AudioSource>();
                s_Pool[i].playOnAwake = false;
            }
            s_Music = host.AddComponent<AudioSource>();
            s_Music.loop = true;
            s_Music.volume = 0.35f;
        }

        static AudioClip Clip(string name)
        {
            if (!s_Clips.TryGetValue(name, out var c))
            {
                c = Resources.Load<AudioClip>("Audio/" + name);
                s_Clips[name] = c;
            }
            return c;
        }

        public static void Play(string name, float volume = 1f, float pitchJitter = 0.08f)
        {
            Ensure();
            var clip = Clip(name);
            if (clip == null)
                return;
            var src = s_Pool[s_Next];
            s_Next = (s_Next + 1) % s_Pool.Length;
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.PlayOneShot(clip, volume * Volume);
        }

        /// <summary>Звук в мире: тише с расстоянием от камеры, далёкие выстрелы почти не слышны.</summary>
        public static void PlayAt(string name, Vector2 pos, float volume = 1f)
        {
            var cam = Camera.main;
            float k = 1f;
            if (cam != null)
                k = Mathf.Clamp01(1.2f - Vector2.Distance(cam.transform.position, pos) / 22f);
            if (k > 0.02f)
                Play(name, volume * k);
        }

        public static void Music(bool on)
        {
            Ensure();
            if (on && !s_Music.isPlaying)
            {
                s_Music.clip = Clip("music");
                if (s_Music.clip != null)
                    s_Music.Play();
            }
            else if (!on)
                s_Music.Stop();
        }
    }
}
