using System.Collections.Generic;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Строит неподвижную геометрию уровня из <see cref="Layout"/>. Вызывается у каждого участника
    /// локально: стены, деревья и ящики одинаковы у всех и не тратят сетевой трафик.
    /// </summary>
    public static class LevelBuilder
    {
        public static GameObject Root { get; private set; }
        static readonly List<SpriteRenderer> s_Crowns = new List<SpriteRenderer>();

        public static void Build()
        {
            Clear();
            Root = new GameObject("Level");
            var ground = new GameObject("Ground").transform;
            ground.SetParent(Root.transform, false);
            var solids = new GameObject("Solids").transform;
            solids.SetParent(Root.transform, false);

            foreach (var (x, y, c) in Layout.Cells())
            {
                Vector2 p = Layout.ToWorld(x, y);
                if (c != '#')
                {
                    var g = Art.Renderer(ground, "g", Layout.IsIndoor(x, y) ? "floor" : "ground", Layers.Ground);
                    g.transform.position = p;
                }
                switch (c)
                {
                    case '#':
                        Wall(solids, x, y, p);
                        break;
                    case 'C':
                        Crate(solids, p);
                        break;
                    case 'T':
                        Tree(solids, p);
                        break;
                }
            }
        }

        /// <summary>
        /// Стена в три четверти. Коллайдер занимает свою клетку. Если под стеной проход, в клетке
        /// рисуется передняя грань (кирпич), а крышка поднята на клетку выше. Так толстая стена
        /// выглядит сплошным массивом с одной видимой гранью снизу, как в жанре.
        /// </summary>
        static void Wall(Transform parent, int x, int y, Vector2 p)
        {
            var go = new GameObject("Wall");
            go.transform.SetParent(parent, false);
            go.transform.position = p;
            go.AddComponent<BoxCollider2D>().size = Vector2.one;
            int depth = Layers.Depth(p.y - 0.5f);
            var top = Art.Renderer(go.transform, "Top", "wall_top", depth);
            top.transform.localPosition = new Vector3(0f, 1f, 0f);
            if (!Layout.IsSolid(Layout.At(x, y + 1)) || Layout.At(x, y + 1) == 'T' || Layout.At(x, y + 1) == 'C')
            {
                var front = Art.Renderer(go.transform, "Front", "wall_front", depth);
                front.transform.localPosition = Vector3.zero;
            }
        }

        static void Crate(Transform parent, Vector2 p)
        {
            var sr = Art.Renderer(parent, "Crate", "crate", Layers.Depth(p.y - 0.45f));
            sr.transform.position = p + new Vector2(0f, 0.125f); // холст 16x20: крышка торчит над клеткой
            sr.gameObject.AddComponent<BoxCollider2D>().size = new Vector2(0.9f, 0.9f);
            sr.GetComponent<BoxCollider2D>().offset = new Vector2(0f, -0.125f);
        }

        static void Tree(Transform parent, Vector2 p)
        {
            // Ствол: маленький круглый коллайдер у основания. Крона выше и закрывает того,
            // кто стоит за деревом, поэтому над своим игроком она становится прозрачной.
            var trunk = new GameObject("Tree");
            trunk.transform.SetParent(parent, false);
            trunk.transform.position = p;
            trunk.AddComponent<CircleCollider2D>().radius = 0.35f;
            var crown = Art.Renderer(trunk.transform, "Crown", "tree", Layers.Depth(p.y - 0.3f));
            // Основание ствола у нижнего края спрайта: поднимаем на половину высоты, чуть ниже точки клетки.
            float half = crown.sprite != null ? crown.sprite.bounds.extents.y : 1.5f;
            crown.transform.localPosition = new Vector3(0f, half - 0.3f, 0f);
            s_Crowns.Add(crown);
        }

        /// <summary>
        /// Крона над своим игроком становится полупрозрачной, иначе под деревом его не видно.
        /// Вызывается каждый кадр из камеры.
        /// </summary>
        public static void FadeCrowns(Vector2 viewer)
        {
            foreach (var crown in s_Crowns)
            {
                if (crown == null)
                    continue;
                float d = Vector2.Distance(crown.transform.position, viewer);
                float target = d < 2.2f ? 0.35f : 1f;
                var col = crown.color;
                col.a = Mathf.MoveTowards(col.a, target, Time.unscaledDeltaTime * 3f);
                crown.color = col;
            }
        }

        public static void Clear()
        {
            s_Crowns.Clear();
            if (Root != null)
                Object.Destroy(Root);
            Root = null;
        }
    }
}
