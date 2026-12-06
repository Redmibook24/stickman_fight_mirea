using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StickmanGame
{
    public enum MatchState : byte
    {
        Playing,
        Cleared,
        Failed,
    }

    /// <summary>
    /// Правила раунда (роль GameMode). Сервер расставляет врагов и предметы по карте, считает убийства,
    /// очки и комбо, решает, когда уровень зачищен или провален. Клиенты читают состояние
    /// из NetworkVariable и строят у себя геометрию уровня.
    /// </summary>
    public class MatchDirector : NetworkBehaviour
    {
        public GameObject EnemyPrefab;
        public GameObject PickupPrefab;
        public float ComboWindow = 3f;
        public int MedkitHeal = 50;

        public static MatchDirector Instance { get; private set; }

        public readonly NetworkVariable<int> EnemiesLeft = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> EnemiesTotal = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Score = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Combo = new NetworkVariable<int>(0);
        public readonly NetworkVariable<float> StartTime = new NetworkVariable<float>(0f);
        public readonly NetworkVariable<float> EndTime = new NetworkVariable<float>(-1f);
        // Состояние объявлено последним: переменные приходят клиенту в порядке объявления,
        // и к моменту «уровень зачищен» у клиента уже итоговые очки и время.
        public readonly NetworkVariable<MatchState> State = new NetworkVariable<MatchState>(MatchState.Playing);

        readonly List<NetworkObject> m_Spawned = new List<NetworkObject>();
        float m_ComboUntil;
        int m_Round;

        public float Elapsed
        {
            get
            {
                if (NetworkManager == null)
                    return 0f;
                float end = EndTime.Value >= 0f ? EndTime.Value : NetworkManager.ServerTime.TimeAsFloat;
                return Mathf.Max(0f, end - StartTime.Value);
            }
        }

        public float ComboLeft01 => Combo.Value > 0 ? Mathf.Clamp01((m_ComboUntil - Time.time) / ComboWindow) : 0f;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            LevelBuilder.Build();
            State.OnValueChanged += OnStateChanged;
            if (IsServer)
                StartRound();
            GameApp.Log($"уровень построен: {Layout.Width}x{Layout.Height} клеток");
        }

        public override void OnNetworkDespawn()
        {
            State.OnValueChanged -= OnStateChanged;
            if (Instance == this)
                Instance = null;
            LevelBuilder.Clear();
            Fx.ClearDecals();
        }

        void OnStateChanged(MatchState old, MatchState now)
        {
            if (now == MatchState.Failed)
                Sfx.Play("fail", 1f, 0f);
            if (now == MatchState.Cleared)
            {
                Sfx.Play("clear", 1f, 0f);
                int best = PlayerPrefs.GetInt("best_score", 0);
                if (Score.Value > best)
                {
                    PlayerPrefs.SetInt("best_score", Score.Value);
                    PlayerPrefs.Save();
                }
            }
            GameApp.Log($"состояние раунда: {now}, очки {Score.Value}, время {Elapsed:F1} с");
        }

        // ---------------- сервер ----------------

        public void StartRound()
        {
            if (!IsServer)
                return;
            foreach (var no in m_Spawned)
                if (no != null && no.IsSpawned)
                    no.Despawn(true);
            m_Spawned.Clear();
            BulletSystem.Instance?.ClearAll();

            int enemies = 0;
            foreach (var (x, y, c) in Layout.Cells())
            {
                Vector2 p = Layout.ToWorld(x, y);
                switch (c)
                {
                    case 'm': SpawnEnemy(p, WeaponType.Bat); enemies++; break;
                    case 'g': SpawnEnemy(p, WeaponType.Pistol); enemies++; break;
                    case 's': SpawnEnemy(p, WeaponType.Shotgun); enemies++; break;
                    case 'b': SpawnPickup(p, WeaponType.Bat, 0); break;
                    case 'p': SpawnPickup(p, WeaponType.Pistol, WeaponStats.Of(WeaponType.Pistol).MaxAmmo); break;
                    case 'S': SpawnPickup(p, WeaponType.Shotgun, WeaponStats.Of(WeaponType.Shotgun).MaxAmmo); break;
                    case 'h': SpawnPickup(p, WeaponType.Medkit, 0); break;
                }
            }

            int i = 0;
            foreach (var client in NetworkManager.ConnectedClientsList)
                if (client.PlayerObject != null && client.PlayerObject.TryGetComponent<Fighter>(out var f))
                    f.Revive(Layout.PlayerSpawn(i++));

            EnemiesTotal.Value = enemies;
            EnemiesLeft.Value = enemies;
            Score.Value = 0;
            Combo.Value = 0;
            StartTime.Value = NetworkManager.ServerTime.TimeAsFloat;
            EndTime.Value = -1f;
            State.Value = MatchState.Playing;
            ResetVisualsRpc(m_Round++);
            GameApp.Log($"раунд начат: врагов {enemies}, игроков {NetworkManager.ConnectedClientsList.Count}");
        }

        void SpawnEnemy(Vector2 p, WeaponType weapon)
        {
            var go = Instantiate(EnemyPrefab, p, Quaternion.identity);
            go.GetComponent<Fighter>().StartWeapon = weapon;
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
            if (f.Weapon.Value != WeaponType.Fists)
            {
                var thrown = SpawnPickup(f.Position + dir * 0.6f, f.Weapon.Value, f.Ammo.Value);
                thrown.ServerLaunch(dir * 17f, f);
                f.GiveWeapon(WeaponType.Fists, 0);
                ThrowRpc(f.Position);
            }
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
                int points = (melee ? 150 : 100) * Combo.Value;
                Score.Value += points;
                if (killer != null)
                    killer.Kills.Value++;
                string text = Combo.Value > 1 ? $"+{points}  x{Combo.Value}" : $"+{points}";
                ScoreRpc(dead.Position + Vector2.up * 2.3f, text, Combo.Value);
                string who = killer != null && killer.Team == Team.Players ? $"игроком {killer.OwnerClientId}" : "без игрока";
                GameApp.Log($"враг убит {who} ({(melee ? "ближний бой" : "пуля")}), осталось {EnemiesLeft.Value}, очки {Score.Value}");
            }
            else
            {
                GameApp.Log($"игрок {dead.OwnerClientId} погиб");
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

            int alivePlayers = 0, players = 0;
            foreach (var f in Fighter.All)
                if (f.Team == Team.Players)
                {
                    players++;
                    if (!f.IsDead) alivePlayers++;
                }
            if (EnemiesLeft.Value == 0 && EnemiesTotal.Value > 0)
                Finish(MatchState.Cleared);
            else if (players > 0 && alivePlayers == 0)
                Finish(MatchState.Failed);
        }

        void Finish(MatchState result)
        {
            EndTime.Value = NetworkManager.ServerTime.TimeAsFloat;
            State.Value = result;
        }

        /// <summary>Перезапуск: хост в любой момент, остальные после конца раунда.</summary>
        [Rpc(SendTo.Server)]
        public void RequestRestartRpc(RpcParams p = default)
        {
            if (p.Receive.SenderClientId == NetworkManager.ServerClientId || State.Value != MatchState.Playing)
                StartRound();
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ScoreRpc(Vector2 at, string text, int combo)
        {
            Fx.Popup(at, text, Palette.Pink, big: true);
            // Каждое следующее убийство в комбо звенит на полтона выше: слышно, что серия растёт.
            Sfx.Play("score", 0.55f, 0f, Mathf.Pow(1.0595f, Mathf.Min(combo - 1, 12)));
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
        void ResetVisualsRpc(int round)
        {
            Fx.ClearDecals();
            // Треки боя чередуются по раундам, чтобы повторный заход не звучал одинаково.
            Sfx.Music("music_game_" + round % 2);
        }
    }
}
