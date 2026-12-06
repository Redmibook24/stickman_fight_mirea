using System.Collections.Generic;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Карта уровня текстом. Одна клетка = 1 метр = 16 пикселей спрайта.
    /// Каждый участник строит геометрию сам из этой же строки, поэтому стены по сети не передаются.
    ///   # стена   , пол в здании   . трава во дворе   T дерево   C ящик
    ///   P точка появления игрока   m враг с битой   g враг с пистолетом   s враг с дробовиком
    ///   b бита   p пистолет   S дробовик   h аптечка   B взрывающаяся бочка
    ///   Z центр точки в режиме «Захват точки» (на полу ничего не стоит)
    /// </summary>
    public static class Layout
    {
        static readonly string[] Rows =
        {
            "################################################",
            "#,,,,,,,,,#,,,,,,,,,,#.........................#",
            "#,,,,,,,,,#,,C,,,,s,,#.........................#",
            "#,,C,,,,,,#,,,,,,,,,,#...T............T........#",
            "#,,,,,,,,,,,,,,m,,B,,#...........g.............#",
            "#,,,,,,g,,,,,,,,,,,,,#.........T...............#",
            "#,,,,,,,,,#,,,,,,C,,,#.h................#...T..#",
            "#,p,,,,,,,#,,,,,,,,,,#.....B............#......#",
            "#,,,,,,,,,#,,,,,,,,,,#...........CC.....#......#",
            "####,,#########,,#####..................#......#",
            "#,,,,,,,,,,,,,,,,,,,,#.....T.......T.......B...#",
            "#,,,,,,,,,,,g,,,,B,,,#.........................#",
            "#,,,,,CC,,,,,,,,,,,,,,........m...........T....#",
            "#,,,,m,,,,,Z,,C,,,,,,,..C............C.........#",
            "#,,,,,,,B,,,,,C,,,,,,,............Z..C.........#",
            "#,,,,,C,,,,,,,,,m,,,,#..........T...........C..#",
            "#,C,,,,,,h,,,,,,,,C,,#.........................#",
            "#,,,,,,,,,,,,,,,,,,,,#...T..........B..........#",
            "###,,########,,#######.................T.......#",
            "#,,,,,,,,,#,,,,,,,,,,#.......#####.............#",
            "#,,B,,,,,,#,,,,,,,,S,#....g.........p..........#",
            "#,,,,,,,C,#,,,,,,,,,,#.......................T.#",
            "#,,,,,,,,,#,C,,,,,,,,#......T.........m........#",
            "#,,,m,,,,,,,,,,,,,,,,#...B.....................#",
            "#,,,,,,,,,,,,,,,,,,,,,........Z....T.....b.....#",
            "#,,,,,,,,,#,,,,,g,,,,,.........................#",
            "#,C,,,,,,,#,,B,,,C,,,#..T.....C..........T..PP.#",
            "#,,,,s,,,,#,,,,,,,,,,#.........h......B.....PP.#",
            "#,,,,,,,,,#,,,,,,,,,,#.........................#",
            "################################################",
        };

        public static int Width => Rows[0].Length;
        public static int Height => Rows.Length;

        static bool[,] s_Blocked;

        public static char At(int x, int y) =>
            x < 0 || y < 0 || x >= Width || y >= Height ? '#' : Rows[y][x];

        public static bool IsSolid(char c) => c == '#' || c == 'T' || c == 'C';

        /// <summary>Для поиска пути бочка тоже препятствие: иначе ИИ упирается в неё и стоит.</summary>
        static bool BlocksPath(char c) => IsSolid(c) || c == 'B';

        /// <summary>Пол под клеткой с предметом: берём по соседям, в здании это паркет, во дворе трава.</summary>
        public static bool IsIndoor(int x, int y)
        {
            char c = At(x, y);
            if (c == ',') return true;
            if (c == '.') return false;
            return At(x - 1, y) == ',' || At(x + 1, y) == ',' || At(x, y - 1) == ',' || At(x, y + 1) == ',';
        }

        /// <summary>Центр клетки в мировых координатах; строка 0 сверху.</summary>
        public static Vector2 ToWorld(int x, int y) =>
            new Vector2(x + 0.5f - Width * 0.5f, Height * 0.5f - y - 0.5f);

        public static Vector2Int ToCell(Vector2 p) =>
            new Vector2Int(Mathf.FloorToInt(p.x + Width * 0.5f), Mathf.FloorToInt(Height * 0.5f - p.y));

        public static bool Blocked(Vector2Int c)
        {
            if (s_Blocked == null)
            {
                s_Blocked = new bool[Width, Height];
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++)
                        s_Blocked[x, y] = BlocksPath(At(x, y));
            }
            return c.x < 0 || c.y < 0 || c.x >= Width || c.y >= Height || s_Blocked[c.x, c.y];
        }

        public static IEnumerable<(int x, int y, char c)> Cells()
        {
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    yield return (x, y, Rows[y][x]);
        }

        public static List<Vector2> Find(char c)
        {
            var list = new List<Vector2>();
            foreach (var cell in Cells())
                if (cell.c == c)
                    list.Add(ToWorld(cell.x, cell.y));
            return list;
        }

        public static Vector2 PlayerSpawn(int index)
        {
            var spawns = Find('P');
            return spawns[index % spawns.Count];
        }

        static readonly Vector2Int[] Dirs =
        {
            new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
            new Vector2Int(1, 1), new Vector2Int(1, -1), new Vector2Int(-1, 1), new Vector2Int(-1, -1),
        };

        /// <summary>
        /// Поиск пути в ширину по клеткам. Карта 48x30, поэтому BFS дешевле, чем запекать NavMesh,
        /// а диагональ разрешена, только если обе соседние клетки свободны (не срезаем углы стен).
        /// </summary>
        public static bool FindPath(Vector2 from, Vector2 to, List<Vector2> path, int maxSteps = 4000)
        {
            path.Clear();
            Vector2Int start = ToCell(from), goal = ToCell(to);
            if (Blocked(goal) || Blocked(start))
                return false;
            var prev = new Dictionary<Vector2Int, Vector2Int>();
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            prev[start] = start;
            int steps = 0;
            while (queue.Count > 0 && steps++ < maxSteps)
            {
                var c = queue.Dequeue();
                if (c == goal)
                    break;
                foreach (var d in Dirs)
                {
                    var n = c + d;
                    if (prev.ContainsKey(n) || Blocked(n))
                        continue;
                    if (d.x != 0 && d.y != 0 && (Blocked(new Vector2Int(c.x + d.x, c.y)) || Blocked(new Vector2Int(c.x, c.y + d.y))))
                        continue;
                    prev[n] = c;
                    queue.Enqueue(n);
                }
            }
            if (!prev.ContainsKey(goal))
                return false;
            for (var c = goal; c != start; c = prev[c])
                path.Add(ToWorld(c.x, c.y));
            path.Reverse();
            return true;
        }
    }
}
