using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Взрывающаяся бочка. Пуля, удар или брошенное оружие отнимают у неё прочность; на нуле
    /// она взрывается и бьёт всех в радиусе (своих тоже), урон падает к краю. Соседние бочки
    /// подрываются по цепочке. Убийства взрывом засчитываются тому, кто подорвал бочку.
    /// Всё решает сервер, клиентам уходит только «взорвалась здесь».
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class Barrel : NetworkBehaviour, IBreakable
    {
        public const float Radius = 2.8f;
        public const int MaxDamage = 130;
        public const int MinDamage = 30;

        public readonly NetworkVariable<int> Hp = new NetworkVariable<int>(40);
        public static readonly List<Barrel> All = new List<Barrel>();

        SpriteRenderer m_Sr;
        bool m_Exploded;
        float m_HitFlash;

        void Awake()
        {
            var body = GetComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            m_Sr = Art.Renderer(transform, "Sprite", "barrel", 0);
            m_Sr.transform.localPosition = new Vector3(0f, 0.3f, 0f); // холст 16x24: бочка стоит на точке
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            m_Sr.sortingOrder = Layers.Depth(transform.position.y - 0.3f);
        }

        public override void OnNetworkDespawn() => All.Remove(this);

        public void ServerDamage(int amount, Fighter attacker)
        {
            if (!IsServer || m_Exploded)
                return;
            Hp.Value -= amount;
            if (Hp.Value <= 0)
                Explode(attacker);
            else
                HitRpc();
        }

        void Explode(Fighter attacker)
        {
            m_Exploded = true;
            Vector2 pos = transform.position;
            ExplodeRpc(pos);
            MatchDirector.Instance?.Noise(pos, 20f, attacker);
            GameApp.Log($"бочка взорвалась, подорвал {(attacker != null ? attacker.DisplayName : "никто")}");

            foreach (var f in Fighter.All.ToArray())
            {
                if (f.IsDead)
                    continue;
                Vector2 to = f.Position - pos;
                float d = to.magnitude;
                // Стена между бочкой и бойцом гасит взрыв: иначе он бил бы сквозь здание.
                if (d > Radius || !Sight.Clear(pos, f.Position))
                    continue;
                int dmg = Mathf.RoundToInt(Mathf.Lerp(MaxDamage, MinDamage, d / Radius));
                f.ApplyDamage(dmg, to.sqrMagnitude > 0.01f ? to.normalized : Vector2.up, attacker, melee: false);
            }

            // Взрыв разносит ящики рядом.
            foreach (var crate in Crate.All.ToArray())
                if (crate != null && crate.IsSpawned && Vector2.Distance(crate.transform.position, pos) < Radius)
                    crate.ServerDamage(MaxDamage, attacker);

            // Цепная реакция с небольшой задержкой: слышно и видно, как бочки рвутся одна за другой.
            foreach (var other in All.ToArray())
                if (other != this && !other.m_Exploded && Vector2.Distance(other.transform.position, pos) < Radius)
                    other.StartCoroutine(other.ChainExplode(attacker));

            NetworkObject.Despawn(true);
        }

        IEnumerator ChainExplode(Fighter attacker)
        {
            yield return new WaitForSeconds(0.15f);
            if (IsSpawned && !m_Exploded)
                Explode(attacker);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void HitRpc()
        {
            m_HitFlash = 0.08f;
            Sfx.PlayAt("hit_wall", transform.position, 0.6f, 0.8f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void ExplodeRpc(Vector2 at) => Fx.Explosion(at, Radius);

        void Update()
        {
            m_HitFlash -= Time.deltaTime;
            m_Sr.color = m_HitFlash > 0f ? new Color(1f, 0.6f, 0.5f) : Color.white;
        }
    }
}
