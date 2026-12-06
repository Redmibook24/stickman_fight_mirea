using UnityEngine;
using UnityEngine.InputSystem;

namespace StickmanGame
{
    /// <summary>
    /// Камера вида три четверти: следует за игроком со сдвигом в сторону прицела
    /// (Shift сдвигает дальше) и трясётся от выстрелов и попаданий.
    /// Размер ортографической камеры подобран под пиксель-арт: 270 пикселей спрайтов по высоте
    /// экрана, на 1080p это ровно 4 экранных пикселя на пиксель спрайта.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class GameCamera : MonoBehaviour
    {
        public const float ReferenceHeight = 270f;

        public float LookAhead = 0.3f;
        public float ShiftLookAhead = 0.75f;
        public float Follow = 9f;
        // Камера не вращается: в виде три четверти поворот ломает «пол внизу, стены сверху».
        public float SwayDegrees = 0f;
        public float ShakeDistance = 0.4f;
        public float ShakeDegrees = 0f;

        static float s_Trauma;
        Camera m_Cam;
        Vector2 m_Base;

        public static void AddTrauma(float amount) => s_Trauma = Mathf.Min(1f, s_Trauma + amount);

        void Awake()
        {
            m_Cam = GetComponent<Camera>();
            m_Cam.orthographic = true;
            m_Cam.orthographicSize = ReferenceHeight * 0.5f / Art.PixelsPerUnit;
            m_Cam.backgroundColor = Palette.Background;
            m_Cam.clearFlags = CameraClearFlags.SolidColor;
            m_Cam.allowMSAA = false;
        }

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            var local = PlayerBrain.Local;
            Vector2 target;
            if (local != null)
            {
                Vector2 pos = local.Fighter.Position;
                Vector2 offset;
                var mouse = Mouse.current;
                if (PlayerBrain.Autopilot || mouse == null)
                    offset = local.Fighter.AimDir * 2f;
                else
                {
                    // Сдвиг считаем от экрана, а не от мира: иначе камера «убегает» за курсором.
                    Vector2 m = mouse.position.ReadValue();
                    Vector2 v = (m - new Vector2(Screen.width, Screen.height) * 0.5f) / Screen.height;
                    bool far = Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
                    offset = (Vector2)(transform.rotation * v) * (m_Cam.orthographicSize * 2f) * (far ? ShiftLookAhead : LookAhead);
                }
                target = pos + offset;
                LevelBuilder.FadeCrowns(pos);
            }
            else
            {
                // Без игрока (меню, ожидание) камера медленно облетает уровень.
                float t = Time.unscaledTime * 0.07f;
                target = new Vector2(Mathf.Sin(t) * 12f, Mathf.Cos(t * 1.3f) * 6f);
            }

            m_Base = Vector2.Lerp(m_Base, target, 1f - Mathf.Exp(-Follow * dt));
            s_Trauma = Mathf.Max(0f, s_Trauma - dt * 1.6f);
            float shake = s_Trauma * s_Trauma;
            float seed = Time.unscaledTime * 25f;
            Vector2 jitter = new Vector2(Mathf.PerlinNoise(seed, 0f) - 0.5f, Mathf.PerlinNoise(0f, seed) - 0.5f) * 2f * ShakeDistance * shake;
            float roll = Mathf.Sin(Time.unscaledTime * 0.6f) * SwayDegrees + (Mathf.PerlinNoise(seed, seed) - 0.5f) * 2f * ShakeDegrees * shake;

            transform.SetPositionAndRotation(new Vector3(m_Base.x + jitter.x, m_Base.y + jitter.y, -10f),
                Quaternion.Euler(0f, 0f, roll));
        }
    }
}
