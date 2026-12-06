using System;
using System.Collections;
using System.Globalization;
using System.IO;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StickmanGame
{
    /// <summary>
    /// Точка входа: меню и запуск сети. Одиночная игра это хост, слушающий только 127.0.0.1:
    /// код боя один и тот же, просто подключиться больше некому.
    ///
    /// Ключи для автоматических прогонов (без них открывается меню):
    ///   -single | -host | -join 127.0.0.1    сразу запустить режим
    ///   -findjoin                            найти игру в локальной сети и подключиться к первой
    ///   -mode survival | pvp | koth          режим для -host (одиночная игра всегда выживание)
    ///   -nick Имя -color 3                   ник и цвет ника (номер из палитры)
    ///   -port 7777                           порт UDP
    ///   -autopilot                           играет ИИ (проверка и запись видео)
    ///   -capture папка -fps 30 [-realtime]   сохранять каждый кадр в PNG
    ///   -quitafter 90                        выйти через N секунд или через 4 с после конца раунда
    ///   -rounds 2                            сыграть N раундов подряд (хост перезапускает уровень сам)
    /// </summary>
    [RequireComponent(typeof(NetworkManager))]
    public class GameApp : MonoBehaviour
    {
        public GameObject MatchPrefab;
        public GameObject EnemyPrefab;
        public GameObject PickupPrefab;
        public GameObject BarrelPrefab;
        public GameObject CratePrefab;
        public int MaxPlayers = 4;

        public static GameApp Instance { get; private set; }
        public static bool IsSingleplayer { get; private set; }
        /// <summary>Режим, который хост выбрал в меню. Сервер записывает его в MatchDirector.Mode.</summary>
        public static GameMode HostMode = GameMode.Survival;
        public static bool InputBlocked => Instance == null || Instance.m_Ui == null || Instance.m_Ui.MenuVisible || Instance.m_Ui.PauseVisible || Instance.m_Ui.SettingsVisible;

        NetworkManager m_Net;
        UnityTransport m_Transport;
        GameUi m_Ui;
        ushort m_Port = 7777;
        float m_QuitAfter = -1f, m_EndedAt = -1f;
        string m_CaptureDir;
        int m_CaptureFrame;
        int m_RoundsLeft = 1;
        readonly LanDiscovery m_Lan = new LanDiscovery();
        float m_NextInfo;
        bool m_FindJoin;

        void Awake()
        {
            Instance = this;
            m_Net = GetComponent<NetworkManager>();
            m_Transport = GetComponent<UnityTransport>();
            Application.targetFrameRate = 120; // до чтения настроек; Settings.ApplyScreen поправит
            Application.runInBackground = true;

            foreach (var prefab in new[] { MatchPrefab, EnemyPrefab, PickupPrefab, BarrelPrefab, CratePrefab })
                if (prefab != null && !Registered(prefab))
                    m_Net.AddNetworkPrefab(prefab);

            m_Net.NetworkConfig.ConnectionApproval = true;
            m_Net.ConnectionApprovalCallback = Approve;
            m_Net.OnServerStarted += OnServerStarted;
            m_Net.OnClientConnectedCallback += OnClientConnected;
            m_Net.OnClientDisconnectCallback += OnClientDisconnected;
            m_Net.OnTransportFailure += () => BackToMenu("сбой сетевого транспорта");

            m_Ui = new GameObject("GameUi").AddComponent<GameUi>();
            m_Ui.SingleClicked += StartSingle;
            m_Ui.HostClicked += StartHostGame;
            m_Ui.JoinClicked += Join;
            m_Ui.QuitClicked += Application.Quit;
            m_Ui.ResumeClicked += () => SetPause(false);
            m_Ui.RestartClicked += () => { SetPause(false); Restart(); };
            m_Ui.MenuClicked += () => BackToMenu("");
            m_Ui.FindClicked += FindGames;
            m_Ui.FoundClicked += g => Join($"{g.Address}:{g.Port}");
            m_Ui.ModeSelected += m => HostMode = m;
            m_Ui.SettingsBack += Settings.Save;
        }

        void OnDestroy() => m_Lan.Dispose();

        bool Registered(GameObject prefab)
        {
            foreach (var list in m_Net.NetworkConfig.Prefabs.NetworkPrefabsLists)
            {
                if (list == null) continue;
                foreach (var entry in list.PrefabList)
                    if (entry.Prefab == prefab) return true;
            }
            return false;
        }

        void Start()
        {
            Sfx.Music("music_menu");
            m_Port = (ushort)ArgInt("-port", 7777);
            m_QuitAfter = ArgInt("-quitafter", -1);
            m_RoundsLeft = ArgInt("-rounds", 1);
            PlayerBrain.Autopilot = HasArg("-autopilot");
            m_CaptureDir = Arg("-capture");
            if (!string.IsNullOrEmpty(m_CaptureDir))
            {
                Directory.CreateDirectory(m_CaptureDir);
                // Фиксированный шаг времени на кадр: видео идёт ровно, даже если запись тормозит.
                // -realtime: запись в реальном времени (сетевые режимы, где второй игрок живёт
                // в своём процессе); иначе фиксированный шаг времени на кадр.
                if (HasArg("-realtime"))
                {
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = ArgInt("-fps", 30);
                }
                else
                    Time.captureFramerate = ArgInt("-fps", 30);
                StartCoroutine(Capture());
            }

            HostMode = Arg("-mode") switch
            {
                "pvp" => GameMode.Deathmatch,
                "koth" => GameMode.KingOfHill,
                _ => GameMode.Survival,
            };
            if (Arg("-nick") != null)
                Settings.Nick = Arg("-nick");
            if (Arg("-color") != null)
                Settings.NickColor = ArgInt("-color", 0);
            Settings.Apply();
            Settings.ApplyScreen();
            Log($"профиль: ник «{Settings.Nick}», цвет ника {Settings.NickColor}");
            m_Ui.SetMode(HostMode);
            m_FindJoin = HasArg("-findjoin");
            if (m_FindJoin) FindGames();

            if (HasArg("-single")) StartSingle();
            else if (HasArg("-host")) StartHostGame();
            else if (Arg("-join") != null) Join(Arg("-join"));
        }

        // ---------------- режимы ----------------

        void StartSingle()
        {
            IsSingleplayer = true;
            // Одному играть в «каждый сам за себя» не с кем: одиночная игра всегда выживание.
            HostMode = GameMode.Survival;
            m_Transport.SetConnectionData("127.0.0.1", m_Port, "127.0.0.1");
            if (!m_Net.StartHost())
            {
                BackToMenu($"не удалось запустить игру: порт {m_Port} занят");
                return;
            }
            Log("одиночная игра запущена");
            m_Ui.ShowGame();
        }

        void StartHostGame()
        {
            IsSingleplayer = false;
            m_Transport.SetConnectionData("127.0.0.1", m_Port, "0.0.0.0");
            if (!m_Net.StartHost())
            {
                BackToMenu($"не удалось создать сервер: порт {m_Port} занят");
                return;
            }
            Log($"сервер создан, режим {HostMode}, порт {m_Port}/udp, ждём игроков (до {MaxPlayers})");
            Log("адреса в локальной сети: " + string.Join(", ", LanDiscovery.LocalAddresses()));
            m_Lan.StartAdvertising(LanInfo());
            m_Ui.ShowGame();
        }

        void Join(string address)
        {
            IsSingleplayer = false;
            address = (address ?? "").Trim();
            ushort port = m_Port;
            int colon = address.LastIndexOf(':');
            if (colon > 0 && ushort.TryParse(address.Substring(colon + 1), out var p))
            {
                port = p;
                address = address.Substring(0, colon);
            }
            if (address.Length == 0)
            {
                m_Ui.SetStatus("введите адрес сервера");
                return;
            }
            m_Transport.SetConnectionData(address, port);
            if (!m_Net.StartClient())
            {
                m_Ui.SetStatus("не удалось начать подключение");
                return;
            }
            Log($"подключение к {address}:{port}");
            m_Ui.SetStatus($"подключение к {address}:{port} ...");
            StartCoroutine(JoinTimeout());
        }

        IEnumerator JoinTimeout()
        {
            float until = Time.unscaledTime + 10f;
            while (Time.unscaledTime < until && m_Net.IsListening && !m_Net.IsConnectedClient)
                yield return null;
            if (m_Net.IsListening && !m_Net.IsConnectedClient)
                BackToMenu("сервер не ответил за 10 секунд");
        }

        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            int count = m_Net.ConnectedClientsIds.Count;
            bool self = request.ClientNetworkId == NetworkManager.ServerClientId;
            if (!self && (IsSingleplayer || count >= MaxPlayers))
            {
                response.Approved = false;
                response.Reason = IsSingleplayer ? "это одиночная игра" : "сервер заполнен";
                return;
            }
            response.Approved = true;
            response.CreatePlayerObject = true;
            response.Position = Layout.PlayerSpawn(count);
        }

        void OnServerStarted()
        {
            var match = Instantiate(MatchPrefab);
            match.GetComponent<NetworkObject>().Spawn(true);
        }

        void OnClientConnected(ulong id)
        {
            if (id == m_Net.LocalClientId && !m_Net.IsServer)
            {
                Log("подключено к серверу");
                m_Ui.ShowGame();
            }
            else if (m_Net.IsServer)
                Log($"игрок {id} подключился, всего {m_Net.ConnectedClientsIds.Count}");
        }

        void OnClientDisconnected(ulong id)
        {
            if (m_Net.IsServer)
            {
                if (id != NetworkManager.ServerClientId)
                    Log($"игрок {id} отключился");
                return;
            }
            string reason = string.IsNullOrEmpty(m_Net.DisconnectReason) ? "соединение с сервером потеряно" : m_Net.DisconnectReason;
            BackToMenu(reason);
        }

        /// <summary>Строка, которую хост отдаёт на запрос поиска: имя|режим|игроков|мест|порт.</summary>
        string LanInfo()
        {
            int players = m_Net.IsListening ? m_Net.ConnectedClientsIds.Count : 1;
            string name = Environment.MachineName.Replace("|", " ");
            return $"{name}|{(int)HostMode}|{players}|{MaxPlayers}|{m_Port}";
        }

        void FindGames()
        {
            m_Ui.ShowBrowser();
            m_Lan.Search();
            Log("поиск игр в локальной сети");
        }

        void Restart()
        {
            MatchDirector.Instance?.RequestRestartRpc();
        }

        void BackToMenu(string status)
        {
            m_Lan.StopAdvertising();
            if (m_Net.IsListening)
                m_Net.Shutdown();
            Time.timeScale = 1f;
            IsSingleplayer = false;
            if (!string.IsNullOrEmpty(status))
                Log("в меню: " + status);
            m_Ui.ShowMenu(status);
            Sfx.Music("music_menu");
        }

        void SetPause(bool on)
        {
            if (on != m_Ui.PauseVisible)
                Sfx.Play(on ? "pause_in" : "pause_out", 0.7f, 0f);
            m_Ui.ShowPause(on, m_Net.IsServer);
            // Настоящая пауза только в одиночной игре: в сетевой время у всех общее.
            Time.timeScale = on && IsSingleplayer ? 0f : 1f;
        }

        void Update()
        {
            // Число игроков в ответе на поиск обновляем раз в секунду: ответы шлёт фоновый поток.
            if (m_Net.IsServer && !IsSingleplayer && Time.unscaledTime >= m_NextInfo)
            {
                m_NextInfo = Time.unscaledTime + 1f;
                m_Lan.UpdateInfo(LanInfo());
            }
            while (m_Lan.Drain(out var game))
            {
                Log($"найдена игра {game.Name} ({game.Address}:{game.Port}), режим {game.Mode}, игроков {game.Players}/{game.Max}");
                m_Ui.AddFound(game);
                if (m_FindJoin && !m_Net.IsListening)
                {
                    m_FindJoin = false;
                    Join($"{game.Address}:{game.Port}");
                }
            }
            m_Ui.SetSearching(m_Lan.Searching);
            // -findjoin: хост мог ещё не запуститься, ищем снова, пока не найдём.
            if (m_FindJoin && !m_Lan.Searching && !m_Net.IsListening)
                m_Lan.Search();

            var kb = Keyboard.current;
            bool inGame = m_Net.IsListening && !m_Ui.MenuVisible;
            if (kb != null && inGame)
            {
                if (kb.escapeKey.wasPressedThisFrame && m_Ui.SettingsVisible)
                    m_Ui.ShowSettings(false);
                else if (kb.escapeKey.wasPressedThisFrame)
                {
                    var match = MatchDirector.Instance;
                    if (match != null && match.State.Value != MatchState.Playing && !m_Ui.PauseVisible)
                        BackToMenu("");
                    else
                        SetPause(!m_Ui.PauseVisible);
                }
                if (kb.rKey.wasPressedThisFrame && !m_Ui.PauseVisible)
                    Restart();
            }

            // Автоматический прогон: выходим после конца раунда или по таймеру.
            var m = MatchDirector.Instance;
            // Время конца берём игровое: при записи кадров оно идёт ровно 1/fps за кадр,
            // и в видео остаётся 4 секунды итогового экрана.
            if (m != null && m.State.Value != MatchState.Playing && m_EndedAt < 0f)
                m_EndedAt = Time.time;
            bool timeout = Time.realtimeSinceStartup > m_QuitAfter;
            bool ended = m_EndedAt >= 0f && Time.time - m_EndedAt > 4f;
            if (ended && m_RoundsLeft > 1 && m_Net.IsServer)
            {
                // -rounds N: после итогового экрана хост сам начинает уровень заново.
                m_RoundsLeft--;
                m_EndedAt = -1f;
                Log($"следующий раунд, осталось раундов {m_RoundsLeft}");
                m.StartRound();
                return;
            }
            if (m_QuitAfter > 0f && (timeout || ended))
            {
                string mine = PlayerBrain.Local != null ? $", убийств у меня {PlayerBrain.Local.Fighter.Kills.Value}" : "";
                Log(m == null ? "автоматический выход, матча нет"
                    : $"автоматический выход, итог: {m.State.Value}, режим {m.Mode.Value}, волна {m.Wave.Value}, очки {m.Score.Value}{mine}");
                m_QuitAfter = -1f;
                if (m_Net.IsListening)
                    m_Net.Shutdown();
                Application.Quit();
            }
        }

        IEnumerator Capture()
        {
            var wait = new WaitForEndOfFrame();
            while (true)
            {
                yield return wait;
                if (m_Ui.MenuVisible)
                    continue;
                ScreenCapture.CaptureScreenshot(Path.Combine(m_CaptureDir, $"frame_{m_CaptureFrame++:00000}.png"));
            }
        }

        public static void Log(string message)
        {
            Debug.Log($"[Game {DateTime.Now:HH:mm:ss}] {message}");
        }

        static bool HasArg(string name) => Array.Exists(Environment.GetCommandLineArgs(),
            a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

        static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        static int ArgInt(string name, int fallback) =>
            int.TryParse(Arg(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;
    }
}
