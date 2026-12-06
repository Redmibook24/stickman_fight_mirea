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

        /// <summary>Обломки: несколько кусков спрайта разлетаются и тают. Только картинка.</summary>
        public static void Debris(Vector2 at, Sprite sprite)
        {
            for (int i = 0; i < 6; i++)
            {
                var sr = Art.Renderer(Root, "Debris", null, Layers.Flash + 3000);
                sr.sprite = sprite;
                sr.transform.SetPositionAndRotation(at + Vector2.up * 0.3f, Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
                sr.transform.localScale = new Vector3(0.35f, 0.35f, 1f);
                s_Runner.Fly(sr, Random.insideUnitCircle.normalized * Random.Range(2f, 5f), 0.45f);
            }
            Shake(0.2f);
        }

        public static void Shake(float amount) => GameCamera.AddTrauma(amount * Settings.Shake);

        /// <summary>
        /// Взрыв бочки: вспышка (кадры explosion_N, если художник их нарисовал, иначе раздутая
        /// вспышка выстрела), пятно гари, тряска и звук. Только картинка, урон считает сервер.
        /// </summary>
        public static void Explosion(Vector2 at, float radius)
        {
            var frames = Art.TryFrames("explosion");
            var sr = Art.Renderer(Root, "Explosion", null, Layers.Flash + 3000);
            sr.transform.position = at + Vector2.up * 0.4f;
            if (frames != null)
            {
                s_Runner.Animate(sr, frames, 0.05f);
            }
            else
            {
                sr.sprite = Art.Get("muzzle_flash");
                sr.transform.localScale = new Vector3(radius * 2.4f, radius * 2.4f, 1f);
                sr.color = new Color(3f, 1.6f, 0.6f);
                s_Runner.Fade(sr, 0.35f);
            }
            // Гарь на полу остаётся, как кровь: видно, где рвануло.
            var scorch = Art.Renderer(Root, "Scorch", "blood_" + Random.Range(0, 3), Layers.Decal - 1);
            scorch.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            scorch.transform.localScale = new Vector3(2.6f, 2.2f, 1f);
            scorch.color = new Color(0.08f, 0.05f, 0.08f, 0.75f);
            s_Decals.Enqueue(scorch);
            for (int i = 0; i < 6; i++)
                Spark(at + Random.insideUnitCircle * radius * 0.5f + Vector2.up * 0.4f);
            Sfx.PlayAt("explosion", at, 1f);
            Shake(0.8f);
            HitStop(0.05f);
        }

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

        /// <summary>Кусок летит, крутится и тает.</summary>
        public void Fly(SpriteRenderer sr, Vector2 velocity, float seconds) => StartCoroutine(FlyRoutine(sr, velocity, seconds));

        IEnumerator FlyRoutine(SpriteRenderer sr, Vector2 velocity, float seconds)
        {
            float t = 0f;
            while (t < seconds && sr != null)
            {
                t += Time.deltaTime;
                sr.transform.position += (Vector3)(velocity * Time.deltaTime);
                sr.transform.Rotate(0f, 0f, 720f * Time.deltaTime);
                velocity *= 0.9f;
                var c = sr.color;
                c.a = 1f - t / seconds;
                sr.color = c;
                yield return null;
            }
            if (sr != null) Destroy(sr.gameObject);
        }

        /// <summary>Проиграть кадры один раз и убрать спрайт.</summary>
        public void Animate(SpriteRenderer sr, Sprite[] frames, float frameTime) => StartCoroutine(Play(sr, frames, frameTime));

        IEnumerator Play(SpriteRenderer sr, Sprite[] frames, float frameTime)
        {
            foreach (var f in frames)
            {
                if (sr == null) yield break;
                sr.sprite = f;
                yield return new WaitForSecondsRealtime(frameTime);
            }
            if (sr != null) Destroy(sr.gameObject);
        }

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
