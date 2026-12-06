using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// ИИ врага, работает только на сервере. Видит игрока в конусе и на расстоянии, слышит выстрелы
    /// и удары рядом, идёт по клеткам карты к последнему месту, где видел цель.
    /// Стрелок перед выстрелом замирает на долю секунды: это подсказка игроку уйти с линии огня.
    /// </summary>
    [RequireComponent(typeof(Fighter))]
    public class EnemyBrain : NetworkBehaviour
    {
        public float ViewRange = 11f;
        public float ViewAngle = 120f;    // половина конуса в градусах
        public float MeleeSpeed = 4.6f;
        public float GunSpeed = 3.3f;
        public float AimWindup = 0.45f;
        public float MeleeWindup = 0.25f;
        public float TurnSpeed = 540f;

        Fighter m_Me;
        Fighter m_Target;
        Vector2 m_LastSeen, m_Home;
        float m_LastSeenTime = -100f, m_Windup, m_NextRepath, m_NextIdleTurn, m_IdleAim;
        bool m_Alerted, m_Spotted;
        readonly List<Vector2> m_Path = new List<Vector2>();
        Vector2 m_PathGoal;

        public bool IsAlerted => m_Alerted;

        void Awake() => m_Me = GetComponent<Fighter>();

        public override void OnNetworkSpawn()
        {
            if (!IsServer)
                return;
            m_Me.Body.bodyType = RigidbodyType2D.Dynamic;
            m_Me.Body.mass = 3f; // игрок не должен легко расталкивать врагов
            m_Home = transform.position;
            m_IdleAim = m_Me.Aim.Value = Random.Range(0f, 360f);
            // Бегун почти вдвое быстрее игрока и бьёт сразу; громила медленный, с долгим замахом.
            if (m_Me.Kind.Value == EnemyKind.Runner)
            {
                MeleeSpeed = 8f;
                MeleeWindup = 0.12f;
                ViewRange = 13f;
            }
            else if (m_Me.Kind.Value == EnemyKind.Brute)
            {
                MeleeSpeed = 2.8f;
                MeleeWindup = 0.45f;
                m_Me.Body.mass = 10f;
            }
        }

        /// <summary>Шум выстрела или удара: враг идёт проверить, даже если не видел игрока.</summary>
        public void Hear(Vector2 at)
        {
            if (m_Me.IsDead)
                return;
            m_Alerted = true;
            if (Time.time - m_LastSeenTime > 1f)
            {
                m_LastSeen = at;
                m_LastSeenTime = Time.time;
            }
        }

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned)
                return;
            var body = m_Me.Body;
            var match = MatchDirector.Instance;
            if (m_Me.IsDead || match == null || match.State.Value != MatchState.Playing)
            {
                body.linearVelocity = Vector2.zero;
                return;
            }

            Vector2 me = m_Me.Position;
            Fighter seen = Look(me);
            if (seen == null && m_Me.LastAttacker != null && !m_Me.LastAttacker.IsDead)
            {
                // Получил удар в спину: разворачивается к обидчику.
                Hear(m_Me.LastAttacker.Position);
            }
            if (seen != null)
            {
                // «Заметил» звучит при первом взгляде на игрока, даже если до этого враг шёл на шум.
                if (!m_Spotted)
                {
                    m_Spotted = true;
                    AlertRpc();
                }
                m_Target = seen;
                m_LastSeen = seen.Position;
                m_LastSeenTime = Time.time;
                m_Alerted = true;
            }

            var st = m_Me.Stats;
            bool gun = !st.Melee && m_Me.Ammo.Value > 0;
            Vector2 move = Vector2.zero;
            Vector2? face = null;

            if (seen != null)
            {
                Vector2 to = seen.Position - me;
                float dist = to.magnitude;
                face = to;
                if (gun && dist < ViewRange - 1f)
                {
                    // Стрелок: замирает, целится, стреляет.
                    if (m_Windup <= 0f)
                        m_Windup = Time.time + AimWindup;
                    else if (Time.time >= m_Windup && Facing(to) < 12f)
                    {
                        m_Me.ServerAttack(to);
                        m_Windup = Time.time + st.Cooldown + 0.35f;
                    }
                    if (dist > 7f)
                        move = PathTo(me, seen.Position) * 0.5f;
                }
                else if (!gun && dist < st.Range + 0.25f)
                {
                    // Короткий замах перед ударом: игрок успевает ударить первым или отскочить.
                    if (m_Windup <= 0f)
                        m_Windup = Time.time + MeleeWindup;
                    else if (Time.time >= m_Windup && Facing(to) < 30f)
                    {
                        m_Me.ServerAttack(to);
                        m_Windup = Time.time + st.Cooldown + MeleeWindup;
                    }
                }
                else
                {
                    m_Windup = 0f;
                    move = PathTo(me, seen.Position);
                }
            }
            else if (m_Alerted && Time.time - m_LastSeenTime < 6f)
            {
                m_Windup = 0f;
                if (Vector2.Distance(me, m_LastSeen) > 0.8f)
                {
                    move = PathTo(me, m_LastSeen);
                    face = move;
                }
            }
            else
            {
                // Спокойное состояние: стоит и иногда поворачивает голову.
                m_Alerted = false;
                m_Spotted = false;
                m_Windup = 0f;
                if (Time.time >= m_NextIdleTurn)
                {
                    m_NextIdleTurn = Time.time + Random.Range(2f, 4f);
                    m_IdleAim += Random.Range(-90f, 90f);
                }
                face = new Vector2(Mathf.Cos(m_IdleAim * Mathf.Deg2Rad), Mathf.Sin(m_IdleAim * Mathf.Deg2Rad));
                if (Vector2.Distance(me, m_Home) > 1.5f)
                    move = PathTo(me, m_Home) * 0.5f;
            }

            if (face.HasValue && face.Value.sqrMagnitude > 0.0001f)
            {
                float want = Mathf.Atan2(face.Value.y, face.Value.x) * Mathf.Rad2Deg;
                m_Me.Aim.Value = Mathf.MoveTowardsAngle(m_Me.Aim.Value, want, TurnSpeed * Time.fixedDeltaTime);
            }
            float speed = gun ? GunSpeed : MeleeSpeed;
            body.linearVelocity = move * speed;
        }

        /// <summary>Враг заметил игрока: короткий звук и «!» над головой, как подсказка «тебя видят».</summary>
        [Rpc(SendTo.ClientsAndHost)]
        void AlertRpc()
        {
            Sfx.PlayAt("alert", m_Me.Position, 0.6f);
            Fx.Popup(m_Me.Position + Vector2.up * 2.1f, "!", Palette.Yellow, big: true);
        }

        float Facing(Vector2 to) =>
            Mathf.Abs(Mathf.DeltaAngle(m_Me.Aim.Value, Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg));

        Fighter Look(Vector2 me)
        {
            Fighter best = null;
            float bestDist = ViewRange;
            foreach (var f in Fighter.All)
            {
                if (f.Team != Team.Players || f.IsDead)
                    continue;
                Vector2 to = f.Position - me;
                float d = to.magnitude;
                if (d > bestDist)
                    continue;
                // Вплотную или уже встревожен: видит во все стороны. Иначе только перед собой.
                bool inCone = d < 2.5f || m_Alerted || Facing(to) < ViewAngle;
                if (inCone && Sight.Clear(me, f.Position))
                {
                    best = f;
                    bestDist = d;
                }
            }
            return best;
        }

        Vector2 PathTo(Vector2 me, Vector2 goal)
        {
            if (Sight.Clear(me, goal) && Vector2.Distance(me, goal) < 6f)
                return (goal - me).normalized; // в прямой видимости путь не нужен
            if (Time.time >= m_NextRepath || Vector2.Distance(goal, m_PathGoal) > 1.5f)
            {
                m_NextRepath = Time.time + 0.4f + Random.value * 0.2f;
                m_PathGoal = goal;
                Layout.FindPath(me, goal, m_Path);
            }
            while (m_Path.Count > 0 && Vector2.Distance(me, m_Path[0]) < 0.35f)
                m_Path.RemoveAt(0);
            if (m_Path.Count == 0)
                return Vector2.zero;
            return (m_Path[0] - me).normalized;
        }
    }
}
