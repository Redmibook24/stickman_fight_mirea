using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Пули без отдельных сетевых объектов. Сервер летит каждой пулей лучом по шагам физики
    /// и засчитывает попадание; клиентам уходит только «выстрел» (точка и скорость) и «конец»
    /// (где пуля остановилась). Полёт по прямой клиент рисует сам, поэтому трафик не зависит
    /// от времени полёта и от числа клиентов почти не растёт.
    /// </summary>
    public class BulletSystem : NetworkBehaviour
    {
        public const float Life = 1.2f;
        public static BulletSystem Instance { get; private set; }

        struct ServerBullet
        {
            public int Id;
            public Vector2 Pos, Vel;
            public float Life;
            public int Damage;
            public Fighter Owner;
            public Team Team;
        }

        class Visual
        {
            public SpriteRenderer Sr;
            public Vector2 Pos, Vel;
            public float Life;
        }

        readonly List<ServerBullet> m_Bullets = new List<ServerBullet>();
        readonly Dictionary<int, Visual> m_Visuals = new Dictionary<int, Visual>();
        readonly Stack<SpriteRenderer> m_Pool = new Stack<SpriteRenderer>();
        int m_NextId;

        static readonly RaycastHit2D[] s_Hits = new RaycastHit2D[8];

        public override void OnNetworkSpawn() => Instance = this;

        public override void OnNetworkDespawn()
        {
            if (Instance == this)
                Instance = null;
            foreach (var v in m_Visuals.Values)
                if (v.Sr != null) Destroy(v.Sr.gameObject);
            m_Visuals.Clear();
        }

        public void Fire(Fighter owner, Vector2 pos, Vector2 vel, int damage)
        {
            if (!IsServer)
                return;
            int id = ++m_NextId;
            m_Bullets.Add(new ServerBullet
            {
                Id = id, Pos = pos, Vel = vel, Life = Life, Damage = damage, Owner = owner, Team = owner.Team,
            });
            FireRpc(id, pos, vel, owner.Team == Team.Enemies);
        }

        public void ClearAll()
        {
            m_Bullets.Clear();
        }

        void FixedUpdate()
        {
            if (!IsServer)
                return;
            float dt = Time.fixedDeltaTime;
            var filter = new ContactFilter2D { useTriggers = false };
            for (int i = m_Bullets.Count - 1; i >= 0; i--)
            {
                var b = m_Bullets[i];
                Vector2 step = b.Vel * dt;
                float len = step.magnitude;
                int n = Physics2D.Raycast(b.Pos, step / len, filter, s_Hits, len);
                bool ended = false;
                for (int h = 0; h < n && !ended; h++)
                {
                    var col = s_Hits[h].collider;
                    var breakable = col.GetComponentInParent<IBreakable>();
                    if (breakable != null)
                    {
                        breakable.ServerDamage(b.Damage, b.Owner);
                        EndRpc(b.Id, s_Hits[h].point, true);
                        ended = true;
                        continue;
                    }
                    var f = col.GetComponentInParent<Fighter>();
                    if (f != null)
                    {
                        // Перекатывающийся боец неуязвим для пуль: пуля летит дальше.
                        bool hostile = b.Owner != null ? b.Owner.IsHostileTo(f) : f.Team != b.Team;
                        if (!hostile || f.IsDead || f.Rolling.Value)
                            continue;
                        f.ApplyDamage(b.Damage, step / len, b.Owner, melee: false);
                        EndRpc(b.Id, s_Hits[h].point, false);
                        ended = true;
                    }
                    else if (col.attachedRigidbody == null)
                    {
                        EndRpc(b.Id, s_Hits[h].point, true);
                        ended = true;
                    }
                }
                b.Pos += step;
                b.Life -= dt;
                if (!ended && b.Life <= 0f)
                    ended = true; // улетела: клиент уберёт её сам по времени жизни
                if (ended)
                    m_Bullets.RemoveAt(i);
                else
                    m_Bullets[i] = b;
            }
        }

        [Rpc(SendTo.ClientsAndHost)]
        void FireRpc(int id, Vector2 pos, Vector2 vel, bool enemy)
        {
            var sr = m_Pool.Count > 0 ? m_Pool.Pop() : Art.Renderer(transform, "Bullet", "bullet", Layers.Bullet);
            sr.gameObject.SetActive(true);
            // HDR-цвет: пули светятся через bloom. Вражеские красноватые, свои жёлтые.
            sr.color = enemy ? new Color(2.2f, 0.6f, 0.7f) : new Color(2.2f, 2f, 1.2f);
            sr.transform.position = pos + Vector2.up * Fighter.HandHeight;
            sr.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(vel.y, vel.x) * Mathf.Rad2Deg);
            // Вражеские пули крупнее: в жанре их должно быть хорошо видно, чтобы увернуться.
            sr.transform.localScale = enemy ? new Vector3(1.6f, 1.6f, 1f) : Vector3.one;
            m_Visuals[id] = new Visual { Sr = sr, Pos = pos, Vel = vel, Life = Life };
        }

        [Rpc(SendTo.ClientsAndHost)]
        void EndRpc(int id, Vector2 at, bool wall)
        {
            if (m_Visuals.TryGetValue(id, out var v))
            {
                Release(v);
                m_Visuals.Remove(id);
            }
            if (wall)
            {
                Fx.Spark(at + Vector2.up * Fighter.HandHeight);
                Sfx.PlayAt("hit_wall", at, 0.5f);
            }
        }

        void Release(Visual v)
        {
            v.Sr.gameObject.SetActive(false);
            m_Pool.Push(v.Sr);
        }

        static readonly List<int> s_Done = new List<int>();

        void Update()
        {
            s_Done.Clear();
            foreach (var kv in m_Visuals)
            {
                var v = kv.Value;
                v.Pos += v.Vel * Time.deltaTime;
                v.Life -= Time.deltaTime;
                v.Sr.transform.position = v.Pos + Vector2.up * Fighter.HandHeight;
                v.Sr.sortingOrder = Layers.Depth(v.Pos.y) + 3;
                if (v.Life <= 0f)
                    s_Done.Add(kv.Key);
            }
            foreach (int id in s_Done)
            {
                Release(m_Visuals[id]);
                m_Visuals.Remove(id);
            }
        }
    }
}
