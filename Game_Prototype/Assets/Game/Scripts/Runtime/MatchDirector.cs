using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StickmanGame
{
    public enum MatchState : byte
    {
        Playing,
        Failed,     // выживание: погибли все игроки
        Finished,   // PvP: есть победитель
    }

    /// <summary>
    /// Правила матча (роль GameMode). Работает на сервере, клиенты читают состояние из NetworkVariable
    /// и сами строят геометрию уровня.
    ///
    /// Выживание: волны врагов без конца. Первая волна стоит по карте, следующие появляются
    /// подальше от игроков, каждая больше прошлой. Между волнами пауза, погибшие в кооперативе
    /// возвращаются, оружие и аптечки раскладываются заново. Конец, когда погибли все.
    ///
    /// Каждый сам за себя: врагов нет, игроки бьют друг друга, после смерти возрождение через
    /// несколько секунд в точке подальше от соперников. Побеждает первый, кто наберёт
    /// <see cref="KillLimit"/> убийств, или лидер по истечении <see cref="TimeLimit"/>.
    ///
    /// Захват точки: врагов нет, на карте светящийся круг. Пока в нём стоит ровно один игрок,
    /// он копит очки; вдвоём точка спорная, очков никому. Каждые <see cref="ZoneMoveEvery"/> секунд
    /// точка переезжает. Побеждает первый, кто наберёт <see cref="PointLimit"/> очков.
    /// </summary>
    public class MatchDirector : NetworkBehaviour
    {
        public const int KillLimit = 10;
        public const float TimeLimit = 300f;
        public const float RespawnDelay = 3f;
        public const float WaveBreak = 4f;
        public const int PointLimit = 60;          // очко каждые полсекунды: 30 секунд на точке
        public const float ZoneRadius = 2.3f;
        public const float ZoneMoveEvery = 40f;

        public GameObject EnemyPrefab;
        public GameObject PickupPrefab;
        public GameObject BarrelPrefab;
        public GameObject CratePrefab;
        public float ComboWindow = 3f;
        public int MedkitHeal = 50;

        public static MatchDirector Instance { get; private set; }

        public readonly NetworkVariable<GameMode> Mode = new NetworkVariable<GameMode>(GameMode.Survival);
        public readonly NetworkVariable<int> Wave = new NetworkVariable<int>(0);
        public readonly NetworkVariable<float> NextWaveAt = new NetworkVariable<float>(-1f);
        public readonly NetworkVariable<int> EnemiesLeft = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> EnemiesTotal = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Score = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Combo = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Winner = new NetworkVariable<int>(0); // номер игрока с 1, 0 нет
        public readonly NetworkVariable<int> ZoneIndex = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> ZoneOwner = new NetworkVariable<int>(0); // игрок с 1, 0 пусто, -1 спорная
        public readonly NetworkVariable<float> ZoneMoveAt = new NetworkVariable<float>(-1f);
        public readonly NetworkVariable<float> StartTime = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<float> EndTime = new NetworkVariable<float>(-1f);
        // Состояние объявлено последним: переменные приходят клиенту в порядке объявления,
        // и к моменту конца матча у клиента уже итоговые очки, волна и победитель.
        public readonly NetworkVariable<MatchState> State = new NetworkVariable<MatchState>(MatchState.Playing);

        readonly List<NetworkObject> m_Spawned = new List<NetworkObject>();
        readonly List<(Vector2 pos, WeaponType type)> m_PickupSpots = new List<(Vector2, WeaponType)>();
        readonly List<Vector2> m_EnemySpots = new List<Vector2>();
        readonly List<Vector2> m_ArenaSpots = new List<Vector2>();
        readonly List<Vector2> m_BarrelSpots = new List<Vector2>();
        readonly List<Vector2> m_CrateSpots = new List<Vector2>();
        readonly List<Vector2> m_Zones = new List<Vector2>();
        float m_ComboUntil, m_NextRefill, m_NextBarrels, m_PointTimer;
        ZoneView m_ZoneView;

        /// <summary>Игроки бьют друг друга: «каждый сам за себя» и «захват точки».</summary>
        public bool IsPvp => Mode.Value != GameMode.Survival;
        public bool IsKoth => Mode.Value == GameMode.KingOfHill;
        public Vector2 ZoneCenter => m_Zones.Count > 0 ? m_Zones[Mathf.Clamp(ZoneIndex.Value, 0, m_Zones.Count - 1)] : Vector2.zero;
        public float Now => NetworkManager != null ? NetworkManager.ServerTime.TimeAsFloat : 0f;

        public float Elapsed
        {
            get
            {
                if (NetworkManager == null)
                    return 0f;
                float end = EndTime.Value >= 0f ? EndTime.Value : Now;
                return Mathf.Max(0f, end - StartTime.Value);
            }
        }

        public float ComboLeft01 => Combo.Value > 0 ? Mathf.Clamp01((m_ComboUntil - Time.time) / ComboWindow) : 0f;

        public static string PlayerName(ulong clientId)
        {
            foreach (var f in Fighter.All)
                if (f.Team == Team.Players && f.OwnerClientId == clientId)
                    return f.DisplayName;
            return $"Игрок {clientId + 1}";
        }

        public override void OnNetworkSpawn()
        {
            Instance = this;
            LevelBuilder.Build();
            State.OnValueChanged += OnStateChanged;
            CollectSpots();
            if (IsServer)
            {
                Mode.Value = GameApp.HostMode;
                StartRound();
            }
            GameApp.Log($"уровень построен: {Layout.Width}x{Layout.Height} клеток");
        }

        public override void OnNetworkDespawn()
        {
            State.OnValueChanged -= OnStateChanged;
            if (Instance == this)
                Instance = null;
            if (m_ZoneView != null)
                Destroy(m_ZoneView.gameObject);
            LevelBuilder.Clear();
            Fx.ClearDecals();
        }

        void CollectSpots()
        {
            foreach (var (x, y, c) in Layout.Cells())
            {
                Vector2 p = Layout.ToWorld(x, y);
                switch (c)
                {
                    case 'b': m_PickupSpots.Add((p, WeaponType.Bat)); break;
                    case 'p': m_PickupSpots.Add((p, WeaponType.Pistol)); break;
                    case 'S': m_PickupSpots.Add((p, WeaponType.Shotgun)); break;
                    case 'h': m_PickupSpots.Add((p, WeaponType.Medkit)); break;
                    case 'm': case 'g': case 's': m_EnemySpots.Add(p); break;
                    case 'B': m_BarrelSpots.Add(p); break;
                    case 'C': m_CrateSpots.Add(p); break;
                    case 'Z': m_Zones.Add(p); break;
                }
                // В PvP возрождаемся в любом «интересном» месте карты: старты, посты врагов, оружие.
                if ("PmgsbphS".IndexOf(c) >= 0)
                    m_ArenaSpots.Add(p);
            }
        }

        void OnStateChanged(MatchState old, MatchState now)
        {
            if (now == MatchState.Failed)
            {
                Sfx.Play("fail", 1f, 0f);
                int best = PlayerPrefs.GetInt("best_wave", 0);
                if (Wave.Value > best)
                {
                    PlayerPrefs.SetInt("best_wave", Wave.Value);
                    PlayerPrefs.Save();
                }
            }
            if (now == MatchState.Finished)
            {
                bool iWon = NetworkManager != null && Winner.Value == (int)NetworkManager.LocalClientId + 1;
                Sfx.Play(iWon ? "clear" : "fail", 1f, 0f);
            }
            GameApp.Log(now == MatchState.Finished
                ? $"матч окончен ({Mode.Value}), победил игрок {Winner.Value - 1} ({PlayerName((ulong)Mathf.Max(0, Winner.Value - 1))}), время {Elapsed:F1} с"
                : $"состояние матча: {now}, волна {Wave.Value}, очки {Score.Value}, время {Elapsed:F1} с");
        }

        // ---------------- сервер: начало матча и волны ----------------

        public void StartRound()
        {
            if (!IsServer)
                return;
            foreach (var no in m_Spawned)
                if (no != null && no.IsSpawned)
                    no.Despawn(true);
            m_Spawned.Clear();
            BulletSystem.Instance?.ClearAll();

            int i = 0;
            foreach (var client in NetworkManager.ConnectedClientsList)
                if (client.PlayerObject != null && client.PlayerObject.TryGetComponent<Fighter>(out var f))
                    f.Revive(IsPvp ? ArenaSpawn(f) : Layout.PlayerSpawn(i++), resetStats: true);

            Score.Value = 0;
            Combo.Value = 0;
            Winner.Value = 0;
            Wave.Value = 0;
            NextWaveAt.Value = -1f;
            EnemiesLeft.Value = 0;
            EnemiesTotal.Value = 0;
            StartTime.Value = Now;
            EndTime.Value = -1f;
            ZoneIndex.Value = 0;
            ZoneOwner.Value = 0;
            ZoneMoveAt.Value = IsKoth ? Now + ZoneMoveEvery : -1f;
            State.Value = MatchState.Playing;
            RefillPickups();
            RefillBarrels();
            ResetVisualsRpc();

            if (IsKoth)
                GameApp.Log($"матч «захват точки» начат, игроков {NetworkManager.ConnectedClientsList.Count}, до {PointLimit} очков");
            else if (IsPvp)
                GameApp.Log($"матч «каждый сам за себя» начат, игроков {NetworkManager.ConnectedClientsList.Count}, до {KillLimit} убийств");
            else
                StartWave(1);
        }

        void StartWave(int wave)
        {
            // Трупы прошлой волны убираем: на карте не копятся сотни мёртвых сетевых объектов.
            for (int k = m_Spawned.Count - 1; k >= 0; k--)
            {
                var no = m_Spawned[k];
                if (no == null || !no.IsSpawned)
                {
                    m_Spawned.RemoveAt(k);
                    continue;
                }
                if (no.TryGetComponent<Fighter>(out var dead) && dead.IsDead)
                {
                    no.Despawn(true);
                    m_Spawned.RemoveAt(k);
                }
            }

            int count = 0;
            if (wave == 1)
            {
                foreach (var (x, y, c) in Layout.Cells())
                {
                    Vector2 p = Layout.ToWorld(x, y);
                    if (c == 'm') { SpawnEnemy(p, WeaponType.Bat); count++; }
                    if (c == 'g') { SpawnEnemy(p, WeaponType.Pistol); count++; }
                    if (c == 's') { SpawnEnemy(p, WeaponType.Shotgun); count++; }
                }
            }
            else
            {
                count = Mathf.Min(8 + wave * 3, 26);
                // Бегуны с второй волны, громилы с третьей; доля обоих растёт с номером волны.
                float runners = wave >= 2 ? Mathf.Min(0.12f + wave * 0.02f, 0.3f) : 0f;
                float brutes = wave >= 3 ? Mathf.Min(0.06f + wave * 0.015f, 0.2f) : 0f;
                for (int k = 0; k < count; k++)
                {
                    float kind = Random.value;
                    if (kind < runners)
                    {
                        SpawnEnemy(EnemySpawn(), WeaponType.Knife, EnemyKind.Runner);
                        continue;
                    }
                    if (kind < runners + brutes)
                    {
                        SpawnEnemy(EnemySpawn(), WeaponType.Bat, EnemyKind.Brute);
                        continue;
                    }
                    // Со временем стрелков становится больше: волна сложнее не только числом.
                    float r = Random.value;
                    float guns = Mathf.Min(0.25f + wave * 0.05f, 0.6f);
                    WeaponType w = r < 1f - guns ? WeaponType.Bat : (r < 1f - guns * 0.3f ? WeaponType.Pistol : WeaponType.Shotgun);
                    SpawnEnemy(EnemySpawn(), w);
                }
            }

            // Погибшие в кооперативе возвращаются к новой волне.
            int i = 0;
            foreach (var f in Fighter.All)
                if (f.Team == Team.Players && f.IsDead)
                    f.Revive(Layout.PlayerSpawn(i++), resetStats: false);

            if (wave > 1)
            {
                RefillPickups();
                RefillBarrels();
            }
            Wave.Value = wave;
            EnemiesTotal.Value = count;
            EnemiesLeft.Value = count;
            NextWaveAt.Value = -1f;
            WaveRpc(wave, false);
            GameApp.Log($"волна {wave} началась: врагов {count}");
        }

        /// <summary>Точка появления врага подальше от живых игроков, чтобы волна не возникала у них за спиной.</summary>
        Vector2 EnemySpawn()
        {
            Vector2 best = m_EnemySpots[0];
            float bestScore = -1f;
            for (int k = 0; k < 8; k++)
            {
                Vector2 p = m_EnemySpots[Random.Range(0, m_EnemySpots.Count)] + Random.insideUnitCircle * 0.3f;
                float d = DistanceToPlayers(p, null);
                if (d > 10f)
                    return p;
                if (d > bestScore) { bestScore = d; best = p; }
            }
            return best;
        }

        /// <summary>Точка возрождения в PvP: самая далёкая от соперников из нескольких случайных.</summary>
        Vector2 ArenaSpawn(Fighter who)
        {
            Vector2 best = m_ArenaSpots[0];
            float bestScore = -1f;
            for (int k = 0; k < 10; k++)
            {
                Vector2 p = m_ArenaSpots[Random.Range(0, m_ArenaSpots.Count)];
                float d = DistanceToPlayers(p, who);
                if (d > bestScore) { bestScore = d; best = p; }
            }
            return best;
        }

        static float DistanceToPlayers(Vector2 p, Fighter except)
        {
            float min = 999f;
            foreach (var f in Fighter.All)
                if (f.Team == Team.Players && !f.IsDead && f != except)
                    min = Mathf.Min(min, Vector2.Distance(p, f.Position));
            return min;
        }

        /// <summary>Возвращает оружие и аптечки на их места на карте, если там пусто.</summary>
        void RefillPickups()
        {
            foreach (var (pos, type) in m_PickupSpots)
            {
                bool taken = false;
                foreach (var p in Pickup.All)
                    if (p != null && p.IsSpawned && Vector2.Distance(p.transform.position, pos) < 1f)
                        taken = true;
                if (!taken)
                    SpawnPickup(pos, type, WeaponStats.Of(type).MaxAmmo);
            }
        }

        /// <summary>Бочки и ящики возвращаются на свои места, если их там нет (и никто там не стоит).</summary>
        void RefillBarrels()
        {
            Refill(m_BarrelSpots, BarrelPrefab, Barrel.All.ConvertAll(b => (Component)b));
            Refill(m_CrateSpots, CratePrefab, Crate.All.ConvertAll(c => (Component)c));
        }

        void Refill(List<Vector2> spots, GameObject prefab, List<Component> existing)
        {
            foreach (var pos in spots)
            {
                bool taken = false;
                foreach (var e in existing)
                    if (e != null && Vector2.Distance(e.transform.position, pos) < 0.5f)
                        taken = true;
                // Ящик не возникает прямо в бойце: иначе тот застрянет внутри.
                foreach (var f in Fighter.All)
                    if (!f.IsDead && Vector2.Distance(f.Position, pos) < 1f)
                        taken = true;
                if (taken)
                    continue;
                var go = Instantiate(prefab, pos, Quaternion.identity);
                var no = go.GetComponent<NetworkObject>();
                no.Spawn(true);
                m_Spawned.Add(no);
            }
        }

        /// <summary>Сломанный ящик иногда что-то роняет: пистолет, дробовик или аптечку.</summary>
        public void OnCrateBroken(Crate crate)
        {
            if (!IsServer || Random.value > Crate.DropChance)
                return;
            WeaponType[] loot = { WeaponType.Pistol, WeaponType.Shotgun, WeaponType.Medkit };
            WeaponType t = loot[Random.Range(0, loot.Length)];
            SpawnPickup(crate.transform.position, t, WeaponStats.Of(t).MaxAmmo);
            GameApp.Log($"из ящика выпало: {WeaponStats.Of(t).Name}");
        }

        void SpawnEnemy(Vector2 p, WeaponType weapon, EnemyKind kind = EnemyKind.Regular)
        {
            var go = Instantiate(EnemyPrefab, p, Quaternion.identity);
            var fighter = go.GetComponent<Fighter>();
            fighter.StartWeapon = weapon;
            fighter.Kind.Value = kind;
            fighter.MaxHp = kind == EnemyKind.Runner ? 50 : kind == EnemyKind.Brute ? 300 : 100;
            fighter.DamageDealtScale = kind == EnemyKind.Brute ? 1.5f : 1f;
            var no = go.GetComponent<NetworkObject>();
            no.Spawn(true);
            m_Spawned.Add(no);
        }

        Pickup SpawnPickup(Vector2 p, WeaponType type, int ammo)
        {
            var go = Instantiate(PickupPrefab, p, Quaternion.identity);
            var pickup = go.GetComponent<Pickup>();
            pickup.Type.Value = type;
            pickup.Ammo.Value = ammo;
            var no = go.GetComponent<NetworkObject>();
            no.Spawn(true);
            m_Spawned.Add(no);
            return pickup;
        }

        // ---------------- сервер: действия и смерти ----------------

        /// <summary>
        /// ПКМ / E. Рядом есть оружие: берём его, своё кладём на пол. Рядом ничего нет, а в руках
        /// оружие: бросаем его по направлению взгляда.
        /// </summary>
        public void ServerInteract(Fighter f, Vector2 dir)
        {
            if (!IsServer || f.IsDead || State.Value != MatchState.Playing)
                return;
            dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
            var near = Pickup.Nearest(f.Position, 1.3f, weaponsOnly: true);
            if (near != null)
            {
                WeaponType t = near.Type.Value;
                int ammo = near.Ammo.Value;
                if (f.Weapon.Value != WeaponType.Fists)
                    SpawnPickup(f.Position - dir * 0.3f, f.Weapon.Value, f.Ammo.Value);
                near.NetworkObject.Despawn(true);
                f.GiveWeapon(t, ammo);
                PickedRpc(f.Position, t);
                return;
            }
            ServerThrow(f, dir);
        }

        /// <summary>Бросок оружия в направлении прицела: летит быстро и бьёт первого врага на пути.</summary>
        public void ServerThrow(Fighter f, Vector2 dir)
        {
            if (!IsServer || f.IsDead || State.Value != MatchState.Playing || f.Weapon.Value == WeaponType.Fists)
                return;
            dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;
            var thrown = SpawnPickup(f.Position + dir * 0.6f, f.Weapon.Value, f.Ammo.Value);
            thrown.ServerLaunch(dir * Pickup.ThrowSpeed, f);
            f.GiveWeapon(WeaponType.Fists, 0);
            ThrowRpc(f.Position);
        }

        public void Noise(Vector2 at, float radius, Fighter source)
        {
            if (!IsServer || source == null || source.Team != Team.Players)
                return;
            foreach (var f in Fighter.All)
            {
                if (f.Team != Team.Enemies || f.IsDead)
                    continue;
                if (Vector2.Distance(f.Position, at) <= radius && f.TryGetComponent<EnemyBrain>(out var brain))
                    brain.Hear(at);
            }
        }

        public void OnDeath(Fighter dead, Fighter killer, bool melee, Vector2 dir)
        {
            if (!IsServer)
                return;
            if (dead.Weapon.Value != WeaponType.Fists)
            {
                var drop = SpawnPickup(dead.Position, dead.Weapon.Value, dead.Ammo.Value);
                drop.ServerLaunch(dir * 4f, dead);
                dead.GiveWeapon(WeaponType.Fists, 0);
            }

            if (dead.Team == Team.Enemies)
            {
                EnemiesLeft.Value = Mathf.Max(0, EnemiesLeft.Value - 1);
                Combo.Value = Time.time < m_ComboUntil ? Combo.Value + 1 : 1;
                m_ComboUntil = Time.time + ComboWindow;
                int basePoints = dead.Kind.Value == EnemyKind.Brute ? 300 : 100;
                int points = (basePoints + (melee ? 50 : 0)) * Combo.Value;
                Score.Value += points;
                if (killer != null)
                    killer.Kills.Value++;
                string text = Combo.Value > 1 ? $"+{points}  x{Combo.Value}" : $"+{points}";
                ScoreRpc(dead.Position + Vector2.up * 2.3f, text, Combo.Value);
                string who = killer != null && killer.Team == Team.Players ? $"игроком {killer.OwnerClientId}" : "без игрока";
                GameApp.Log($"враг убит {who} ({(melee ? "ближний бой" : "пуля")}), осталось {EnemiesLeft.Value}, очки {Score.Value}");
                return;
            }

            if (!IsPvp)
            {
                GameApp.Log($"игрок {dead.OwnerClientId} погиб на волне {Wave.Value}");
                return;
            }

            dead.RespawnAt.Value = Now + RespawnDelay;
            if (killer != null && killer != dead && killer.Team == Team.Players)
            {
                killer.Kills.Value++;
                KillFeedRpc(dead.Position + Vector2.up * 2.3f, $"{PlayerName(killer.OwnerClientId)}  {killer.Kills.Value}");
                GameApp.Log($"игрок {killer.OwnerClientId} убил игрока {dead.OwnerClientId}, счёт {killer.Kills.Value}");
                if (!IsKoth && killer.Kills.Value >= KillLimit)
                    FinishPvp(killer);
            }
        }

        void Update()
        {
            if (!IsServer || !IsSpawned)
                return;
            if (Combo.Value > 0 && Time.time > m_ComboUntil)
                Combo.Value = 0;
            if (State.Value != MatchState.Playing)
                return;

            // Аптечки подбираются сами, если игрок ранен и прошёл по ним.
            foreach (var f in Fighter.All)
            {
                if (f.Team != Team.Players || f.IsDead || f.Hp.Value >= f.MaxHp)
                    continue;
                foreach (var p in Pickup.All)
                {
                    if (p.Type.Value != WeaponType.Medkit || !p.IsSpawned)
                        continue;
                    if (Vector2.Distance(f.Position, p.transform.position) < 0.8f)
                    {
                        f.Heal(MedkitHeal);
                        p.NetworkObject.Despawn(true);
                        break;
                    }
                }
            }

            if (IsPvp)
                UpdatePvp();
            else
                UpdateSurvival();
            if (IsKoth)
                UpdateZone();
        }

        void UpdateSurvival()
        {
            int alive = 0, players = 0;
            foreach (var f in Fighter.All)
                if (f.Team == Team.Players)
                {
                    players++;
                    if (!f.IsDead) alive++;
                }
            if (players > 0 && alive == 0)
            {
                EndTime.Value = Now;
                State.Value = MatchState.Failed;
                return;
            }

            if (NextWaveAt.Value < 0f && EnemiesLeft.Value == 0 && Wave.Value > 0)
            {
                // Волна зачищена: бонус за волну и короткая передышка.
                int bonus = 250 * Wave.Value;
                Score.Value += bonus;
                NextWaveAt.Value = Now + WaveBreak;
                WaveRpc(Wave.Value, true);
                GameApp.Log($"волна {Wave.Value} пройдена, бонус {bonus}, очки {Score.Value}");
            }
            else if (NextWaveAt.Value >= 0f && Now >= NextWaveAt.Value)
            {
                StartWave(Wave.Value + 1);
            }
        }

        void UpdatePvp()
        {
            foreach (var f in Fighter.All)
                if (f.Team == Team.Players && f.IsDead && f.RespawnAt.Value >= 0f && Now >= f.RespawnAt.Value)
                    f.Revive(ArenaSpawn(f), resetStats: false);

            if (Time.time >= m_NextRefill)
            {
                m_NextRefill = Time.time + 10f;
                RefillPickups();
            }
            if (Time.time >= m_NextBarrels)
            {
                m_NextBarrels = Time.time + 25f;
                RefillBarrels();
            }

            if (Elapsed >= TimeLimit)
            {
                Fighter leader = null;
                foreach (var f in Fighter.All)
                    if (f.Team == Team.Players && (leader == null || Rank(f) > Rank(leader)))
                        leader = f;
                FinishPvp(leader);
            }
        }

        /// <summary>Чем меряется лидер: в захвате точки очки удержания, иначе убийства.</summary>
        int Rank(Fighter f) => IsKoth ? f.Points.Value : f.Kills.Value;

        void UpdateZone()
        {
            if (State.Value != MatchState.Playing)
                return;
            if (Now >= ZoneMoveAt.Value)
            {
                ZoneIndex.Value = (ZoneIndex.Value + 1) % m_Zones.Count;
                ZoneMoveAt.Value = Now + ZoneMoveEvery;
                ZoneMovedRpc();
                GameApp.Log($"точка переехала на позицию {ZoneIndex.Value}");
            }

            Fighter holder = null;
            int inside = 0;
            foreach (var f in Fighter.All)
                if (f.Team == Team.Players && !f.IsDead && Vector2.Distance(f.Position, ZoneCenter) <= ZoneRadius)
                {
                    inside++;
                    holder = f;
                }
            int owner = inside == 0 ? 0 : inside > 1 ? -1 : (int)holder.OwnerClientId + 1;
            if (owner != ZoneOwner.Value)
                ZoneOwner.Value = owner;
            if (inside != 1)
            {
                m_PointTimer = 0f;
                return;
            }
            m_PointTimer += Time.deltaTime;
            while (m_PointTimer >= 0.5f)
            {
                m_PointTimer -= 0.5f;
                holder.Points.Value++;
            }
            if (holder.Points.Value >= PointLimit)
            {
                GameApp.Log($"игрок {holder.OwnerClientId} удержал точку: {holder.Points.Value} очков");
                FinishPvp(holder);
            }
        }

        void FinishPvp(Fighter winner)
        {
            Winner.Value = winner != null ? (int)winner.OwnerClientId + 1 : 0;
            EndTime.Value = Now;
            State.Value = MatchState.Finished;
        }

        /// <summary>Перезапуск: хост в любой момент, остальные после конца матча.</summary>
        [Rpc(SendTo.Server)]
        public void RequestRestartRpc(RpcParams p = default)
        {
            if (p.Receive.SenderClientId == NetworkManager.ServerClientId || State.Value != MatchState.Playing)
                StartRound();
        }

        // ---------------- эффекты у всех ----------------

        [Rpc(SendTo.ClientsAndHost)]
        void ScoreRpc(Vector2 at, string text, int combo)
        {
            Fx.Popup(at, text, Palette.Pink, big: true);
            // Каждое следующее убийство в комбо звенит на полтона выше: слышно, что серия растёт.
            Sfx.Play("score", 0.55f, 0f, Mathf.Pow(1.0595f, Mathf.Min(combo - 1, 12)));
        }

        [Rpc(SendTo.ClientsAndHost)]
        void KillFeedRpc(Vector2 at, string text)
        {
            Fx.Popup(at, text, Palette.Yellow, big: true);
            Sfx.Play("score", 0.5f, 0f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void WaveRpc(int wave, bool cleared)
        {
            GameUi.Instance?.Banner(cleared ? $"ВОЛНА {wave} ПРОЙДЕНА" : $"ВОЛНА {wave}", cleared ? Palette.Cyan : Palette.Pink);
            if (cleared)
                Sfx.Play("clear", 0.8f, 0f);
            else if (wave > 1)
                Sfx.Play("alert", 0.8f, 0f, 0.8f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void PickedRpc(Vector2 at, WeaponType type)
        {
            Fx.Popup(at + Vector2.up * 2f, WeaponStats.Of(type).Name, Palette.Cyan);
            Sfx.PlayAt(WeaponStats.Of(type).Melee ? "pickup_melee" : "pickup_gun", at);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ThrowRpc(Vector2 at) => Sfx.PlayAt("swing", at);

        [Rpc(SendTo.ClientsAndHost)]
        void ZoneMovedRpc()
        {
            GameUi.Instance?.Banner("ТОЧКА ПЕРЕЕХАЛА", Palette.Yellow);
            Sfx.Play("alert", 0.8f, 0f, 0.8f);
        }

        void LateUpdate()
        {
            // Круг точки рисуется у каждого сам: режим и позиция приходят в NetworkVariable.
            if (IsKoth && m_ZoneView == null && m_Zones.Count > 0)
                m_ZoneView = new GameObject("Zone").AddComponent<ZoneView>();
            if (m_ZoneView != null)
            {
                m_ZoneView.gameObject.SetActive(IsKoth);
                m_ZoneView.Show(ZoneCenter, ZoneRadius, ZoneOwner.Value);
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ResetVisualsRpc()
        {
            Fx.ClearDecals();
            Sfx.Music("music_game");
        }
    }
}
