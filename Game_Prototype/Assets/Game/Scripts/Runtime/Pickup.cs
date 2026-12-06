using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Предмет на полу: оружие с остатком патронов или аптечка. Брошенное оружие летит,
    /// крутится и бьёт первого врага на пути. Полёт считает сервер.
    /// </summary>
    public class Pickup : NetworkBehaviour
    {
        public const int ThrowDamage = 55;
        public const float ThrowSpeed = 24f;

        public readonly NetworkVariable<WeaponType> Type = new NetworkVariable<WeaponType>(WeaponType.Pistol);
        public readonly NetworkVariable<int> Ammo = new NetworkVariable<int>(0);
        public readonly NetworkVariable<bool> Flying = new NetworkVariable<bool>(false);

        public static readonly List<Pickup> All = new List<Pickup>();

        Vector2 m_Velocity;
        Fighter m_Thrower;
        SpriteRenderer m_Sr;
        WeaponType m_Shown = (WeaponType)255;
        float m_Spin;

        static readonly RaycastHit2D[] s_Hits = new RaycastHit2D[8];

        public bool IsWeapon => Type.Value != WeaponType.Medkit;
        public bool IsUseful => !IsWeapon || WeaponStats.Of(Type.Value).Melee || Ammo.Value > 0;

        void Awake()
        {
            m_Sr = Art.Renderer(transform, "Sprite", null, Layers.Pickup);
        }

        public override void OnNetworkSpawn() => All.Add(this);
        public override void OnNetworkDespawn() => All.Remove(this);

        public void ServerLaunch(Vector2 velocity, Fighter thrower)
        {
            m_Velocity = velocity;
            m_Thrower = thrower;
            Flying.Value = velocity.sqrMagnitude > 0.01f;
        }

        public static Pickup Nearest(Vector2 at, float radius, bool weaponsOnly, bool gunsOnly = false)
        {
            Pickup best = null;
            float bestD = radius;
            foreach (var p in All)
            {
                if (p == null || !p.IsSpawned || p.Flying.Value)
                    continue;
                if (weaponsOnly && (!p.IsWeapon || !p.IsUseful))
                    continue;
                if (gunsOnly && (!p.IsWeapon || WeaponStats.Of(p.Type.Value).Melee || p.Ammo.Value == 0))
                    continue;
                float d = Vector2.Distance(at, p.transform.position);
                if (d < bestD)
                {
                    bestD = d;
                    best = p;
                }
            }
            return best;
        }

        void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || !Flying.Value)
                return;
            float dt = Time.fixedDeltaTime;
            Vector2 pos = transform.position;
            Vector2 step = m_Velocity * dt;
            var filter = new ContactFilter2D { useTriggers = false };
            int n = Physics2D.CircleCast(pos, 0.2f, step.normalized, filter, s_Hits, step.magnitude);
            for (int i = 0; i < n; i++)
            {
                var breakable = s_Hits[i].collider.GetComponentInParent<IBreakable>();
                if (breakable != null && m_Velocity.magnitude > 8f)
                    breakable.ServerDamage(ThrowDamage, m_Thrower);
                var f = s_Hits[i].collider.GetComponentInParent<Fighter>();
                if (f != null)
                {
                    if (f == m_Thrower || f.IsDead || (m_Thrower != null && !m_Thrower.IsHostileTo(f)))
                        continue;
                    // Урон только от настоящего броска, а не от оружия, выпавшего из рук убитого.
                    if (m_Velocity.magnitude > 8f)
                        f.ApplyDamage(ThrowDamage, m_Velocity.normalized, m_Thrower, melee: true);
                }
                else
                    BumpRpc(s_Hits[i].point);
                // Ударился: отскакивает назад и падает.
                transform.position = s_Hits[i].centroid - step.normalized * 0.05f;
                m_Velocity = -m_Velocity * 0.15f;
                Flying.Value = false;
                return;
            }
            transform.position = pos + step;
            // Брошенное оружие почти не тормозит первые метры: долетает до врага, а не падает под ноги.
            m_Velocity *= Mathf.Exp(-1.2f * dt);
            if (m_Velocity.magnitude < 1.5f)
                Flying.Value = false;
        }

        [Rpc(SendTo.ClientsAndHost)]
        void BumpRpc(Vector2 at) => Sfx.PlayAt("hit_wall", at);

        void LateUpdate()
        {
            if (Type.Value != m_Shown)
            {
                m_Shown = Type.Value;
                m_Sr.sprite = Art.Get(WeaponStats.Of(m_Shown).Sprite);
            }
            if (Flying.Value)
            {
                // В полёте оружие на высоте руки и поверх всего: видно, как оно летит во врага.
                m_Spin += Time.deltaTime * 900f;
                m_Sr.transform.localRotation = Quaternion.Euler(0f, 0f, m_Spin);
                m_Sr.transform.localScale = Vector3.one;
                m_Sr.transform.localPosition = new Vector3(0f, Fighter.HandHeight, 0f);
                m_Sr.sortingOrder = Layers.Depth(transform.position.y) + 3;
            }
            else
            {
                // Лёгкая пульсация: видно, что предмет можно взять.
                m_Sr.transform.localPosition = Vector3.zero;
                m_Sr.sortingOrder = Layers.Pickup;
                float s = 1f + Mathf.Sin(Time.time * 5f) * 0.08f;
                m_Sr.transform.localScale = new Vector3(s, s, 1f);
                m_Sr.color = IsUseful ? Color.white : new Color(0.6f, 0.6f, 0.6f);
            }
        }
    }
}
