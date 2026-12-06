using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Локальные эффекты попаданий: кровь на полу, искры, всплывающие цифры, тряска и стоп-кадр.
    /// Только картинка, на правила игры не влияет, поэтому по сети не синхронизируется.
    /// </summary>
    public static class Fx
    {
        const int MaxDecals = 400;
        static readonly Queue<SpriteRenderer> s_Decals = new Queue<SpriteRenderer>();
        static Transform s_Root;
        static FxRunner s_Runner;

        static Transform Root
        {
            get
            {
                if (s_Root == null)
                {
                    var go = new GameObject("Fx");
                    s_Root = go.transform;
                    s_Runner = go.AddComponent<FxRunner>();
                }
                return s_Root;
            }
        }

        public static void Blood(Vector2 at, Vector2 dir, int count)
        {
            dir = dir.sqrMagnitude > 0.001f ? dir.normalized : Random.insideUnitCircle.normalized;
            for (int i = 0; i < count; i++)
            {
                SpriteRenderer sr;
                if (s_Decals.Count >= MaxDecals)
                    sr = s_Decals.Dequeue();
                else
                    sr = Art.Renderer(Root, "Blood", null, Layers.Decal);
                sr.sprite = Art.Get("blood_" + Random.Range(0, 3));
                // Брызги летят по направлению удара: сразу видно, откуда стреляли.
                Vector2 p = at + dir * Random.Range(0.1f, 1.4f) + Random.insideUnitCircle * 0.35f;
                sr.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
                float s = Random.Range(0.7f, 1.4f);
                sr.transform.localScale = new Vector3(s, s, 1f);
                float k = Random.Range(0.75f, 1f);
                sr.color = new Color(k, k, k, 1f);
                s_Decals.Enqueue(sr);
            }
        }

        public static void Spark(Vector2 at)
        {
            var sr = Art.Renderer(Root, "Spark", "muzzle_flash", Layers.Flash + 3000);
            sr.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            sr.transform.localScale = new Vector3(0.6f, 0.6f, 1f);
            sr.color = new Color(2f, 1.8f, 1.2f);
            s_Runner.Fade(sr, 0.12f);
        }

        public static void Popup(Vector2 at, string text, Color color, bool big = false) =>
            GameUi.Instance?.Popup(at, text, color, big);

        public static void Shake(float amount) => GameCamera.AddTrauma(amount);

        /// <summary>Короткая заморозка кадра при убийстве. В сетевой игре не делаем: время у всех общее.</summary>
        public static void HitStop(float seconds)
        {
            if (!GameApp.IsSingleplayer || Root == null)
                return;
            s_Runner.StartCoroutine(s_Runner.Stop(seconds));
        }

        public static void ClearDecals()
        {
            while (s_Decals.Count > 0)
            {
                var sr = s_Decals.Dequeue();
                if (sr != null)
                    Object.Destroy(sr.gameObject);
            }
        }
    }

    public class FxRunner : MonoBehaviour
    {
        struct Fading
        {
            public SpriteRenderer Sr;
            public float Life, Total;
        }

        readonly List<Fading> m_Fading = new List<Fading>();

        public void Fade(SpriteRenderer sr, float seconds) =>
            m_Fading.Add(new Fading { Sr = sr, Life = seconds, Total = seconds });

        public IEnumerator Stop(float seconds)
        {
            if (Time.timeScale < 0.5f)
                yield break;
            Time.timeScale = 0.05f;
            yield return new WaitForSecondsRealtime(seconds);
            if (!GameApp.InputBlocked)
                Time.timeScale = 1f;
        }

        void Update()
        {
            for (int i = m_Fading.Count - 1; i >= 0; i--)
            {
                var f = m_Fading[i];
                f.Life -= Time.unscaledDeltaTime;
                if (f.Sr == null || f.Life <= 0f)
                {
                    if (f.Sr != null)
                        Destroy(f.Sr.gameObject);
                    m_Fading.RemoveAt(i);
                    continue;
                }
                var c = f.Sr.color;
                c.a = f.Life / f.Total;
                f.Sr.color = c;
                m_Fading[i] = f;
            }
        }
    }
}
