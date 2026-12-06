using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StickmanGame
{
    /// <summary>
    /// Управление игроком. Движение считает владелец (NetworkTransform в режиме Owner), поэтому
    /// отклик мгновенный; атаки, подбор и урон проходят через сервер.
    ///   WASD движение, мышь прицел, ЛКМ атака, ПКМ или E подобрать / бросить оружие,
    ///   Пробел перекат (неуязвимость к пулям), Shift посмотреть дальше.
    /// </summary>
    [RequireComponent(typeof(Fighter))]
    public class PlayerBrain : NetworkBehaviour
    {
        public float WalkSpeed = 6.5f;
        // Перекат: короче и медленнее рывка, зато всё это время пули проходят мимо.
        public float DashSpeed = 11.5f;
        public float DashTime = 0.34f;
        public float DashCooldown = 0.75f;

        /// <summary>Ввод отдаёт ИИ: прохождение уровня без человека для записи видео и тестов.</summary>
        public static bool Autopilot;

        public static PlayerBrain Local { get; private set; }

        Fighter m_Fighter;
        NetworkTransform m_Net;
        Vector2 m_Move, m_DashDir;
        float m_DashUntil, m_NextDash, m_NextAttack, m_LastSentAim = 999f;
        public Fighter Fighter => m_Fighter;
        public bool IsDashing => Time.time < m_DashUntil;
        public float DashReady01 => Mathf.Clamp01(1f - (m_NextDash - Time.time) / DashCooldown);

        void Awake()
        {
            m_Fighter = GetComponent<Fighter>();
            m_Net = GetComponent<NetworkTransform>();
        }

        public override void OnNetworkSpawn()
        {
            // Автопрогон: урон по игрокам снижен, чтобы ИИ дошёл до конца уровня и попал в видео целиком.
            if (IsServer && Autopilot)
                m_Fighter.DamageTakenScale = 0.5f;
            if (!IsOwner)
                return;
            Local = this;
            m_Fighter.Body.bodyType = RigidbodyType2D.Dynamic;
            Vector2 spawn = Layout.PlayerSpawn((int)OwnerClientId);
            m_Fighter.Body.position = spawn;
            transform.position = spawn;
        }

        public override void OnNetworkDespawn()
        {
            if (Local == this)
                Local = null;
        }

        /// <summary>Сервер переносит игрока на точку появления. Позицию пишет владелец, поэтому просим его.</summary>
        public void ServerTeleport(Vector2 at) => TeleportRpc(at);

        [Rpc(SendTo.Owner)]
        void TeleportRpc(Vector2 at)
        {
            m_Fighter.Body.position = at;
            m_Fighter.Body.linearVelocity = Vector2.zero;
            if (m_Net != null)
                m_Net.Teleport(at, Quaternion.identity, transform.localScale);
            else
                transform.position = at;
        }

        [Rpc(SendTo.Server)]
        void AttackRpc(Vector2 dir) => m_Fighter.ServerAttack(dir);

        [Rpc(SendTo.Server)]
        void InteractRpc(Vector2 dir) => MatchDirector.Instance?.ServerInteract(m_Fighter, dir);

        [Rpc(SendTo.Server)]
        void ThrowRpc(Vector2 dir) => MatchDirector.Instance?.ServerThrow(m_Fighter, dir);

        /// <summary>Патроны кончились: ЛКМ метает пустое оружие в прицел, а не щёлкает впустую.</summary>
        bool OutOfAmmo => !m_Fighter.Stats.Melee && m_Fighter.Ammo.Value == 0;
        float m_NextThrow;

        void TryThrow(Vector2 dir)
        {
            if (Time.time < m_NextThrow)
                return;
            m_NextThrow = Time.time + 0.4f;
            ThrowRpc(dir);
        }

        void Update()
        {
            if (!IsOwner || !IsSpawned)
                return;
            m_Move = Vector2.zero;
            if (m_Fighter.IsDead || GameApp.InputBlocked)
                return;

            if (Autopilot)
                AutopilotInput(out m_Move);
            else
                HumanInput();
        }

        void HumanInput()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null || mouse == null)
                return;
            if (kb.wKey.isPressed) m_Move.y += 1f;
            if (kb.sKey.isPressed) m_Move.y -= 1f;
            if (kb.dKey.isPressed) m_Move.x += 1f;
            if (kb.aKey.isPressed) m_Move.x -= 1f;
            m_Move = Vector2.ClampMagnitude(m_Move, 1f);

            var cam = Camera.main;
            if (cam != null)
            {
                Vector2 mouseWorld = cam.ScreenToWorldPoint(mouse.position.ReadValue());
                SetAim(mouseWorld - m_Fighter.Position);
            }

            if (kb.spaceKey.wasPressedThisFrame)
                TryDash(m_Move.sqrMagnitude > 0.01f ? m_Move : m_Fighter.AimDir);
            if (mouse.leftButton.wasPressedThisFrame && !IsDashing && OutOfAmmo)
                TryThrow(m_Fighter.AimDir);
            else if (mouse.leftButton.isPressed && !IsDashing && !OutOfAmmo)
                TryAttack();
            if (mouse.rightButton.wasPressedThisFrame || kb.eKey.wasPressedThisFrame)
                InteractRpc(m_Fighter.AimDir);
        }

        void SetAim(Vector2 dir)
        {
            if (dir.sqrMagnitude < 0.0001f)
                return;
            float a = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            // Шлём угол только при заметном изменении: меньше лишних обновлений по сети.
            if (Mathf.Abs(Mathf.DeltaAngle(a, m_LastSentAim)) > 0.5f)
            {
                m_Fighter.Aim.Value = a;
                m_LastSentAim = a;
            }
        }

        void TryAttack()
        {
            // Кулдаун проверяется и тут, и на сервере: тут только чтобы не слать лишние запросы.
            if (Time.time < m_NextAttack)
                return;
            m_NextAttack = Time.time + m_Fighter.Stats.Cooldown;
            AttackRpc(m_Fighter.AimDir);
        }

        void TryDash(Vector2 dir)
        {
            if (Time.time < m_NextDash || dir.sqrMagnitude < 0.01f)
                return;
            m_DashDir = dir.normalized;
            m_DashUntil = Time.time + DashTime;
            m_NextDash = Time.time + DashCooldown;
            m_Fighter.Rolling.Value = true;
        }

        void FixedUpdate()
        {
            if (!IsOwner || !IsSpawned)
                return;
            var body = m_Fighter.Body;
            if (m_Fighter.Rolling.Value && !IsDashing)
                m_Fighter.Rolling.Value = false;
            if (m_Fighter.IsDead)
                body.linearVelocity = Vector2.zero;
            else if (IsDashing)
                body.linearVelocity = m_DashDir * DashSpeed;
            else
                body.linearVelocity = m_Move * WalkSpeed;
        }

        // ---------------- автопилот ----------------

        readonly List<Vector2> m_Path = new List<Vector2>();
        float m_NextRepath;
        Vector2 m_PathGoal;

        void AutopilotInput(out Vector2 move)
        {
            move = Vector2.zero;
            Vector2 me = m_Fighter.Position;
            var st = m_Fighter.Stats;
            bool armedGun = !st.Melee && m_Fighter.Ammo.Value > 0;

            Fighter target = null;
            float best = float.MaxValue;
            foreach (var f in Fighter.All)
            {
                if (f.IsDead || !m_Fighter.IsHostileTo(f))
                    continue;
                float d = Vector2.Distance(me, f.Position) + (Sight.Clear(me, f.Position) ? 0f : 8f);
                if (d < best) { best = d; target = f; }
            }

            // Без оружия сначала идём к ближайшему стволу или бите, если они недалеко.
            Vector2? goal = null;
            // С битой меняем её на заряженный ствол, если он рядом: так в записи видны и выстрелы.
            bool wantAny = m_Fighter.Weapon.Value == WeaponType.Fists || (!st.Melee && m_Fighter.Ammo.Value == 0);
            bool wantGun = st.Melee && m_Fighter.Weapon.Value != WeaponType.Fists;
            if (wantAny || wantGun)
            {
                var p = Pickup.Nearest(me, wantAny ? 9f : 6f, weaponsOnly: true, gunsOnly: wantGun);
                if (p != null)
                {
                    goal = p.transform.position;
                    if (Vector2.Distance(me, p.transform.position) < 1.1f)
                        AutoInteract(m_Fighter.AimDir);
                }
            }

            // Захват точки: соперник далеко, значит идём стоять на точке, а не гоняемся за ним.
            var match = MatchDirector.Instance;
            if (match != null && match.IsKoth && goal == null &&
                (target == null || Vector2.Distance(me, target.Position) > 7f))
            {
                goal = match.ZoneCenter + new Vector2(Mathf.Sin(Time.time + OwnerClientId), Mathf.Cos(Time.time * 0.7f)) * 0.8f;
                if (target != null && Sight.Clear(me, target.Position) && armedGun)
                {
                    SetAim(target.Position - me);
                    TryAttack();
                }
                target = null;
            }

            if (target != null)
            {
                Vector2 to = target.Position - me;
                bool see = Sight.Clear(me, target.Position);
                if (see)
                    SetAim(to);
                float dist = to.magnitude;
                if (see && armedGun && dist < 11f)
                {
                    TryAttack();
                    if (dist < 4f) move = -to.normalized * 0.6f; // держим дистанцию
                    if (goal == null) { move += Strafe(to); return; }
                }
                else if (see && st.Melee && dist < st.Range + 0.3f)
                {
                    TryAttack();
                    return;
                }
                else if (see && !armedGun && !st.Melee && dist < 7f)
                {
                    TryThrow(to.normalized); // пустой ствол бросаем во врага
                }
                if (see && dist < 3.5f && dist > 1.8f && Random.value < 0.02f)
                    TryDash(to);
                goal ??= target.Position;
            }

            if (goal == null)
                return;
            if (Time.time >= m_NextRepath || Vector2.Distance(goal.Value, m_PathGoal) > 1.5f)
            {
                m_NextRepath = Time.time + 0.4f;
                m_PathGoal = goal.Value;
                Layout.FindPath(me, goal.Value, m_Path);
            }
            while (m_Path.Count > 0 && Vector2.Distance(me, m_Path[0]) < 0.35f)
                m_Path.RemoveAt(0);
            Vector2 next = m_Path.Count > 0 ? m_Path[0] : goal.Value;
            move = (next - me).normalized;
            if (target == null || !Sight.Clear(me, target.Position))
                SetAim(move);
        }

        float m_NextInteract;

        void AutoInteract(Vector2 dir)
        {
            if (Time.time < m_NextInteract)
                return;
            m_NextInteract = Time.time + 0.5f;
            InteractRpc(dir);
        }

        Vector2 Strafe(Vector2 to)
        {
            float s = Mathf.Sin(Time.time * 1.3f + OwnerClientId);
            return new Vector2(-to.y, to.x).normalized * s * 0.5f;
        }
    }

    /// <summary>
    /// Прямая видимость: мешают только стены и стволы деревьев. Ящики и бочки не загораживают
    /// обзор: враг видит игрока за ящиком и стреляет, но пуля бьётся о ящик и ломает его.
    /// Так за ящиком можно прятаться, пока он цел.
    /// </summary>
    public static class Sight
    {
        static readonly RaycastHit2D[] s_Hits = new RaycastHit2D[16];

        public static bool Clear(Vector2 a, Vector2 b)
        {
            var filter = new ContactFilter2D { useTriggers = false };
            int n = Physics2D.Linecast(a, b, filter, s_Hits);
            for (int i = 0; i < n; i++)
                if (s_Hits[i].collider.attachedRigidbody == null)
                    return false;
            return true;
        }
    }
}
