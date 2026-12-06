using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace StickmanGame
{
    /// <summary>
    /// Интерфейс на uGUI, собирается из кода: главное меню, HUD, пауза, итог раунда,
    /// всплывающие цифры и прицел. Шрифт встроенный, кириллицу он рисует без импорта ассетов.
    /// </summary>
    public class GameUi : MonoBehaviour
    {
        public static GameUi Instance { get; private set; }

        public event Action SingleClicked, HostClicked, QuitClicked, ResumeClicked, RestartClicked, MenuClicked;
        public event Action<string> JoinClicked;

        Font m_Font;
        RectTransform m_Root;
        GameObject m_Menu, m_Hud, m_Pause, m_End;
        Text m_Title, m_Status, m_Best;
        InputField m_Address;
        Text m_Hp, m_Weapon, m_Score, m_Combo, m_Enemies, m_Time, m_Hint, m_Players, m_EndTitle, m_EndStats, m_EndHelp, m_DeadNote;
        RectTransform m_HpFill, m_ComboFill, m_DashFill, m_Crosshair;
        Button m_RestartButton;
        RectTransform m_PopupLayer;

        struct PopupItem
        {
            public Text Text;
            public Vector2 World;
            public float Life, Total;
        }

        readonly List<PopupItem> m_Popups = new List<PopupItem>();

        void Awake()
        {
            Instance = this;
            m_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            if (FindAnyObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasGo = new GameObject("Ui", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            m_Root = (RectTransform)canvasGo.transform;

            m_PopupLayer = Panel(m_Root, "Popups", Color.clear);
            BuildHud();
            BuildMenu();
            BuildPause();
            BuildEnd();
            m_Crosshair = Panel(m_Root, "Crosshair", Color.clear);
            m_Crosshair.anchorMin = m_Crosshair.anchorMax = Vector2.zero;
            m_Crosshair.sizeDelta = new Vector2(40f, 40f);
            var ch = MakeImage(m_Crosshair, "Img", Color.white);
            ch.sprite = Art.Get("crosshair");
            ch.raycastTarget = false;
            Stretch(ch.rectTransform);
            ShowMenu("");
        }

        // ---------------- построение ----------------

        void BuildMenu()
        {
            m_Menu = Panel(m_Root, "Menu", new Color(0.06f, 0.02f, 0.08f, 0.72f)).gameObject;
            var root = (RectTransform)m_Menu.transform;

            m_Title = Label(root, "БИТВА ЖЕРДЯЕВ", 120, Palette.Pink, TextAnchor.MiddleCenter, bold: true);
            Place(m_Title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(1400f, 160f));
            Glow(m_Title, Palette.Cyan);
            var sub = Label(root, "сетевой экшен-шутер  ·  прототип", 34, Palette.Cyan, TextAnchor.MiddleCenter);
            Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -290f), new Vector2(1200f, 50f));

            var col = Panel(root, "Buttons", Color.clear);
            Place(col, new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(620f, 420f));
            var layout = col.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18f;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;

            MakeButton(col, "ОДИНОЧНАЯ ИГРА", () => SingleClicked?.Invoke());
            MakeButton(col, "СОЗДАТЬ СЕРВЕР", () => HostClicked?.Invoke());
            var joinRow = Panel(col, "JoinRow", Color.clear);
            joinRow.gameObject.AddComponent<LayoutElement>().preferredHeight = 76f;
            var h = joinRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 12f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            m_Address = MakeInput(joinRow, PlayerPrefs.GetString("last_address", "127.0.0.1"));
            m_Address.GetComponent<LayoutElement>().preferredWidth = 240f;
            var join = MakeButton(joinRow, "ПОДКЛЮЧИТЬСЯ", () =>
            {
                PlayerPrefs.SetString("last_address", m_Address.text);
                JoinClicked?.Invoke(m_Address.text);
            });
            join.GetComponent<LayoutElement>().preferredWidth = 370f;
            MakeButton(col, "ВЫХОД", () => QuitClicked?.Invoke());

            m_Status = Label(root, "", 30, Palette.Yellow, TextAnchor.MiddleCenter);
            Place(m_Status.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 300f), new Vector2(1400f, 50f));
            m_Best = Label(root, "", 30, Palette.Dim, TextAnchor.MiddleCenter);
            Place(m_Best.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 250f), new Vector2(1400f, 50f));
            var help = Label(root,
                "WASD  движение     мышь  прицел     ЛКМ  атака     ПКМ / E  взять или бросить оружие\n" +
                "Пробел  перекат     Shift  смотреть дальше     R  заново     Esc  пауза",
                28, Palette.Text, TextAnchor.MiddleCenter);
            Place(help.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 130f), new Vector2(1700f, 100f));
        }

        void BuildHud()
        {
            m_Hud = Panel(m_Root, "Hud", Color.clear).gameObject;
            var root = (RectTransform)m_Hud.transform;

            var hpBack = Panel(root, "HpBack", new Color(0f, 0f, 0f, 0.55f));
            Place(hpBack, new Vector2(0f, 1f), new Vector2(40f, -40f), new Vector2(420f, 34f), new Vector2(0f, 1f));
            m_HpFill = Panel(hpBack, "HpFill", Palette.Pink);
            m_HpFill.anchorMin = Vector2.zero;
            m_HpFill.anchorMax = Vector2.one;
            m_HpFill.offsetMin = new Vector2(3f, 3f);
            m_HpFill.offsetMax = new Vector2(-3f, -3f);
            m_Hp = Label(hpBack, "100", 26, Palette.Text, TextAnchor.MiddleCenter, bold: true);
            Stretch(m_Hp.rectTransform);

            m_Weapon = Label(root, "", 40, Palette.Text, TextAnchor.UpperLeft, bold: true);
            Place(m_Weapon.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -86f), new Vector2(700f, 60f), new Vector2(0f, 1f));
            Glow(m_Weapon, Palette.Pink);

            var dashBack = Panel(root, "DashBack", new Color(0f, 0f, 0f, 0.55f));
            Place(dashBack, new Vector2(0f, 1f), new Vector2(40f, -150f), new Vector2(200f, 12f), new Vector2(0f, 1f));
            m_DashFill = Panel(dashBack, "DashFill", Palette.Cyan);
            m_DashFill.anchorMin = Vector2.zero;
            m_DashFill.anchorMax = Vector2.one;
            m_Players = Label(root, "", 26, Palette.Dim, TextAnchor.UpperLeft);
            Place(m_Players.rectTransform, new Vector2(0f, 1f), new Vector2(40f, -172f), new Vector2(700f, 40f), new Vector2(0f, 1f));

            m_Score = Label(root, "0", 72, Palette.Yellow, TextAnchor.UpperRight, bold: true);
            Place(m_Score.rectTransform, new Vector2(1f, 1f), new Vector2(-40f, -26f), new Vector2(700f, 90f), new Vector2(1f, 1f));
            Glow(m_Score, Palette.Pink);
            m_Combo = Label(root, "", 46, Palette.Pink, TextAnchor.UpperRight, bold: true);
            Place(m_Combo.rectTransform, new Vector2(1f, 1f), new Vector2(-40f, -112f), new Vector2(700f, 60f), new Vector2(1f, 1f));
            var comboBack = Panel(root, "ComboBack", new Color(0f, 0f, 0f, 0.4f));
            Place(comboBack, new Vector2(1f, 1f), new Vector2(-40f, -176f), new Vector2(220f, 8f), new Vector2(1f, 1f));
            m_ComboFill = Panel(comboBack, "ComboFill", Palette.Pink);
            m_ComboFill.anchorMin = Vector2.zero;
            m_ComboFill.anchorMax = Vector2.one;

            m_Enemies = Label(root, "", 34, Palette.Text, TextAnchor.UpperCenter, bold: true);
            Place(m_Enemies.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(600f, 50f), new Vector2(0.5f, 1f));
            m_Time = Label(root, "", 28, Palette.Dim, TextAnchor.UpperCenter);
            Place(m_Time.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -76f), new Vector2(600f, 40f), new Vector2(0.5f, 1f));

            m_Hint = Label(root, "", 30, Palette.Cyan, TextAnchor.MiddleCenter);
            Place(m_Hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(1000f, 50f));
            m_DeadNote = Label(root, "", 44, Palette.Pink, TextAnchor.MiddleCenter, bold: true);
            Place(m_DeadNote.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -200f), new Vector2(1400f, 60f));
            Glow(m_DeadNote, Color.black);
        }

        void BuildPause()
        {
            m_Pause = Panel(m_Root, "Pause", new Color(0.06f, 0.02f, 0.08f, 0.8f)).gameObject;
            var root = (RectTransform)m_Pause.transform;
            var t = Label(root, "ПАУЗА", 110, Palette.Pink, TextAnchor.MiddleCenter, bold: true);
            Place(t.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 230f), new Vector2(1000f, 150f));
            Glow(t, Palette.Cyan);
            var col = Panel(root, "Buttons", Color.clear);
            Place(col, new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(560f, 280f));
            var layout = col.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18f;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            MakeButton(col, "ПРОДОЛЖИТЬ", () => ResumeClicked?.Invoke());
            m_RestartButton = MakeButton(col, "ЗАНОВО", () => RestartClicked?.Invoke());
            MakeButton(col, "В ГЛАВНОЕ МЕНЮ", () => MenuClicked?.Invoke());
        }

        void BuildEnd()
        {
            m_End = Panel(m_Root, "End", new Color(0.06f, 0.02f, 0.08f, 0.55f)).gameObject;
            var root = (RectTransform)m_End.transform;
            m_EndTitle = Label(root, "", 120, Palette.Pink, TextAnchor.MiddleCenter, bold: true);
            Place(m_EndTitle.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 140f), new Vector2(1700f, 160f));
            Glow(m_EndTitle, Palette.Cyan);
            m_EndStats = Label(root, "", 44, Palette.Text, TextAnchor.MiddleCenter);
            Place(m_EndStats.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(1500f, 140f));
            m_EndHelp = Label(root, "", 34, Palette.Yellow, TextAnchor.MiddleCenter);
            Place(m_EndHelp.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, -140f), new Vector2(1500f, 60f));
        }

        // ---------------- состояние ----------------

        public void ShowMenu(string status)
        {
            m_Menu.SetActive(true);
            m_Hud.SetActive(false);
            m_Pause.SetActive(false);
            m_End.SetActive(false);
            m_Status.text = status;
            int best = PlayerPrefs.GetInt("best_score", 0);
            m_Best.text = best > 0 ? $"Рекорд: {best}" : "";
        }

        public void SetStatus(string status) => m_Status.text = status;

        public void ShowGame()
        {
            m_Menu.SetActive(false);
            m_Hud.SetActive(true);
            m_Pause.SetActive(false);
        }

        public void ShowPause(bool on, bool canRestart)
        {
            m_Pause.SetActive(on);
            m_RestartButton.gameObject.SetActive(canRestart);
        }

        public bool MenuVisible => m_Menu.activeSelf;
        public bool PauseVisible => m_Pause.activeSelf;

        void Update()
        {
            float t = Time.unscaledTime;
            if (m_Menu.activeSelf)
            {
                // Заголовок покачивается и переливается: живое меню без анимационных ассетов.
                m_Title.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.7f) * 3f);
                m_Title.color = Color.Lerp(Palette.Pink, Palette.Yellow, Mathf.PingPong(t * 0.6f, 1f));
            }

            bool inGame = !m_Menu.activeSelf && !m_Pause.activeSelf;
            Cursor.visible = !inGame;
            m_Crosshair.gameObject.SetActive(inGame && Mouse.current != null && !PlayerBrain.Autopilot);
            if (m_Crosshair.gameObject.activeSelf)
            {
                Vector2 mp = Mouse.current.position.ReadValue();
                RectTransformUtility.ScreenPointToLocalPointInRectangle(m_Root, mp, null, out var local);
                m_Crosshair.anchoredPosition = local + m_Root.rect.size * 0.5f;
                m_Crosshair.localRotation = Quaternion.Euler(0f, 0f, t * 90f);
            }

            UpdateHud();
            UpdatePopups();
        }

        void UpdateHud()
        {
            var match = MatchDirector.Instance;
            var me = PlayerBrain.Local;
            bool show = m_Hud.activeSelf && match != null;
            if (!m_Hud.activeSelf)
                return;
            m_End.SetActive(show && match.State.Value != MatchState.Playing && !m_Pause.activeSelf);
            if (!show)
            {
                m_Enemies.text = "ожидание сервера";
                return;
            }

            m_Enemies.text = $"ВРАГИ  {match.EnemiesLeft.Value} / {match.EnemiesTotal.Value}";
            m_Time.text = FormatTime(match.Elapsed);
            m_Score.text = match.Score.Value.ToString();
            m_Combo.text = match.Combo.Value > 1 ? $"КОМБО x{match.Combo.Value}" : "";
            m_ComboFill.anchorMax = new Vector2(match.ComboLeft01, 1f);
            m_ComboFill.parent.gameObject.SetActive(match.Combo.Value > 0);
            m_Players.text = GameApp.IsSingleplayer ? "" : $"игроков в сессии: {CountPlayers()}";

            if (me != null)
            {
                var f = me.Fighter;
                float hp01 = Mathf.Clamp01((float)f.Hp.Value / f.MaxHp);
                m_HpFill.anchorMax = new Vector2(hp01, 1f);
                m_HpFill.GetComponent<Image>().color = hp01 > 0.35f ? Palette.Pink : Color.Lerp(Palette.Blood, Palette.Yellow, Mathf.PingPong(Time.unscaledTime * 4f, 1f));
                m_Hp.text = $"{f.Hp.Value} / {f.MaxHp}";
                var st = f.Stats;
                m_Weapon.text = st.Melee ? st.Name.ToUpperInvariant() : $"{st.Name.ToUpperInvariant()}   {f.Ammo.Value} / {st.MaxAmmo}";
                m_DashFill.anchorMax = new Vector2(me.DashReady01, 1f);

                var near = Pickup.Nearest(f.Position, 1.3f, weaponsOnly: true);
                if (f.IsDead)
                    m_Hint.text = "";
                else if (near != null)
                    m_Hint.text = $"ПКМ / E  взять: {WeaponStats.Of(near.Type.Value).Name}";
                else if (!st.Melee && f.Ammo.Value == 0)
                    m_Hint.text = "патроны кончились, ПКМ  бросить";
                else
                    m_Hint.text = "";

                m_DeadNote.text = f.IsDead && match.State.Value == MatchState.Playing ? "ТЫ ПОГИБ.  ЖДИ КОНЦА РАУНДА" : "";
            }

            if (m_End.activeSelf)
            {
                bool cleared = match.State.Value == MatchState.Cleared;
                m_EndTitle.text = cleared ? "УРОВЕНЬ ЗАЧИЩЕН" : "ТЫ ПОГИБ";
                m_EndTitle.color = cleared ? Palette.Cyan : Palette.Pink;
                int kills = me != null ? me.Fighter.Kills.Value : 0;
                m_EndStats.text = $"очки  {match.Score.Value}     время  {FormatTime(match.Elapsed)}\n" +
                                  $"твоих убийств  {kills}     врагов осталось  {match.EnemiesLeft.Value}";
                bool host = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
                m_EndHelp.text = host ? "R  заново      Esc  меню" : "R  попросить перезапуск      Esc  меню";
            }
        }

        static int CountPlayers()
        {
            int n = 0;
            foreach (var f in Fighter.All)
                if (f.Team == Team.Players) n++;
            return n;
        }

        static string FormatTime(float seconds)
        {
            int s = Mathf.FloorToInt(seconds);
            return $"{s / 60:00}:{s % 60:00}";
        }

        // ---------------- всплывающий текст ----------------

        public void Popup(Vector2 world, string text, Color color, bool big)
        {
            var label = Label(m_PopupLayer, text, big ? 46 : 30, color, TextAnchor.MiddleCenter, bold: true);
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = Vector2.zero;
            label.rectTransform.sizeDelta = new Vector2(400f, 60f);
            Glow(label, Color.black);
            float life = big ? 1.1f : 0.7f;
            m_Popups.Add(new PopupItem { Text = label, World = world, Life = life, Total = life });
        }

        void UpdatePopups()
        {
            var cam = Camera.main;
            for (int i = m_Popups.Count - 1; i >= 0; i--)
            {
                var p = m_Popups[i];
                p.Life -= Time.unscaledDeltaTime;
                if (p.Life <= 0f || cam == null || p.Text == null)
                {
                    if (p.Text != null) Destroy(p.Text.gameObject);
                    m_Popups.RemoveAt(i);
                    continue;
                }
                float k = 1f - p.Life / p.Total;
                Vector2 sp = cam.WorldToScreenPoint(p.World + Vector2.up * k * 0.8f);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(m_Root, sp, null, out var local);
                p.Text.rectTransform.anchoredPosition = local + m_Root.rect.size * 0.5f;
                float s = k < 0.15f ? Mathf.Lerp(1.6f, 1f, k / 0.15f) : 1f;
                p.Text.rectTransform.localScale = new Vector3(s, s, 1f);
                var c = p.Text.color;
                c.a = Mathf.Clamp01(p.Life / p.Total * 2f);
                p.Text.color = c;
                m_Popups[i] = p;
            }
        }

        // ---------------- фабрика элементов ----------------

        static RectTransform Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            Stretch(rt);
            if (color.a > 0f)
            {
                var img = go.AddComponent<Image>();
                img.color = color;
                img.raycastTarget = false;
            }
            return rt;
        }

        static Image MakeImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.color = color;
            return img;
        }

        Text Label(Transform parent, string text, int size, Color color, TextAnchor anchor, bool bold = false)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = m_Font;
            t.text = text;
            t.fontSize = size;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.color = color;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        static void Glow(Text t, Color color)
        {
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(color.r, color.g, color.b, 0.9f);
            o.effectDistance = new Vector2(3f, -3f);
            var s = t.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, 0.8f);
            s.effectDistance = new Vector2(6f, -6f);
        }

        Button MakeButton(Transform parent, string text, Action onClick)
        {
            var img = MakeImage(parent, "Button", new Color(0.12f, 0.05f, 0.16f, 0.95f));
            img.gameObject.AddComponent<LayoutElement>().preferredHeight = 76f;
            var outline = img.gameObject.AddComponent<Outline>();
            outline.effectColor = Palette.Pink;
            outline.effectDistance = new Vector2(3f, -3f);
            var b = img.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.55f, 0.8f);
            colors.pressedColor = Palette.Cyan;
            colors.selectedColor = Color.white;
            b.colors = colors;
            bool back = text == "В ГЛАВНОЕ МЕНЮ" || text == "ВЫХОД";
            b.onClick.AddListener(() => { Sfx.Play(back ? "ui_back" : "ui_click", 0.6f, 0f); onClick(); });
            // Звук наведения: меню отзывается, ещё до нажатия.
            var trigger = img.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => Sfx.Play("ui_hover", 0.35f, 0f));
            trigger.triggers.Add(enter);
            var label = Label(img.transform, text, 38, Palette.Text, TextAnchor.MiddleCenter, bold: true);
            Stretch(label.rectTransform);
            return b;
        }

        InputField MakeInput(Transform parent, string value)
        {
            var img = MakeImage(parent, "Address", new Color(0.04f, 0.02f, 0.06f, 0.95f));
            img.gameObject.AddComponent<LayoutElement>();
            var outline = img.gameObject.AddComponent<Outline>();
            outline.effectColor = Palette.Cyan;
            outline.effectDistance = new Vector2(3f, -3f);
            var field = img.gameObject.AddComponent<InputField>();
            var text = Label(img.transform, "", 34, Palette.Text, TextAnchor.MiddleCenter);
            text.supportRichText = false;
            Stretch(text.rectTransform);
            var hint = Label(img.transform, "адрес сервера", 30, Palette.Dim, TextAnchor.MiddleCenter);
            Stretch(hint.rectTransform);
            field.textComponent = text;
            field.placeholder = hint;
            field.text = value;
            return field;
        }

        static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pos, Vector2 size, Vector2? pivot = null)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot ?? new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }
    }
}
