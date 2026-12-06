using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>Что-то, что ломается от пуль, ударов, бросков и взрывов. Урон принимает только сервер.</summary>
    public interface IBreakable
    {
        void ServerDamage(int amount, Fighter attacker);
    }

    /// <summary>
    /// Ящик-укрытие. Держит несколько попаданий и закрывает от пуль, пока цел; сломанный
    /// с шансом <see cref="DropChance"/> роняет пистолет, дробовик или аптечку.
    /// Ящики возвращаются на свои места так же, как бочки.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class Crate : NetworkBehaviour, IBreakable
    {
        public const float DropChance = 0.35f;

        public readonly NetworkVariable<int> Hp = new NetworkVariable<int>(90);
        public static readonly List<Crate> All = new List<Crate>();

        SpriteRenderer m_Sr;
        float m_HitFlash, m_Shake;
        bool m_Broken;

        void Awake()
        {
            var body = GetComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.gravityScale = 0f;
            m_Sr = Art.Renderer(transform, "Sprite", "crate", 0);
            m_Sr.transform.localPosition = new Vector3(0f, 0.125f, 0f); // холст 16x20: крышка торчит над клеткой
        }

        public override void OnNetworkSpawn()
        {
            All.Add(this);
            m_Sr.sortingOrder = Layers.Depth(transform.position.y - 0.45f);
        }

        public override void OnNetworkDespawn() => All.Remove(this);

        public void ServerDamage(int amount, Fighter attacker)
        {
            if (!IsServer || m_Broken)
                return;
            Hp.Value -= amount;
            if (Hp.Value > 0)
            {
                HitRpc();
                return;
            }
            m_Broken = true;
            BreakRpc(transform.position);
            MatchDirector.Instance?.OnCrateBroken(this);
            NetworkObject.Despawn(true);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void HitRpc()
        {
            m_HitFlash = 0.08f;
            m_Shake = 0.12f;
            Sfx.PlayAt("hit_wall", transform.position, 0.6f, 0.7f);
        }

        [Rpc(SendTo.ClientsAndHost)]
        void BreakRpc(Vector2 at)
        {
            Fx.Debris(at, Art.Get("crate"));
            Sfx.PlayAt("bat_hit", at, 0.9f, 0.7f);
        }

        void Update()
        {
            m_HitFlash -= Time.deltaTime;
            m_Shake -= Time.deltaTime;
            m_Sr.color = m_HitFlash > 0f ? new Color(1f, 0.75f, 0.6f) : Color.white;
            // Ящик вздрагивает от попадания: видно, что он поддаётся.
            float dx = m_Shake > 0f ? Mathf.Sin(Time.time * 90f) * 0.05f : 0f;
            m_Sr.transform.localPosition = new Vector3(dx, 0.125f, 0f);
        }
    }
}
