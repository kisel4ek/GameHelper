using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace GameHelper
{
    /// <summary>Открытое TCP-соединение процесса: адрес удалённой стороны.</summary>
    internal sealed class NetPeer
    {
        public string Address = "";
        public int Port;
        public int Pid;

        public override string ToString()
        {
            return Address + ":" + Port;
        }
    }

    /// <summary>
    /// Реальные сетевые измерения без внедрения в игру: ищем сервер, к которому
    /// подключён процесс игры, и меряем RTT сначала ICMP, затем TCP-рукопожатием.
    /// </summary>
    internal static class NetProbe
    {
        private const int AF_INET = 2;
        private const int TCP_TABLE_OWNER_PID_ALL = 5;
        private const int MIB_TCP_STATE_ESTAB = 5;
        private const int RowSize = 24;

        [DllImport("iphlpapi.dll", SetLastError = true)]
        private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

        public static int ForegroundPid()
        {
            IntPtr h = GetForegroundWindow();
            if (h == IntPtr.Zero) return 0;
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            return (int)pid;
        }

        /// <summary>Все установленные TCP-соединения IPv4 с номерами процессов.</summary>
        public static List<NetPeer> Established()
        {
            List<NetPeer> peers = new List<NetPeer>();
            int size = 0;
            GetExtendedTcpTable(IntPtr.Zero, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0);
            if (size <= 0) return peers;
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedTcpTable(buffer, ref size, false, AF_INET, TCP_TABLE_OWNER_PID_ALL, 0) != 0) return peers;
                int count = Marshal.ReadInt32(buffer);
                long first = (long)buffer + 4;
                for (int i = 0; i < count; i++)
                {
                    IntPtr row = (IntPtr)(first + i * RowSize);
                    if ((uint)Marshal.ReadInt32(row, 0) != MIB_TCP_STATE_ESTAB) continue;
                    uint remoteAddr = (uint)Marshal.ReadInt32(row, 12);
                    uint remotePort = (uint)Marshal.ReadInt32(row, 16);
                    int pid = Marshal.ReadInt32(row, 20);
                    NetPeer peer = new NetPeer();
                    peer.Address = new IPAddress(new byte[]
                    {
                        (byte)(remoteAddr & 0xFF),
                        (byte)((remoteAddr >> 8) & 0xFF),
                        (byte)((remoteAddr >> 16) & 0xFF),
                        (byte)((remoteAddr >> 24) & 0xFF)
                    }).ToString();
                    peer.Port = (int)(((remotePort & 0xFF) << 8) | ((remotePort >> 8) & 0xFF));
                    peer.Pid = pid;
                    peers.Add(peer);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
            return peers;
        }

        /// <summary>Сервер игры: самый «общительный» внешний адрес процесса игры.</summary>
        public static NetPeer FindGamePeer(int preferredPid)
        {
            int pid = preferredPid;
            if (pid <= 0) pid = ForegroundPid();
            if (pid <= 0) return null;

            List<NetPeer> list = Established();
            Dictionary<string, NetPeer> best = new Dictionary<string, NetPeer>();
            Dictionary<string, int> score = new Dictionary<string, int>();
            foreach (NetPeer peer in list)
            {
                if (peer.Pid != pid) continue;
                if (IsLoopback(peer.Address)) continue;
                NetPeer stored;
                if (!best.TryGetValue(peer.Address, out stored))
                {
                    stored = peer;
                    best[peer.Address] = stored;
                    score[peer.Address] = 0;
                }
                score[peer.Address] = score[peer.Address] + (IsPrivate(peer.Address) ? 1 : 3);
            }

            NetPeer winner = null;
            int top = -1;
            foreach (KeyValuePair<string, NetPeer> pair in best)
            {
                int value = score[pair.Key];
                if (value > top)
                {
                    top = value;
                    winner = pair.Value;
                }
            }
            return winner;
        }

        private static bool IsLoopback(string address)
        {
            return address.StartsWith("127.") || address == "0.0.0.0";
        }

        private static bool IsPrivate(string address)
        {
            if (address.StartsWith("10.")) return true;
            if (address.StartsWith("192.168.")) return true;
            if (address.StartsWith("169.254.")) return true;
            if (address.StartsWith("172."))
            {
                string[] parts = address.Split('.');
                if (parts.Length == 4)
                {
                    int second = 0;
                    if (int.TryParse(parts[1], out second) && second >= 16 && second <= 31) return true;
                }
            }
            return false;
        }

        /// <summary>ICMP-пинг. -1, если узел не ответил.</summary>
        public static int Icmp(string host, int timeoutMs)
        {
            if (string.IsNullOrEmpty(host)) return -1;
            try
            {
                using (Ping ping = new Ping())
                {
                    PingReply reply = ping.Send(host, timeoutMs);
                    if (reply != null && reply.Status == IPStatus.Success) return (int)reply.RoundtripTime;
                }
            }
            catch
            {
            }
            return -1;
        }

        /// <summary>RTT по времени установки TCP-соединения, когда ICMP закрыт.</summary>
        public static int Tcp(string host, int port, int timeoutMs)
        {
            IPAddress address;
            if (!IPAddress.TryParse(host, out address))
            {
                try
                {
                    IPAddress[] all = Dns.GetHostAddresses(host);
                    foreach (IPAddress candidate in all)
                        if (candidate.AddressFamily == AddressFamily.InterNetwork) { address = candidate; break; }
                }
                catch
                {
                }
            }
            if (address == null) return -1;
            try
            {
                using (Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    Stopwatch watch = Stopwatch.StartNew();
                    IAsyncResult result = socket.BeginConnect(new IPEndPoint(address, port), null, null);
                    if (!result.AsyncWaitHandle.WaitOne(timeoutMs, false))
                    {
                        try { socket.Close(); } catch { }
                        return -1;
                    }
                    socket.EndConnect(result);
                    watch.Stop();
                    return (int)watch.ElapsedMilliseconds;
                }
            }
            catch
            {
                return -1;
            }
        }
    }
}
