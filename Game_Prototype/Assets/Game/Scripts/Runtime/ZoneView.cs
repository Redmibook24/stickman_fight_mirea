using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Круг точки захвата на полу. Цвет говорит, что с точкой: белый, свободна; цвет ника
    /// игрока, держит он; жёлтый мигающий, спорная. Картинка рисуется у каждого игрока сама,
    /// по сети приходят только номер позиции и владелец.
    /// </summary>
    public class ZoneView : MonoBehaviour
    {
        SpriteRenderer m_Ring, m_Fill;
        static Sprite s_Ring, s_Disc;

        void Awake()
        {
            m_Fill = Make("Fill", Disc(), Layers.Decal + 2);
            m_Ring = Make("Ring", Ring(), Layers.Decal + 3);
        }

        SpriteRenderer Make(string name, Sprite sprite, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sharedMaterial = Art.SpriteMaterial;
            sr.sprite = sprite;
            sr.sortingOrder = order;
            return sr;
        }

        public void Show(Vector2 center, float radius, int owner)
        {
            transform.position = center;
            // Спрайт 64 пикселя при 16 на метр: 4 метра в диаметре до масштаба.
            float scale = radius * 2f / 4f;
            float pulse = 1f + Mathf.Sin(Time.time * 4f) * 0.03f;
            transform.localScale = new Vector3(scale * pulse, scale * pulse, 1f);

            Color c = Color.white;
            if (owner == -1)
                c = Mathf.PingPong(Time.time * 4f, 1f) > 0.5f ? Palette.Yellow : Palette.Pink;
            else if (owner > 0)
            {
                foreach (var f in Fighter.All)
                    if (f.Team == Team.Players && (int)f.OwnerClientId + 1 == owner)
                        c = Palette.Nick(f.NickColor.Value);
            }
            // HDR-яркость кольца: bloom делает его светящимся, точку видно издалека.
            m_Ring.color = new Color(c.r * 1.6f, c.g * 1.6f, c.b * 1.6f, 1f);
            m_Fill.color = new Color(c.r, c.g, c.b, 0.18f);
        }

        static Sprite Ring() => s_Ring != null ? s_Ring : s_Ring = Circle(true);
        static Sprite Disc() => s_Disc != null ? s_Disc : s_Disc = Circle(false);

        static Sprite Circle(bool ring)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f));
                    bool on = ring ? d <= 31.5f && d >= 29f : d < 29f;
                    px[y * size + x] = on ? Color.white : Color.clear;
                }
            tex.SetPixels(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), Art.PixelsPerUnit);
        }
    }
}
