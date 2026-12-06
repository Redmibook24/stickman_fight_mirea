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
        // Палитра взята из спрайтов художника: пурпур стен, жёлтые глаза существ, костяной
        // цвет врагов на почти чёрно-фиолетовом фоне. Имена полей остались от первой палитры.
        public static readonly Color Background = new Color32(0x14, 0x0d, 0x18, 0xff);
        public static readonly Color Pink = new Color32(0xc6, 0x4f, 0xc4, 0xff);   // пурпур, основной акцент
        public static readonly Color Cyan = new Color32(0xf5, 0xe2, 0x3c, 0xff);   // жёлтый, второй акцент
        public static readonly Color Yellow = new Color32(0xff, 0xb8, 0x4a, 0xff); // янтарный: очки, предупреждения
        public static readonly Color Blood = new Color32(0x8e, 0x1d, 0x1d, 0xff);
        public static readonly Color Text = new Color32(0xec, 0xe6, 0xd0, 0xff);   // костяной
        public static readonly Color Dim = new Color32(0xa0, 0x97, 0xa8, 0xff);

        /// <summary>Цвета кофты на выбор в меню. Первый совпадает с тем, каким её рисует художник.</summary>
        public static readonly Color[] Jackets =
        {
            new Color32(0x3f, 0xd0, 0xc9, 0xff), // бирюзовый
            new Color32(0xff, 0x3d, 0x9a, 0xff), // розовый
            new Color32(0xff, 0xd8, 0x3a, 0xff), // жёлтый
            new Color32(0x63, 0xd6, 0x4f, 0xff), // зелёный
            new Color32(0xff, 0x8c, 0x2e, 0xff), // оранжевый
            new Color32(0x9b, 0x5c, 0xff, 0xff), // фиолетовый
            new Color32(0xe8, 0x33, 0x3a, 0xff), // красный
            new Color32(0xf2, 0xf2, 0xf2, 0xff), // белый
        };

        public static Color Jacket(int index) => Jackets[Mathf.Clamp(index, 0, Jackets.Length - 1)];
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

        static readonly Dictionary<(Sprite, int), Sprite> s_Recolored = new Dictionary<(Sprite, int), Sprite>();

        /// <summary>
        /// Перекраска кофты: пиксели бирюзового цвета (как кофта нарисована) получают выбранный цвет,
        /// светотень сохраняется. Остальное (кожа, волосы, штаны) не меняется. Так один набор
        /// спрайтов даёт игроков любого цвета, и художнику не нужно рисовать маски.
        /// </summary>
        public static Sprite Recolor(Sprite src, Color target)
        {
            if (src == null || target == Palette.Jackets[0])
                return src;
            var key = (src, target.GetHashCode());
            if (s_Recolored.TryGetValue(key, out var done))
                return done;
            var tex = src.texture;
            if (!tex.isReadable)
                return src; // старый импорт без чтения пикселей: оставляем как есть
            Rect r = src.textureRect;
            int w = (int)r.width, h = (int)r.height;
            Color[] px = tex.GetPixels((int)r.x, (int)r.y, w, h);
            Color.RGBToHSV(Palette.Jackets[0], out float keyHue, out _, out float keyV);
            Color.RGBToHSV(target, out float th, out float ts, out float tv);
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].a < 0.01f)
                    continue;
                Color.RGBToHSV(px[i], out float ph, out float ps, out float pv);
                if (ps < 0.3f || Mathf.Abs(Mathf.DeltaAngle(ph * 360f, keyHue * 360f)) > 22f)
                    continue;
                Color c = Color.HSVToRGB(th, ts, Mathf.Clamp01(pv / keyV * tv));
                c.a = px[i].a;
                px[i] = c;
            }
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            copy.SetPixels(px);
            copy.Apply();
            var sprite = Sprite.Create(copy, new Rect(0, 0, w, h),
                new Vector2(src.pivot.x / src.rect.width, src.pivot.y / src.rect.height), src.pixelsPerUnit);
            s_Recolored[key] = sprite;
            return sprite;
        }

        public static Sprite[] Recolor(Sprite[] frames, Color target)
        {
            var result = new Sprite[frames.Length];
            for (int i = 0; i < frames.Length; i++)
                result[i] = Recolor(frames[i], target);
            return result;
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

    /// <summary>
    /// Звуки. У события несколько вариантов (shot_pistol_0, shot_pistol_1 ...), каждый раз
    /// играет случайный с небольшим разбросом высоты: частые звуки не сливаются в одну ноту.
    /// Пул источников нужен, чтобы очередь выстрелов не обрывала предыдущие.
    /// Все файлы CC0, список источников в docs/Audio_Credits.md.
    /// </summary>
    public static class Sfx
    {
        static readonly Dictionary<string, AudioClip[]> s_Clips = new Dictionary<string, AudioClip[]>();
        static AudioSource[] s_Pool;
        static int s_Next;
        static AudioSource s_Music;
        static string s_Track;

        /// <summary>Громкость эффектов и музыки из настроек (0-1). Общая громкость идёт через AudioListener.</summary>
        public static float Volume = 0.8f;
        public static float MusicVolume = 0.32f;

        public static void ApplyVolumes()
        {
            if (s_Music != null)
                s_Music.volume = MusicVolume;
        }

        static void Ensure()
        {
            if (s_Pool != null && s_Pool[0] != null)
                return;
            var host = new GameObject("Sfx");
            Object.DontDestroyOnLoad(host);
            s_Pool = new AudioSource[24];
            for (int i = 0; i < s_Pool.Length; i++)
            {
                s_Pool[i] = host.AddComponent<AudioSource>();
                s_Pool[i].playOnAwake = false;
            }
            s_Music = host.AddComponent<AudioSource>();
            s_Music.loop = true;
            s_Music.volume = MusicVolume;
        }

        static AudioClip[] Clips(string name)
        {
            if (s_Clips.TryGetValue(name, out var list))
                return list;
            var found = new List<AudioClip>();
            for (int i = 0; i < 16; i++)
            {
                var c = Resources.Load<AudioClip>($"Audio/{name}_{i}");
                if (c == null) break;
                found.Add(c);
            }
            if (found.Count == 0)
            {
                var single = Resources.Load<AudioClip>("Audio/" + name);
                if (single != null) found.Add(single);
                else Debug.LogWarning($"[Sfx] нет звука {name}");
            }
            list = found.ToArray();
            s_Clips[name] = list;
            return list;
        }

        public static void Play(string name, float volume = 1f, float pitchJitter = 0.06f, float pitch = 1f)
        {
            Ensure();
            var clips = Clips(name);
            if (clips.Length == 0)
                return;
            var src = s_Pool[s_Next];
            s_Next = (s_Next + 1) % s_Pool.Length;
            src.pitch = pitch * (1f + Random.Range(-pitchJitter, pitchJitter));
            src.PlayOneShot(clips[Random.Range(0, clips.Length)], volume * Volume);
        }

        /// <summary>Звук в мире: тише с расстоянием от камеры, далёкие выстрелы почти не слышны.</summary>
        public static void PlayAt(string name, Vector2 pos, float volume = 1f, float pitch = 1f)
        {
            var cam = Camera.main;
            float k = 1f;
            if (cam != null)
                k = Mathf.Clamp01(1.2f - Vector2.Distance(cam.transform.position, pos) / 22f);
            if (k > 0.02f)
                Play(name, volume * k, 0.06f, pitch);
        }

        /// <summary>Фоновая музыка: music_menu в меню, music_game в бою. Тот же трек не перезапускается.</summary>
        public static void Music(string track)
        {
            Ensure();
            if (track == s_Track && s_Music.isPlaying)
                return;
            s_Track = track;
            var clip = Resources.Load<AudioClip>("Audio/" + track);
            s_Music.Stop();
            s_Music.clip = clip;
            s_Music.volume = MusicVolume;
            if (clip != null)
                s_Music.Play();
        }
    }
}
