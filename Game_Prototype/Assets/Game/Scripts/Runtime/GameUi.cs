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
        public event Action FindClicked;
        public event Action<LanDiscovery.Game> FoundClicked;
        public event Action<GameMode> ModeSelected;
        public event Action SettingsBack;

        Font m_Font;
        RectTransform m_Root;
        GameObject m_Menu, m_Hud, m_Pause, m_End, m_Browser, m_Settings;
        Image m_ModeSurvival, m_ModePvp, m_ModeKoth;
        InputField m_Nick;
        readonly List<Image> m_Swatches = new List<Image>();
        readonly Dictionary<Fighter, NameTag> m_Names = new Dictionary<Fighter, NameTag>();
        Text m_ModeNote, m_BrowserStatus, m_HostInfo, m_Board, m_Banner;
        RectTransform m_BrowserList;
        float m_BannerUntil;
        readonly List<LanDiscovery.Game> m_FoundGames = new List<LanDiscovery.Game>();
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
            BuildBrowser();
            BuildSettings();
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

            m_Title = Label(root, "БИТВА ЖЕРДЯЕВ", 104, Palette.Pink, TextAnchor.MiddleCenter, bold: true);
            Place(m_Title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -105f), new Vector2(1400f, 140f));
            Glow(m_Title, Palette.Cyan);
            var sub = Label(root, "сетевой экшен-шутер  ·  до 4 игроков", 30, Palette.Cyan, TextAnchor.MiddleCenter);
            Place(sub.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -190f), new Vector2(1200f, 46f));

            var col = Panel(root, "Buttons", Color.clear);
            Place(col, new Vector2(0.5f, 0.5f), new Vector2(0f, -30f), new Vector2(760f, 600f));
            var layout = col.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;

            // Выбор режима: три переключателя в ряд, выбранный подсвечен.
            var modeRow = Row(col, 66f);
            m_ModeSurvival = MakeButton(modeRow, "ВЫЖИВАНИЕ", () => PickMode(GameMode.Survival), 26).GetComponent<Image>();
            m_ModePvp = MakeButton(modeRow, "КАЖДЫЙ ЗА СЕБЯ", () => PickMode(GameMode.Deathmatch), 26).GetComponent<Image>();
            m_ModeKoth = MakeButton(modeRow, "ЗАХВАТ ТОЧКИ", () => PickMode(GameMode.KingOfHill), 26).GetComponent<Image>();
            m_ModeNote = Label(col, "", 24, Palette.Dim, TextAnchor.MiddleCenter);
            m_ModeNote.gameObject.AddComponent<LayoutElement>().preferredHeight = 30f;

            MakeButton(col, "ОДИНОЧНАЯ ИГРА", () => SingleClicked?.Invoke());
            MakeButton(col, "СОЗДАТЬ ИГРУ В СЕТИ", () => HostClicked?.Invoke());
            MakeButton(col, "НАЙТИ ИГРЫ В СЕТИ", () => FindClicked?.Invoke());
            var joinRow = Row(col, 66f);
            m_Address = MakeInput(joinRow, PlayerPrefs.GetString("last_address", "192.168.137.1"));
            m_Address.GetComponent<LayoutElement>().preferredWidth = 300f;
            var join = MakeButton(joinRow, "ПО АДРЕСУ", () =>
            {
                PlayerPrefs.SetString("last_address", m_Address.text);
                JoinClicked?.Invoke(m_Address.text);
            });
            join.GetComponent<LayoutElement>().preferredWidth = 440f;
            MakeButton(col, "НАСТРОЙКИ", () => ShowSettings(true));
            MakeButton(col, "ВЫХОД", () => QuitClicked?.Invoke());
            foreach (var le in col.GetComponentsInChildren<LayoutElement>())
                if (le.preferredHeight > 66f) le.preferredHeight = 66f;

            m_Status = Label(root, "", 28, Palette.Yellow, TextAnchor.MiddleCenter);
            Place(m_Status.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 175f), new Vector2(1000f, 40f));
            m_Best = Label(root, "", 26, Palette.Dim, TextAnchor.MiddleCenter);
            Place(m_Best.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, 140f), new Vector2(1000f, 36f));
            var help = Label(root,
                "WASD  движение     мышь  прицел     ЛКМ  атака\n" +
                "ПКМ / E  взять или бросить оружие     Пробел  перекат\n" +
                "Shift  смотреть дальше     R  заново     Esc  пауза",
                24, Palette.Text, TextAnchor.LowerLeft);
            Place(help.rectTransform, new Vector2(0f, 0f), new Vector2(40f, 36f), new Vector2(900f, 100f), new Vector2(0f, 0f));
            BuildProfile(root);
            PickMode(GameMode.Survival);
        }

        /// <summary>Справа снизу: ник и его цвет. Сохраняются сразу, в сети видны другим игрокам.</summary>
        void BuildProfile(RectTransform root)
        {
            var box = Panel(root, "Profile", new Color(0.12f, 0.05f, 0.16f, 0.9f));
            Place(box, new Vector2(1f, 0f), new Vector2(-40f, 36f), new Vector2(520f, 210f), new Vector2(1f, 0f));
            var cap = Label(box, "ТВОЙ НИК И ЕГО ЦВЕТ", 24, Palette.Dim, TextAnchor.UpperLeft, bold: true);
            Place(cap.rectTransform, new Vector2(0f, 1f), new Vector2(20f, -14f), new Vector2(480f, 34f), new Vector2(0f, 1f));
            m_Nick = MakeInput(box, Settings.Nick);
            m_Nick.characterLimit = Settings.MaxNickLength;
            Place((RectTransform)m_Nick.transform, new Vector2(0f, 1f), new Vector2(20f, -54f), new Vector2(480f, 62f), new Vector2(0f, 1f));
            m_Nick.onEndEdit.AddListener(v =>
            {
                Settings.Nick = v;
                m_Nick.text = Settings.Nick;
                Settings.Save();
            });
            var row = Panel(box, "Swatches", Color.clear);
            Place(row, new Vector2(0f, 0f), new Vector2(20f, 18f), new Vector2(480f, 54f), new Vector2(0f, 0f));
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 8f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            for (int i = 0; i < Palette.NickColors.Length; i++)
            {
                int index = i;
                var sw = MakeImage(row, "Swatch", Palette.NickColors[i]);
                sw.gameObject.AddComponent<LayoutElement>().preferredWidth = 52f;
                var o = sw.gameObject.AddComponent<Outline>();
                o.effectDistance = new Vector2(4f, -4f);
                var b = sw.gameObject.AddComponent<Button>();
                b.onClick.AddListener(() =>
                {
                    Settings.NickColor = index;
                    Settings.Save();
                    Sfx.Play("ui_click", 0.6f, 0f);
                    UpdateSwatches();
                });
                m_Swatches.Add(sw);
            }
            UpdateSwatches();
        }

        void UpdateSwatches()
        {
            for (int i = 0; i < m_Swatches.Count; i++)
                m_Swatches[i].GetComponent<Outline>().effectColor = i == Settings.NickColor ? Color.white : new Color(0f, 0f, 0f, 0.6f);
        }

        // ---------------- настройки ----------------

        Text m_FullscreenValue, m_VsyncValue, m_FpsValue;
        Dropdown m_Resolution;
        List<Vector2Int> m_ResOptions;

        void BuildSettings()
        {
            m_Settings = Panel(m_Root, "Settings", new Color(0.06f, 0.02f, 0.08f, 0.96f)).gameObject;
            var root = (RectTransform)m_Settings.transform;
            var t = Label(root, "НАСТРОЙКИ", 90, Palette.Pink, TextAnchor.MiddleCenter, bold: true);
            Place(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -120f), new Vector2(1200f, 120f));
            Glow(t, Palette.Cyan);

            var col = Panel(root, "Rows", Color.clear);
            Place(col, new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(1100f, 640f));
            var layout = col.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10f;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;

            SliderRow(col, "Общая громкость", Settings.Master, v => Settings.Master = v);
            SliderRow(col, "Музыка", Settings.Music, v => Settings.Music = v);
            SliderRow(col, "Звуки", Settings.Effects, v => { Settings.Effects = v; });
            SliderRow(col, "Тряска экрана", Settings.Shake, v => Settings.Shake = v);
            m_FullscreenValue = ButtonRow(col, "Полный экран", () => Settings.Fullscreen = !Settings.Fullscreen);
            m_Resolution = ResolutionRow(col);
            m_VsyncValue = ButtonRow(col, "Вертикальная синхронизация", () => Settings.VSync = !Settings.VSync);
            m_FpsValue = ButtonRow(col, "Ограничение кадров", () => Settings.FpsLimit = Settings.Next(Settings.FpsOptions, Settings.FpsLimit));

            var back = Panel(root, "Back", Color.clear);
            Place(back, new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(520f, 72f));
            var bl = back.gameObject.AddComponent<HorizontalLayoutGroup>();
            bl.childControlWidth = true;
            bl.childControlHeight = true;
            MakeButton(back, "НАЗАД", () => ShowSettings(false));
            m_Settings.SetActive(false);
            RefreshSettings();
        }

        void SliderRow(RectTransform parent, string name, float value, Action<float> onChange)
        {
            var row = Row(parent, 64f);
            var label = Label(row, name, 32, Palette.Text, TextAnchor.MiddleLeft, bold: true);
            label.gameObject.AddComponent<LayoutElement>().preferredWidth = 520f;
            var go = DefaultControls.CreateSlider(new DefaultControls.Resources());
            go.transform.SetParent(row, false);
            go.AddComponent<LayoutElement>().preferredWidth = 470f;
            var slider = go.GetComponent<Slider>();
            foreach (var img in go.GetComponentsInChildren<Image>())
                img.color = img.name == "Fill" ? Palette.Pink : img.name == "Handle" ? Palette.Cyan : new Color(0f, 0f, 0f, 0.6f);
            var percent = Label(row, "", 28, Palette.Dim, TextAnchor.MiddleRight);
            percent.gameObject.AddComponent<LayoutElement>().preferredWidth = 90f;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = value;
            percent.text = Mathf.RoundToInt(value * 100f) + "%";
            slider.onValueChanged.AddListener(v =>
            {
                onChange(v);
                percent.text = Mathf.RoundToInt(v * 100f) + "%";
            });
        }

        /// <summary>Разрешение выпадающим списком: все варианты видны сразу, разрешение экрана подписано.</summary>
        Dropdown ResolutionRow(RectTransform parent)
        {
            var row = Row(parent, 64f);
            var label = Label(row, "Разрешение", 32, Palette.Text, TextAnchor.MiddleLeft, bold: true);
            label.gameObject.AddComponent<LayoutElement>().preferredWidth = 520f;
            var go = DefaultControls.CreateDropdown(new DefaultControls.Resources());
            go.transform.SetParent(row, false);
            go.AddComponent<LayoutElement>().preferredWidth = 560f;
            var dd = go.GetComponent<Dropdown>();
            m_ResOptions = Settings.Resolutions();
            dd.ClearOptions();
            var labels = new List<string>();
            foreach (var r in m_ResOptions)
                labels.Add(r == Settings.Desktop ? $"{r.x} × {r.y}  (экран)" : $"{r.x} × {r.y}");
            dd.AddOptions(labels);
            // Оформление под меню: тёмные поля, костяной текст, пурпурная подсветка выбранного.
            foreach (var t in go.GetComponentsInChildren<Text>(true))
            {
                t.font = m_Font;
                t.fontSize = 28;
                t.color = Palette.Text;
                t.alignment = TextAnchor.MiddleCenter;
            }
            foreach (var img in go.GetComponentsInChildren<Image>(true))
                img.color = img.name == "Item Background" ? new Color(0.2f, 0.08f, 0.24f, 1f)
                    : img.name == "Item Checkmark" ? Palette.Cyan
                    : new Color(0.12f, 0.05f, 0.16f, 0.98f);
            var item = dd.template.GetComponentInChildren<Toggle>(true);
            var colors = item.colors;
            colors.highlightedColor = Palette.Pink;
            colors.selectedColor = Palette.Pink;
            item.colors = colors;
            ((RectTransform)item.transform).sizeDelta = new Vector2(0f, 48f);
            dd.template.sizeDelta = new Vector2(0f, 360f);
            dd.onValueChanged.AddListener(i =>
            {
                Settings.Resolution = m_ResOptions[i];
                Sfx.Play("ui_click", 0.6f, 0f);
            });
            return dd;
        }

        Text ButtonRow(RectTransform parent, string name, Action onClick)
        {
            var row = Row(parent, 64f);
            var label = Label(row, name, 32, Palette.Text, TextAnchor.MiddleLeft, bold: true);
            label.gameObject.AddComponent<LayoutElement>().preferredWidth = 520f;
            var b = MakeButton(row, "", () => { onClick(); RefreshSettings(); }, 30);
            b.GetComponent<LayoutElement>().preferredWidth = 560f;
            return b.GetComponentInChildren<Text>();
        }

        void RefreshSettings()
        {
            var r = Settings.Resolution;
            m_FullscreenValue.text = Settings.Fullscreen ? "ВКЛ" : "ВЫКЛ";
            int index = m_ResOptions.IndexOf(r);
            m_Resolution.SetValueWithoutNotify(index >= 0 ? index : m_ResOptions.Count - 1);
            m_VsyncValue.text = Settings.VSync ? "ВКЛ" : "ВЫКЛ";
            m_FpsValue.text = Settings.VSync ? "по монитору (синхронизация)" : Settings.FpsLabel(Settings.FpsLimit);
        }

        /// <summary>Настройки поверх меню или паузы; «Назад» возвращает туда, откуда открыли.</summary>
        public void ShowSettings(bool on)
        {
            m_Settings.SetActive(on);
            if (on)
                RefreshSettings();
            else
                SettingsBack?.Invoke();
        }

        void PickMode(GameMode mode)
        {
            SetMode(mode);
            ModeSelected?.Invoke(mode);
        }

        /// <summary>Подсветить выбранный режим (вызывается и из GameApp при запуске с ключом -mode).</summary>
        public void SetMode(GameMode mode)
        {
            Color on = Palette.Pink, off = new Color(0.12f, 0.05f, 0.16f, 0.95f);
            m_ModeSurvival.color = mode == GameMode.Survival ? on : off;
            m_ModePvp.color = mode == GameMode.Deathmatch ? on : off;
            m_ModeKoth.color = mode == GameMode.KingOfHill ? on : off;
            m_ModeNote.text = mode switch
            {
                GameMode.Survival => "бесконечные волны врагов, одному или вместе",
                GameMode.Deathmatch => $"игроки против игроков, до {MatchDirector.KillLimit} убийств, нужна игра в сети",
                _ => $"держи точку один, {MatchDirector.PointLimit / 2} секунд для победы, нужна игра в сети",
            };
        }

        /// <summary>Список игр в локальной сети: появляется поверх меню после «Найти игры в сети».</summary>
        void BuildBrowser()
        {
            m_Browser = Panel(m_Root, "Browser", new Color(0.06f, 0.02f, 0.08f, 0.94f)).gameObject;
            var root = (RectTransform)m_Browser.transform;
            var t = Label(root, "ИГРЫ В ЛОКАЛЬНОЙ СЕТИ", 72, Palette.Pink, TextAnchor.MiddleCenter, bold: true);
            Place(t.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(1400f, 100f));
            Glow(t, Palette.Cyan);
            m_BrowserStatus = Label(root, "", 30, Palette.Dim, TextAnchor.MiddleCenter);
            Place(m_BrowserStatus.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -230f), new Vector2(1600f, 44f));
            m_BrowserList = Panel(root, "List", Color.clear);
            Place(m_BrowserList, new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(900f, 470f));
            var layout = m_BrowserList.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 12f;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            var bottom = Panel(root, "Bottom", Color.clear);
            Place(bottom, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(900f, 76f));
            var h = bottom.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 14f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            MakeButton(bottom, "ОБНОВИТЬ", () => FindClicked?.Invoke());
            MakeButton(bottom, "НАЗАД", () => m_Browser.SetActive(false));
            m_Browser.SetActive(false);
        }

        public void ShowBrowser()
        {
            m_Browser.SetActive(true);
            m_FoundGames.Clear();
            for (int i = m_BrowserList.childCount - 1; i >= 0; i--)
                Destroy(m_BrowserList.GetChild(i).gameObject);
        }

        public void AddFound(LanDiscovery.Game g)
        {
            if (!m_Browser.activeSelf || m_FoundGames.Count >= 5)
                return;
            m_FoundGames.Add(g);
            string mode = ModeName(g.Mode);
            MakeButton(m_BrowserList, $"{g.Name}  ·  {mode}  ·  {g.Players}/{g.Max}  ·  {g.Address}", () => FoundClicked?.Invoke(g), 30);
        }

        public void SetSearching(bool searching)
        {
            if (!m_Browser.activeSelf)
                return;
            m_BrowserStatus.text = searching
                ? "поиск в Wi-Fi, хот-споте и проводной сети ..."
                : m_FoundGames.Count > 0
                    ? "нажми на игру, чтобы подключиться"
                    : "игр не найдено. Хост нажал «Создать игру в сети»? Вы в одной сети? Брандмауэр хоста разрешает игру?";
        }

        public static string ModeName(GameMode m) => m switch
        {
            GameMode.Deathmatch => "каждый за себя",
            GameMode.KingOfHill => "захват точки",
            _ => "выживание",
        };

        /// <summary>Крупная надпись по центру на пару секунд: начало и конец волны.</summary>
        public void Banner(string text, Color color)
        {
            m_Banner.text = text;
            m_Banner.color = color;
            m_BannerUntil = Time.unscaledTime + 2.2f;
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
            m_Board = Label(root, "", 32, Palette.Text, TextAnchor.UpperRight, bold: true);
            Place(m_Board.rectTransform, new Vector2(1f, 1f), new Vector2(-40f, -120f), new Vector2(600f, 220f), new Vector2(1f, 1f));
            Glow(m_Board, Color.black);
            m_HostInfo = Label(root, "", 26, Palette.Dim, TextAnchor.LowerLeft);
            Place(m_HostInfo.rectTransform, new Vector2(0f, 0f), new Vector2(40f, 30f), new Vector2(1100f, 40f), new Vector2(0f, 0f));
            m_Banner = Label(root, "", 96, Palette.Pink, TextAnchor.MiddleCenter, bold: true);
            Place(m_Banner.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 220f), new Vector2(1600f, 130f));
            Glow(m_Banner, Color.black);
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
            Place(col, new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(560f, 370f));
            var layout = col.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 18f;
            layout.childForceExpandHeight = false;
            layout.childControlHeight = true;
            layout.childControlWidth = true;
            MakeButton(col, "ПРОДОЛЖИТЬ", () => ResumeClicked?.Invoke());
            m_RestartButton = MakeButton(col, "ЗАНОВО", () => RestartClicked?.Invoke());
            MakeButton(col, "НАСТРОЙКИ", () => ShowSettings(true));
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
            m_Browser.SetActive(false);
            m_Settings.SetActive(false);
            m_Nick.text = Settings.Nick;
            m_Status.text = status;
            int best = PlayerPrefs.GetInt("best_wave", 0);
            m_Best.text = best > 0 ? $"Рекорд выживания: волна {best}" : "";
        }

        public void SetStatus(string status) => m_Status.text = status;

        public void ShowGame()
        {
            m_Menu.SetActive(false);
            m_Browser.SetActive(false);
            m_Hud.SetActive(true);
            m_Pause.SetActive(false);
        }

        public void ShowPause(bool on, bool canRestart)
        {
            m_Pause.SetActive(on);
            m_RestartButton.gameObject.SetActive(canRestart);
        }

        public bool MenuVisible => m_Menu.activeSelf || m_Browser.activeSelf;
        public bool SettingsVisible => m_Settings.activeSelf;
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

            bool inGame = !m_Menu.activeSelf && !m_Pause.activeSelf && !m_Settings.activeSelf;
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
            UpdateNames();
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

            bool pvp = match.IsPvp;
            float now = match.Now;
            var net = NetworkManager.Singleton;

            if (pvp)
            {
                float left = Mathf.Max(0f, MatchDirector.TimeLimit - match.Elapsed);
                if (match.IsKoth)
                {
                    m_Enemies.text = $"ЗАХВАТ ТОЧКИ   ДО {MatchDirector.PointLimit} ОЧКОВ";
                    int owner = match.ZoneOwner.Value;
                    string zone = owner == 0 ? "точка свободна" : owner == -1 ? "точка спорная"
                        : net != null && owner == (int)net.LocalClientId + 1 ? "точку держишь ты"
                        : "точку держит " + MatchDirector.PlayerName((ulong)(owner - 1));
                    m_Time.text = $"{zone}   ·   переедет через {Mathf.CeilToInt(Mathf.Max(0f, match.ZoneMoveAt.Value - now))} с   ·   осталось {FormatTime(left)}";
                }
                else
                {
                    m_Enemies.text = $"ДО {MatchDirector.KillLimit} УБИЙСТВ";
                    m_Time.text = $"осталось {FormatTime(left)}";
                }
                m_Score.text = "";
                m_Combo.text = "";
                m_ComboFill.parent.gameObject.SetActive(false);
                m_Board.text = Scoreboard(net != null ? net.LocalClientId : 0, match.IsKoth);
            }
            else
            {
                m_Enemies.text = match.NextWaveAt.Value >= 0f
                    ? $"ВОЛНА {match.Wave.Value + 1} ЧЕРЕЗ {Mathf.CeilToInt(Mathf.Max(0f, match.NextWaveAt.Value - now))}"
                    : $"ВОЛНА {match.Wave.Value}   ВРАГИ {match.EnemiesLeft.Value}";
                m_Time.text = FormatTime(match.Elapsed);
                m_Score.text = match.Score.Value.ToString();
                m_Combo.text = match.Combo.Value > 1 ? $"КОМБО x{match.Combo.Value}" : "";
                m_ComboFill.anchorMax = new Vector2(match.ComboLeft01, 1f);
                m_ComboFill.parent.gameObject.SetActive(match.Combo.Value > 0);
                m_Board.text = "";
            }
            m_Players.text = GameApp.IsSingleplayer ? "" : $"игроков в сессии: {CountPlayers()}";
            // Хост видит свой адрес: его можно продиктовать, если поиск в сети не сработает.
            m_HostInfo.text = net != null && net.IsServer && !GameApp.IsSingleplayer
                ? "адрес этой игры: " + string.Join("  или  ", LanDiscovery.LocalAddresses().GetRange(0, Mathf.Min(2, LanDiscovery.LocalAddresses().Count)))
                : "";
            float bannerLeft = m_BannerUntil - Time.unscaledTime;
            m_Banner.gameObject.SetActive(bannerLeft > 0f);
            if (bannerLeft > 0f)
                m_Banner.rectTransform.localScale = Vector3.one * (1f + Mathf.Max(0f, bannerLeft - 1.9f) * 1.5f);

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

                if (!f.IsDead || match.State.Value != MatchState.Playing)
                    m_DeadNote.text = "";
                else if (pvp)
                    m_DeadNote.text = $"ВОЗРОЖДЕНИЕ ЧЕРЕЗ {Mathf.CeilToInt(Mathf.Max(0f, f.RespawnAt.Value - now))}";
                else
                    m_DeadNote.text = "ТЫ ПОГИБ.  ВЕРНЁШЬСЯ СО СЛЕДУЮЩЕЙ ВОЛНОЙ";
            }

            if (m_End.activeSelf)
            {
                bool host = net != null && net.IsServer;
                int kills = me != null ? me.Fighter.Kills.Value : 0;
                if (pvp)
                {
                    bool iWon = net != null && match.Winner.Value == (int)net.LocalClientId + 1;
                    m_EndTitle.text = iWon ? "ТЫ ПОБЕДИЛ" : $"ПОБЕДИЛ {MatchDirector.PlayerName((ulong)Mathf.Max(0, match.Winner.Value - 1)).ToUpperInvariant()}";
                    m_EndTitle.color = iWon ? Palette.Cyan : Palette.Pink;
                    m_EndStats.text = Scoreboard(net != null ? net.LocalClientId : 0, match.IsKoth).Replace("\n", "      ");
                }
                else
                {
                    m_EndTitle.text = CountPlayers() > 1 ? "ВСЕ ПОГИБЛИ" : "ТЫ ПОГИБ";
                    m_EndTitle.color = Palette.Pink;
                    m_EndStats.text = $"волн пройдено  {Mathf.Max(0, match.Wave.Value - 1)}     очки  {match.Score.Value}\n" +
                                      $"время  {FormatTime(match.Elapsed)}     твоих убийств  {kills}";
                }
                m_EndHelp.text = host ? "R  заново      Esc  меню" : "R  попросить перезапуск      Esc  меню";
            }
        }

        /// <summary>Таблица счёта: игроки по убийствам или по очкам точки, свой отмечен.</summary>
        static string Scoreboard(ulong me, bool points)
        {
            var players = new List<Fighter>();
            foreach (var f in Fighter.All)
                if (f.Team == Team.Players) players.Add(f);
            int Score(Fighter f) => points ? f.Points.Value : f.Kills.Value;
            players.Sort((a, b) => Score(b).CompareTo(Score(a)));
            var sb = new System.Text.StringBuilder();
            foreach (var f in players)
                sb.Append($"{f.DisplayName}{(f.OwnerClientId == me ? " (ты)" : "")}   {Score(f)}\n");
            return sb.ToString().TrimEnd();
        }

        /// <summary>
        /// Над каждым игроком стрелка цветом его ника, в сетевой игре над стрелкой сам ник.
        /// По стрелке своего персонажа легко найти в толпе одинаковых существ.
        /// </summary>
        void UpdateNames()
        {
            var cam = Camera.main;
            bool hud = m_Hud.activeSelf && cam != null;
            bool nicks = hud && !GameApp.IsSingleplayer;
            foreach (var f in Fighter.All)
            {
                if (f.Team != Team.Players)
                    continue;
                if (!m_Names.TryGetValue(f, out var tag))
                {
                    tag = new NameTag
                    {
                        Label = Label(m_PopupLayer, "", 24, Color.white, TextAnchor.MiddleCenter, bold: true),
                        Arrow = MakeImage(m_PopupLayer, "Arrow", Color.white),
                    };
                    tag.Label.rectTransform.anchorMin = tag.Label.rectTransform.anchorMax = Vector2.zero;
                    tag.Label.rectTransform.sizeDelta = new Vector2(300f, 36f);
                    Glow(tag.Label, Color.black);
                    tag.Arrow.sprite = ArrowSprite();
                    tag.Arrow.raycastTarget = false;
                    tag.Arrow.rectTransform.anchorMin = tag.Arrow.rectTransform.anchorMax = Vector2.zero;
                    tag.Arrow.rectTransform.sizeDelta = new Vector2(28f, 20f);
                    tag.Arrow.gameObject.AddComponent<Outline>().effectColor = Color.black;
                    m_Names[f] = tag;
                }
                bool alive = hud && !f.IsDead;
                tag.Arrow.gameObject.SetActive(alive);
                tag.Label.gameObject.SetActive(alive && nicks);
                if (!alive)
                    continue;
                Color c = Palette.Nick(f.NickColor.Value);
                // Стрелка покачивается вверх-вниз: заметна, но не мешает смотреть на бой.
                float bob = Mathf.Sin(Time.unscaledTime * 5f + f.OwnerClientId) * 0.06f;
                Vector2 arrowPos = ToCanvas(cam, f.Position + Vector2.up * (2.15f + bob));
                tag.Arrow.rectTransform.anchoredPosition = arrowPos;
                tag.Arrow.color = c;
                tag.Label.text = f.DisplayName;
                tag.Label.color = c;
                tag.Label.rectTransform.anchoredPosition = arrowPos + new Vector2(0f, 30f);
            }
            // Ушедшие игроки: их подписи убираем.
            var gone = new List<Fighter>();
            foreach (var kv in m_Names)
                if (kv.Key == null || !kv.Key.IsSpawned)
                    gone.Add(kv.Key);
            foreach (var f in gone)
            {
                if (m_Names[f].Label != null) Destroy(m_Names[f].Label.gameObject);
                if (m_Names[f].Arrow != null) Destroy(m_Names[f].Arrow.gameObject);
                m_Names.Remove(f);
            }
        }

        class NameTag
        {
            public Text Label;
            public Image Arrow;
        }

        Vector2 ToCanvas(Camera cam, Vector2 world)
        {
            Vector2 sp = cam.WorldToScreenPoint(world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(m_Root, sp, null, out var local);
            return local + m_Root.rect.size * 0.5f;
        }

        static Sprite s_Arrow;

        /// <summary>Треугольник остриём вниз, 7x5 пикселей: стрелка в пиксельном стиле.</summary>
        static Sprite ArrowSprite()
        {
            if (s_Arrow != null)
                return s_Arrow;
            var tex = new Texture2D(7, 5, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < 5; y++)
                for (int x = 0; x < 7; x++)
                    tex.SetPixel(x, y, Mathf.Abs(x - 3) <= y - 1 || (y == 0 && x == 3) ? Color.white : Color.clear);
            tex.Apply();
            return s_Arrow = Sprite.Create(tex, new Rect(0, 0, 7, 5), new Vector2(0.5f, 0.5f), 16f);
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

        Button MakeButton(Transform parent, string text, Action onClick, int fontSize = 38)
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
            bool back = text == "В ГЛАВНОЕ МЕНЮ" || text == "ВЫХОД" || text == "НАЗАД";
            b.onClick.AddListener(() => { Sfx.Play(back ? "ui_back" : "ui_click", 0.6f, 0f); onClick(); });
            // Звук наведения: меню отзывается, ещё до нажатия.
            var trigger = img.gameObject.AddComponent<EventTrigger>();
            var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => Sfx.Play("ui_hover", 0.35f, 0f));
            trigger.triggers.Add(enter);
            var label = Label(img.transform, text, fontSize, Palette.Text, TextAnchor.MiddleCenter, bold: true);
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

        static RectTransform Row(Transform parent, float height)
        {
            var row = Panel(parent, "Row", Color.clear);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 12f;
            h.childControlWidth = true;
            h.childControlHeight = true;
            return row;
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
