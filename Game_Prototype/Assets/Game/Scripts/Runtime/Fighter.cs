using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Боец: общий код игрока и врага. Здоровье, оружие и патроны живут в NetworkVariable
    /// и меняются только на сервере: урон засчитывает сервер, клиент лишь просит атаковать.
    /// Направление взгляда пишет владелец (игрок у себя, враг на сервере).
    ///
    /// Вид три четверти: спрайт тела не вращается, а выбирается по направлению прицела
    /// (лицом, спиной, боком; влево это зеркальный бок). Вокруг руки вращается только оружие.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class Fighter : NetworkBehaviour
    {
        public Team Team;
        public string Skin = "enemy";
        public int MaxHp = 100;
        public WeaponType StartWeapon = WeaponType.Fists;

        public readonly NetworkVariable<int> Hp = new NetworkVariable<int>(100);
        public readonly NetworkVariable<WeaponType> Weapon = new NetworkVariable<WeaponType>(WeaponType.Fists);
        public readonly NetworkVariable<int> Ammo = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> Kills = new NetworkVariable<int>(0);
        /// <summary>PvP: серверное время возрождения после смерти, -1 нет.</summary>
        public readonly NetworkVariable<float> RespawnAt = new NetworkVariable<float>(-1f);
        public readonly NetworkVariable<float> Aim = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>Перекат: пока он идёт, пули проходят мимо. Пишет владелец, как и движение.</summary>
        public readonly NetworkVariable<bool> Rolling = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>Ник и цвет кофты игрока: задаются в меню и пишутся владельцем при входе.</summary>
        public readonly NetworkVariable<FixedString32Bytes> Nick = new NetworkVariable<FixedString32Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<byte> Look = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        /// <summary>Вид врага; задаёт сервер до появления, клиенты получают вместе с объектом.</summary>
        public readonly NetworkVariable<EnemyKind> Kind = new NetworkVariable<EnemyKind>(EnemyKind.Regular);
        /// <summary>Очки удержания точки в режиме «Захват точки».</summary>
        public readonly NetworkVariable<int> Points = new NetworkVariable<int>(0);

        public static readonly List<Fighter> All = new List<Fighter>();

        /// <summary>Множитель получаемого урона. Используется только в демо-прогоне для записи видео.</summary>
        public float DamageTakenScale = 1f;

        /// <summary>Множитель урона, который наносит этот боец (громила бьёт сильнее). Только сервер.</summary>
        public float DamageDealtScale = 1f;

        /// <summary>Имя для таблиц и надписей: ник игрока или «Игрок N», если ник пустой.</summary>
        public string DisplayName
        {
            get
            {
                string nick = Nick.Value.ToString();
                return string.IsNullOrWhiteSpace(nick) ? $"Игрок {OwnerClientId + 1}" : nick;
            }
        }

        /// <summary>Доля урона врага по игроку: бита 40, пуля пистолета 20, дробина 14.</summary>
        public const float EnemyToPlayerDamage = 0.4f;

        public bool IsDead => Hp.Value <= 0;

        /// <summary>
        /// Можно ли бить этого бойца. Враги и игроки враждуют всегда, игроки между собой
        /// только в режиме «каждый сам за себя»: в кооперативе огня по своим нет.
        /// </summary>
        public bool IsHostileTo(Fighter other)
        {
            if (other == null || other == this)
                return false;
            if (other.Team != Team)
                return true;
            var match = MatchDirector.Instance;
            return Team == Team.Players && match != null && match.IsPvp;
        }
        public Vector2 Position => transform.position;
        public Rigidbody2D Body { get; private set; }
        public Vector2 AimDir => new Vector2(Mathf.Cos(Aim.Value * Mathf.Deg2Rad), Mathf.Sin(Aim.Value * Mathf.Deg2Rad));
        public WeaponStats Stats => WeaponStats.Of(Weapon.Value);
        public float AttackReadyAt => m_NextAttack;

        /// <summary>Сервер: кто ударил последним. Нужно ИИ, чтобы развернуться к обидчику.</summary>
        public Fighter LastAttacker { get; private set; }

        /// <summary>Высота руки и полёта пуль над полом: пули рисуются на уровне оружия, а не у ног.</summary>
        public const float HandHeight = 0.55f;

        Transform m_Visual, m_WeaponPivot;
        SpriteRenderer m_BodySr, m_WeaponSr, m_FlashSr, m_ShadowSr;
        Collider2D m_Collider;
        Sprite[] m_Down, m_Up, m_Side, m_Roll, m_Idle;
        Sprite[] m_BaseDown, m_BaseUp, m_BaseSide, m_BaseRoll, m_BaseIdle;
        Sprite m_DeadSprite, m_BaseDead;
        int m_ShownLook = -1;
        Color m_KindTint = Color.white;
        float m_RollSpin;
        int m_LastStep = -1;
        // Сдвиг фазы стойки: враги на постах «дышат» не в такт друг другу.
        readonly float m_IdlePhase = Random.Range(0f, 1f);

        void Step()
        {
            var cell = Layout.ToCell(Position);
            string name = Layout.IsIndoor(cell.x, cell.y) ? "step_floor" : "step_grass";
            // Свои шаги громче чужих: по ним игрок чувствует собственное движение.
            if (IsOwner && Team == Team.Players)
                Sfx.Play(name, 0.35f, 0.12f);
            else
                Sfx.PlayAt(name, Position, 0.18f);
        }
        float m_AnimTime, m_FlashTimer, m_SwingTimer, m_HurtTimer, m_ShownAim;
        float m_SwingSign = 1f;
        Vector2 m_LastPos;
        bool m_ShownDead;
        WeaponType m_ShownWeapon = (WeaponType)255;
        float m_NextAttack;

        static readonly Collider2D[] s_Hits = new Collider2D[16];

        void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            Body.gravityScale = 0f;
            Body.freezeRotation = true;
            Body.bodyType = RigidbodyType2D.Kinematic;
            Body.interpolation = RigidbodyInterpolation2D.Interpolate;
            m_Collider = GetComponent<Collider2D>();
            BuildVisual();
        }

        void BuildVisual()
        {
            m_Visual = new GameObject("Visual").transform;
            m_Visual.SetParent(transform, false);
            m_ShadowSr = Art.Renderer(m_Visual, "Shadow", "shadow", Layers.Decal + 1);
            // Холст 32x32 с центром посередине, ступни у нижнего края: поднимаем на метр,
            // чтобы ноги стояли на точке объекта (там же коллайдер и тень).
            m_BodySr = Art.Renderer(m_Visual, "Body", null, Layers.Character);
            m_BodySr.transform.localPosition = new Vector3(0f, 1f, 0f);
            m_WeaponPivot = new GameObject("WeaponPivot").transform;
            m_WeaponPivot.SetParent(m_Visual, false);
            m_WeaponPivot.localPosition = new Vector3(0f, HandHeight, 0f);
            m_WeaponSr = Art.Renderer(m_WeaponPivot, "Weapon", null, Layers.Weapon);
            m_WeaponSr.transform.localPosition = new Vector3(0.45f, 0f, 0f);
            m_FlashSr = Art.Renderer(m_WeaponPivot, "Flash", "muzzle_flash", Layers.Flash);
            m_FlashSr.transform.localPosition = new Vector3(1.05f, 0f, 0f);
            m_FlashSr.color = new Color(2f, 1.8f, 1.2f); // HDR-цвет, чтобы вспышку подхватил bloom
            m_FlashSr.enabled = false;
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            LoadSkin();
            m_LastPos = transform.position;
            if (IsOwner && Team == Team.Players)
            {
                Nick.Value = new FixedString32Bytes(Settings.Nick);
                Look.Value = (byte)Settings.Jacket;
            }
            if (IsServer)
            {
                Hp.Value = MaxHp;
                GiveWeapon(StartWeapon, WeaponStats.Of(StartWeapon).MaxAmmo);
            }
        }

        public override void OnNetworkDespawn()
        {
            All.Remove(this);
        }

        /// <summary>
        /// Спрайты по виду бойца. Для бегуна и громилы сначала ищутся свои (runner_*, brute_*);
        /// пока художник их не нарисовал, берётся обычный враг с подкраской и масштабом.
        /// </summary>
        void LoadSkin()
        {
            string skin = Skin;
            float scale = 1f;
            if (Team == Team.Enemies && Kind.Value != EnemyKind.Regular)
            {
                string own = Kind.Value == EnemyKind.Runner ? "runner" : "brute";
                if (Art.TryFrames(own + "_down") != null)
                    skin = own;
                else
                    m_KindTint = Kind.Value == EnemyKind.Runner ? new Color(1f, 0.62f, 0.62f) : new Color(0.62f, 0.66f, 0.8f);
                if (Kind.Value == EnemyKind.Brute)
                {
                    scale = 1.35f;
                    if (m_Collider is CircleCollider2D circle)
                        circle.radius = 0.5f;
                }
            }
            m_Visual.localScale = new Vector3(scale, scale, 1f);
            m_BaseDown = Art.Frames(skin + "_down");
            m_BaseUp = Art.TryFrames(skin + "_up") ?? m_BaseDown;
            m_BaseSide = Art.TryFrames(skin + "_side") ?? m_BaseDown;
            m_BaseRoll = Art.TryFrames(skin + "_roll");
            m_BaseIdle = Art.TryFrames(skin + "_idle");
            m_BaseDead = Art.Get(skin + "_dead");
            ApplyLook();
        }

        /// <summary>Перекраска кофты игрока в выбранный цвет; у врагов спрайты как есть.</summary>
        void ApplyLook()
        {
            m_ShownLook = Look.Value;
            if (Team != Team.Players)
            {
                m_Down = m_BaseDown; m_Up = m_BaseUp; m_Side = m_BaseSide; m_Roll = m_BaseRoll; m_Idle = m_BaseIdle; m_DeadSprite = m_BaseDead;
                return;
            }
            Color c = Palette.Jacket(Look.Value);
            m_Down = Art.Recolor(m_BaseDown, c);
            m_Up = Art.Recolor(m_BaseUp, c);
            m_Side = Art.Recolor(m_BaseSide, c);
            m_Roll = m_BaseRoll != null ? Art.Recolor(m_BaseRoll, c) : null;
            m_Idle = m_BaseIdle != null ? Art.Recolor(m_BaseIdle, c) : null;
            m_DeadSprite = Art.Recolor(m_BaseDead, c);
        }

        // ---------------- сервер: бой ----------------

        /// <summary>Атака по направлению. Сервер сам проверяет кулдаун, патроны и жив ли боец.</summary>
        public void ServerAttack(Vector2 dir)
        {
            if (!IsServer || IsDead || Time.time < m_NextAttack || dir.sqrMagnitude < 0.0001f)
                return;
            dir.Normalize();
            var st = Stats;
            m_NextAttack = Time.time + st.Cooldown;

            if (st.Melee)
            {
                MeleeHit(dir, st);
                SwingRpc();
                MatchDirector.Instance?.Noise(Position, 4f, this);
                return;
            }
            if (Ammo.Value <= 0)
            {
                EmptyRpc();
                m_NextAttack = Time.time + 0.3f;
                return;
            }

            Ammo.Value--;
            // Пуля стартует у плеча, а не у дула: иначе вплотную к стене она вылетала бы за неё.
            Vector2 muzzle = Position + dir * 0.35f;
            // Пули врагов медленнее: от них можно увернуться, как и задумано для жанра.
            float speed = st.BulletSpeed * (Team == Team.Enemies ? 0.55f : 1f);
            for (int i = 0; i < st.Pellets; i++)
            {
                float a = Random.Range(-st.Spread, st.Spread) * 0.5f;
                Vector2 d = Quaternion.Euler(0f, 0f, a) * dir;
                BulletSystem.Instance?.Fire(this, muzzle, d * speed * Random.Range(0.9f, 1.1f), st.Damage);
            }
            ShotRpc(Weapon.Value);
            MatchDirector.Instance?.Noise(Position, 16f, this);
        }

        void MeleeHit(Vector2 dir, WeaponStats st)
        {
            Vector2 center = Position + dir * st.Range * 0.6f;
            var filter = new ContactFilter2D { useTriggers = false };
            int n = Physics2D.OverlapCircle(center, st.Range * 0.6f, filter, s_Hits);
            for (int i = 0; i < n; i++)
            {
                var barrel = s_Hits[i].GetComponentInParent<Barrel>();
                if (barrel != null)
                {
                    barrel.ServerDamage(st.Damage, this);
                    continue;
                }
                var f = s_Hits[i].GetComponentInParent<Fighter>();
                if (f == null || f.IsDead || !IsHostileTo(f))
                    continue;
                f.ApplyDamage(st.Damage, dir, this, melee: true);
            }
        }

        public void ApplyDamage(int amount, Vector2 dir, Fighter attacker, bool melee)
        {
            if (!IsServer || IsDead)
                return;
            // Враги бьют игроков слабее, чем игроки врагов: игрока убивают за 3-5 попаданий,
            // врага за 1-2. Так бой быстрый, но у новичка есть право на ошибку.
            float scale = DamageTakenScale * (attacker != null ? attacker.DamageDealtScale : 1f);
            if (attacker != null && attacker.Team == Team.Enemies && Team == Team.Players)
                scale *= EnemyToPlayerDamage;
            amount = Mathf.Max(1, Mathf.RoundToInt(amount * scale));
            Hp.Value = Mathf.Max(0, Hp.Value - amount);
            LastAttacker = attacker;
            bool killed = Hp.Value <= 0;
            // Источник урона нужен клиентам только для звука: бита, кулак или пуля звучат по-разному.
            WeaponType source = melee && attacker != null ? attacker.Weapon.Value : WeaponType.Pistol;
            HitRpc(amount, dir, killed, source);
            if (killed)
                MatchDirector.Instance?.OnDeath(this, attacker, melee, dir);
        }

        public void Heal(int amount)
        {
            if (!IsServer || IsDead)
                return;
            Hp.Value = Mathf.Min(MaxHp, Hp.Value + amount);
            HealRpc(amount);
        }

        public void GiveWeapon(WeaponType type, int ammo)
        {
            if (!IsServer)
                return;
            Weapon.Value = type;
            Ammo.Value = ammo;
        }

        /// <summary>Возрождение. resetStats: новый матч (обнулить счёт), иначе возврат в текущий.</summary>
        public void Revive(Vector2 at, bool resetStats)
        {
            if (!IsServer)
                return;
            Hp.Value = MaxHp;
            RespawnAt.Value = -1f;
            GiveWeapon(StartWeapon, WeaponStats.Of(StartWeapon).MaxAmmo);
            if (resetStats)
            {
                Kills.Value = 0;
                Points.Value = 0;
            }
            m_NextAttack = 0f;
            LastAttacker = null;
            if (TryGetComponent<PlayerBrain>(out var brain))
                brain.ServerTeleport(at);
            else
                transform.position = at;
        }

        // ---------------- RPC: эффекты у всех ----------------

        [Rpc(SendTo.ClientsAndHost)]
        void HitRpc(int amount, Vector2 dir, bool killed, WeaponType source)
        {
            m_HurtTimer = 0.12f;
            Fx.Blood(Position, dir, killed ? 6 : 2);
            Fx.Popup(Position + Vector2.up * 1.9f, amount.ToString(), Team == Team.Players ? Palette.Pink : Palette.Yellow);
            bool mine = IsOwner && Team == Team.Players;
            // Удар слышен отдельно от реакции бойца: сначала «чем ударили», потом «кто пострадал».
            if (source == WeaponType.Bat) Sfx.PlayAt("bat_hit", Position);
            else if (source == WeaponType.Fists) Sfx.PlayAt("punch", Position);
            if (killed)
                Sfx.PlayAt(Team == Team.Players ? "player_death" : "death", Position, 0.9f);
            else if (mine)
                Sfx.Play("hurt");
            else
                Sfx.PlayAt("hit", Position, 0.8f);
            if (mine || killed)
                Fx.Shake(mine ? 0.45f : 0.25f);
            if (killed)
                Fx.HitStop(0.06f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void HealRpc(int amount)
        {
            Fx.Popup(Position + Vector2.up * 1.9f, "+" + amount, Palette.Cyan);
            Sfx.PlayAt("heal", Position);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void SwingRpc()
        {
            m_SwingTimer = 0.18f;
            m_SwingSign = -m_SwingSign;
            Sfx.PlayAt("swing", Position, 0.7f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ShotRpc(WeaponType type)
        {
            m_FlashTimer = 0.05f;
            Sfx.PlayAt(type == WeaponType.Shotgun ? "shot_shotgun" : "shot_pistol", Position, 0.8f);
            if (IsOwner && Team == Team.Players)
                Fx.Shake(type == WeaponType.Shotgun ? 0.35f : 0.15f);
            StartCoroutine(ShellClink());
        }

        /// <summary>Гильза падает на пол через долю секунды после выстрела, как в жанре.</summary>
        System.Collections.IEnumerator ShellClink()
        {
            yield return new WaitForSeconds(Random.Range(0.22f, 0.35f));
            Sfx.PlayAt("shell", Position, 0.35f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void EmptyRpc()
        {
            Sfx.PlayAt("empty", Position);
            if (IsOwner)
                Fx.Popup(Position + Vector2.up * 1.9f, "пусто", Palette.Dim);
        }

        // ---------------- внешний вид ----------------

        void LateUpdate()
        {
            if (!IsSpawned)
                return;
            if (Look.Value != m_ShownLook)
                ApplyLook();

            if (IsDead != m_ShownDead)
            {
                m_ShownDead = IsDead;
                m_Collider.enabled = !IsDead;
                if (IsDead)
                    Body.linearVelocity = Vector2.zero;
            }

            if (Weapon.Value != m_ShownWeapon)
            {
                m_ShownWeapon = Weapon.Value;
                var st = WeaponStats.Of(m_ShownWeapon);
                m_WeaponSr.sprite = st.Sprite != null ? Art.Get(st.Sprite) : null;
            }

            // Чужих бойцов поворачиваем плавно: значение угла приходит по сети рывками.
            m_ShownAim = IsOwner ? Aim.Value : Mathf.LerpAngle(m_ShownAim, Aim.Value, 1f - Mathf.Exp(-20f * Time.deltaTime));
            float aim = Mathf.DeltaAngle(0f, m_ShownAim);
            bool left = Mathf.Abs(aim) > 90f;

            Vector2 pos = transform.position;
            float speed = Time.deltaTime > 0f ? (pos - m_LastPos).magnitude / Time.deltaTime : 0f;
            m_LastPos = pos;

            // Глубина: кто ниже на экране, тот ближе к камере и рисуется поверх.
            int depth = Layers.Depth(pos.y);
            bool rolling = Rolling.Value && !IsDead;
            m_BodySr.sortingOrder = IsDead ? Layers.Corpse : depth;
            m_ShadowSr.enabled = !IsDead;

            if (IsDead)
            {
                m_BodySr.sprite = m_DeadSprite;
                m_BodySr.flipX = false;
                m_BodySr.transform.localRotation = Quaternion.identity;
            }
            else if (rolling)
            {
                if (m_RollSpin == 0f)
                    Sfx.PlayAt("roll", pos, 0.8f);
                m_RollSpin += Time.deltaTime;
                if (m_Roll != null)
                {
                    // Все кадры переката укладываются в его длительность (0,34 с).
                    m_BodySr.sprite = m_Roll[Mathf.Min(m_Roll.Length - 1, Mathf.FloorToInt(m_RollSpin / 0.34f * m_Roll.Length))];
                    m_BodySr.transform.localRotation = Quaternion.identity;
                }
                else
                {
                    // Нет кадров переката: крутим бок, читается так же.
                    m_BodySr.sprite = m_Side[0];
                    m_BodySr.transform.localRotation = Quaternion.Euler(0f, 0f, (left ? 1f : -1f) * m_RollSpin * 1100f);
                }
            }
            else
            {
                m_RollSpin = 0f;
                m_BodySr.transform.localRotation = Quaternion.identity;
                Sprite[] set = aim > 50f && aim < 130f ? m_Up : aim < -50f && aim > -130f ? m_Down : m_Side;
                if (speed > 0.4f)
                    m_AnimTime += Time.deltaTime * Mathf.Clamp(speed / 5f, 0.6f, 1.6f);
                else
                    m_AnimTime = 0f;
                int frame = speed > 0.4f ? Mathf.FloorToInt(m_AnimTime * 10f) % set.Length : 0;
                // На месте играет анимация стойки (дыхание), если она нарисована.
                if (speed <= 0.4f && m_Idle != null)
                    m_BodySr.sprite = m_Idle[Mathf.FloorToInt((Time.time + m_IdlePhase) * 8f) % m_Idle.Length];
                else
                    m_BodySr.sprite = set[frame];
                // Шаг звучит дважды за цикл анимации, на кадрах, где нога касается пола.
                int beat = speed > 0.4f ? Mathf.FloorToInt(m_AnimTime * 10f) / 2 : -1;
                if (beat != m_LastStep && beat >= 0)
                    Step();
                m_LastStep = beat;
                m_BodySr.flipX = set == m_Side && left;
            }

            // Оружие у руки, поворачивается к прицелу. Влево отражаем по вертикали, иначе оно
            // окажется вверх ногами. Целясь вверх, персонаж держит оружие за собой.
            bool showWeapon = !IsDead && !rolling && m_WeaponSr.sprite != null;
            m_WeaponSr.enabled = showWeapon;
            float swing = 0f;
            if (m_SwingTimer > 0f)
            {
                m_SwingTimer -= Time.deltaTime;
                float k = 1f - Mathf.Clamp01(m_SwingTimer / 0.18f);
                swing = m_SwingSign * Mathf.Lerp(80f, -80f, k);
            }
            m_WeaponPivot.localRotation = Quaternion.Euler(0f, 0f, aim + swing);
            m_WeaponPivot.localPosition = new Vector3(left ? -0.15f : 0.15f, HandHeight, 0f);
            m_WeaponSr.flipY = left;
            m_WeaponSr.sortingOrder = aim > 20f && aim < 160f ? depth - 1 : depth + 1;

            m_FlashTimer -= Time.deltaTime;
            m_FlashSr.enabled = m_FlashTimer > 0f && showWeapon;
            m_FlashSr.flipY = left;
            m_FlashSr.sortingOrder = depth + 2;

            m_HurtTimer -= Time.deltaTime;
            Color tint = m_KindTint;
            m_BodySr.color = m_HurtTimer > 0f ? new Color(1f, 0.35f, 0.45f) : tint;
        }
    }
}
