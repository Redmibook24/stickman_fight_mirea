namespace StickmanGame
{
    public enum WeaponType : byte
    {
        Fists = 0,
        Bat = 1,
        Pistol = 2,
        Shotgun = 3,
        Knife = 4,
        Medkit = 10, // не оружие, только тип подбираемого предмета
    }

    public enum GameMode : byte
    {
        Survival = 0,   // волны врагов, один игрок или кооператив
        Deathmatch = 1, // каждый сам за себя
        KingOfHill = 2, // захват точки
    }

    /// <summary>Вид врага в выживании. Определяет скорость, здоровье, размер и оружие.</summary>
    public enum EnemyKind : byte
    {
        Regular = 0,
        Runner = 1, // бегун: быстрый, хрупкий, с ножом
        Brute = 2,  // громила: медленный, крупный, много здоровья, с битой
    }

    public enum Team : byte
    {
        Players = 0,
        Enemies = 1,
    }

    /// <summary>Характеристики оружия. Одна таблица и для игроков, и для врагов.</summary>
    public struct WeaponStats
    {
        public string Name;
        public string Sprite;
        public bool Melee;
        public int Damage;          // за удар или за одну пулю
        public float Cooldown;      // секунд между атаками
        public float Range;         // дальность удара для ближнего боя
        public int Pellets;         // пуль за выстрел
        public float Spread;        // разброс в градусах
        public int MaxAmmo;
        public float BulletSpeed;   // метров в секунду
        public bool Automatic;      // стрелять, пока кнопка зажата

        public static WeaponStats Of(WeaponType t) => t switch
        {
            WeaponType.Bat => new WeaponStats
            {
                Name = "Бита", Sprite = "weapon_bat", Melee = true, Damage = 100, Cooldown = 0.45f, Range = 1.25f,
            },
            WeaponType.Pistol => new WeaponStats
            {
                Name = "Пистолет", Sprite = "weapon_pistol", Damage = 50, Cooldown = 0.28f, Pellets = 1, Spread = 3f,
                MaxAmmo = 12, BulletSpeed = 32f,
            },
            WeaponType.Shotgun => new WeaponStats
            {
                Name = "Дробовик", Sprite = "weapon_shotgun", Damage = 35, Cooldown = 0.8f, Pellets = 6, Spread = 22f,
                MaxAmmo = 6, BulletSpeed = 28f,
            },
            WeaponType.Knife => new WeaponStats
            {
                Name = "Нож", Sprite = "weapon_knife", Melee = true, Damage = 60, Cooldown = 0.28f, Range = 1.0f,
            },
            WeaponType.Medkit => new WeaponStats { Name = "Аптечка", Sprite = "medkit" },
            _ => new WeaponStats
            {
                Name = "Кулаки", Sprite = null, Melee = true, Damage = 34, Cooldown = 0.35f, Range = 0.95f,
            },
        };
    }
}
