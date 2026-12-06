using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace StickmanGame
{
    /// <summary>
    /// Поиск игр в локальной сети без интернета, Steam и серверов-посредников.
    /// Хост слушает UDP-порт <see cref="Port"/>; клиент шлёт широковещательный запрос во все свои
    /// сети (Wi-Fi, хот-спот, Ethernet) и собирает ответы. Дальше обычное прямое подключение
    /// к адресу ответившего по UDP 7777.
    ///
    /// Широковещательный запрос шлётся не только на 255.255.255.255, но и на адрес широковещания
    /// каждой сети (например, 192.168.137.255 для хот-спота Windows): на ноутбуке с несколькими
    /// адаптерами общий адрес уходит только в одну сеть, и игру на хот-споте не нашли бы.
    /// </summary>
    public class LanDiscovery : IDisposable
    {
        public const int Port = 47777;
        const string Ask = "STICKMAN?1";
        const string Answer = "STICKMAN!1";

        public struct Game
        {
            public string Address;
            public ushort Port;
            public string Name;
            public GameMode Mode;
            public int Players, Max;
        }

        UdpClient m_Listener;
        Thread m_ListenThread;
        volatile string m_Info = "";
        volatile bool m_Running;

        // ---------------- хост ----------------

        /// <summary>Хост начинает отвечать на запросы. info: имя|режим|игроков|мест|порт, обновляется через UpdateInfo.</summary>
        public bool StartAdvertising(string info)
        {
            StopAdvertising();
            m_Info = info;
            try
            {
                m_Listener = new UdpClient();
                m_Listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                m_Listener.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
            }
            catch (Exception e)
            {
                GameApp.Log($"поиск в сети недоступен: порт {Port} занят ({e.Message})");
                m_Listener = null;
                return false;
            }
            m_Running = true;
            m_ListenThread = new Thread(Listen) { IsBackground = true, Name = "LanDiscovery" };
            m_ListenThread.Start();
            GameApp.Log($"игра видна в локальной сети, порт поиска {Port}/udp");
            return true;
        }

        public void UpdateInfo(string info) => m_Info = info;

        void Listen()
        {
            var ask = Encoding.UTF8.GetBytes(Ask);
            while (m_Running)
            {
                try
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = m_Listener.Receive(ref from);
                    if (data.Length != ask.Length || Encoding.UTF8.GetString(data) != Ask)
                        continue;
                    byte[] reply = Encoding.UTF8.GetBytes(Answer + "|" + m_Info);
                    m_Listener.Send(reply, reply.Length, from);
                }
                catch (SocketException) { if (!m_Running) break; }
                catch (ObjectDisposedException) { break; }
            }
        }

        public void StopAdvertising()
        {
            m_Running = false;
            try { m_Listener?.Close(); } catch { }
            m_Listener = null;
            m_ListenThread = null;
        }

        // ---------------- клиент ----------------

        readonly ConcurrentQueue<Game> m_Found = new ConcurrentQueue<Game>();
        public volatile bool Searching;

        /// <summary>Разослать запрос и ждать ответов timeout секунд. Результаты забирать через Drain.</summary>
        public void Search(float timeout = 1.5f)
        {
            if (Searching)
                return;
            Searching = true;
            var thread = new Thread(() =>
            {
                try { SearchBlocking(timeout); }
                catch (Exception e) { Debug.LogWarning("[Lan] " + e.Message); }
                finally { Searching = false; }
            }) { IsBackground = true, Name = "LanSearch" };
            thread.Start();
        }

        void SearchBlocking(float timeout)
        {
            using var udp = new UdpClient(0) { EnableBroadcast = true };
            byte[] ask = Encoding.UTF8.GetBytes(Ask);
            foreach (var target in BroadcastAddresses())
            {
                try { udp.Send(ask, ask.Length, new IPEndPoint(target, Port)); }
                catch (SocketException) { }
            }
            var seen = new HashSet<string>();
            DateTime until = DateTime.UtcNow.AddSeconds(timeout);
            while (DateTime.UtcNow < until)
            {
                int left = (int)(until - DateTime.UtcNow).TotalMilliseconds;
                if (left <= 0)
                    break;
                udp.Client.ReceiveTimeout = left;
                try
                {
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    string text = Encoding.UTF8.GetString(udp.Receive(ref from));
                    string[] parts = text.Split('|');
                    if (parts.Length < 6 || parts[0] != Answer)
                        continue;
                    string address = from.Address.ToString();
                    // Запрос уходит во все сети, и хост с несколькими адаптерами отвечает по каждой.
                    // Оставляем первый ответ: он пришёл самым коротким путём, по нему и подключаемся.
                    if (!seen.Add(parts[1] + "|" + parts[5]))
                        continue;
                    m_Found.Enqueue(new Game
                    {
                        Address = address,
                        Name = parts[1],
                        Mode = byte.TryParse(parts[2], out byte mode) && mode <= 2 ? (GameMode)mode : GameMode.Survival,
                        Players = int.TryParse(parts[3], out int p) ? p : 0,
                        Max = int.TryParse(parts[4], out int m) ? m : 4,
                        Port = ushort.TryParse(parts[5], out ushort port) ? port : (ushort)7777,
                    });
                }
                catch (SocketException) { break; }
            }
        }

        public bool Drain(out Game game) => m_Found.TryDequeue(out game);

        static List<IPAddress> BroadcastAddresses()
        {
            var list = new List<IPAddress> { IPAddress.Broadcast };
            foreach (var (ip, mask) in LocalNetworks())
            {
                byte[] a = ip.GetAddressBytes(), m = mask.GetAddressBytes();
                var b = new byte[4];
                for (int i = 0; i < 4; i++)
                    b[i] = (byte)(a[i] | ~m[i]);
                list.Add(new IPAddress(b));
            }
            list.Add(IPAddress.Loopback); // игра на этом же компьютере
            return list;
        }

        static IEnumerable<(IPAddress ip, IPAddress mask)> LocalNetworks()
        {
            NetworkInterface[] nics;
            try { nics = NetworkInterface.GetAllNetworkInterfaces(); }
            catch { yield break; }
            foreach (var nic in nics)
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    continue;
                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && ua.IPv4Mask != null)
                        yield return (ua.Address, ua.IPv4Mask);
            }
        }

        /// <summary>Свои адреса в локальных сетях: хост показывает их на экране для ручного подключения.</summary>
        public static List<string> LocalAddresses()
        {
            var list = new List<string>();
            foreach (var (ip, _) in LocalNetworks())
            {
                string s = ip.ToString();
                if (!s.StartsWith("169.254.") && !list.Contains(s))
                    list.Add(s);
            }
            // Адрес хот-спота Windows первым: при показе на паре чаще всего нужен он.
            list.Sort((x, y) => (y.StartsWith("192.168.137.") ? 1 : 0) - (x.StartsWith("192.168.137.") ? 1 : 0));
            return list;
        }

        public void Dispose() => StopAdvertising();
    }
}
