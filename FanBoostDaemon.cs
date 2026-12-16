using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace CopilotFanBoost
{
    internal static class Log
    {
        private static readonly object Sync = new object();
        private static string LogPath;

        static Log()
        {
            Configure(AppDomain.CurrentDomain.BaseDirectory);
        }

        public static void Configure(string directory)
        {
            try
            {
                LogPath = Path.Combine(directory, "fanboost.log");
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 512 * 1024)
                {
                    File.Delete(LogPath);
                }
            }
            catch
            {
            }
        }

        public static void Write(string message)
        {
            if (LogPath == null)
            {
                return;
            }
            try
            {
                lock (Sync)
                {
                    File.AppendAllText(LogPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch
            {
            }
        }
    }

    internal sealed class MqttPacket
    {
        public int Type;
        public int Flags;
        public byte[] Body;
    }

    internal static class MqttUtil
    {
        public static void SendConnect(NetworkStream stream, string clientId, string userName, string password)
        {
            byte[] body = Combine(
                EncodeString("MQTT"),
                new byte[] { 0x04, 0xC2, 0x00, 0x3C },
                EncodeString(clientId),
                EncodeString(userName),
                EncodeString(password));
            WritePacket(stream, 0x10, body);
        }

        public static void SendSubscribe(NetworkStream stream, int packetId, string topic, byte qos)
        {
            byte[] body = Combine(
                new byte[] { (byte)(packetId >> 8), (byte)(packetId & 0xFF) },
                EncodeString(topic),
                new byte[] { qos });
            WritePacket(stream, 0x82, body);
        }

        public static void SendPublish(NetworkStream stream, string topic, string payload, int qos, int packetId)
        {
            byte[] payloadBytes = Encoding.UTF8.GetBytes(payload);
            byte[] body;
            if (qos == 0)
            {
                body = Combine(EncodeString(topic), payloadBytes);
            }
            else
            {
                body = Combine(
                    EncodeString(topic),
                    new byte[] { (byte)(packetId >> 8), (byte)(packetId & 0xFF) },
                    payloadBytes);
            }
            WritePacket(stream, (byte)(0x30 | (qos << 1)), body);
        }

        public static void SendPing(NetworkStream stream)
        {
            WritePacket(stream, 0xC0, new byte[0]);
        }

        public static MqttPacket ReadPacket(NetworkStream stream)
        {
            int first = stream.ReadByte();
            if (first < 0)
            {
                throw new IOException("Connection closed");
            }

            MqttPacket packet = new MqttPacket();
            packet.Type = first >> 4;
            packet.Flags = first & 0x0F;

            int multiplier = 1;
            int length = 0;
            int byteValue;
            int guard = 0;
            do
            {
                byteValue = stream.ReadByte();
                if (byteValue < 0)
                {
                    throw new IOException("Connection closed");
                }
                length += (byteValue & 0x7F) * multiplier;
                multiplier *= 128;
                guard++;
            }
            while ((byteValue & 0x80) != 0 && guard < 5);

            packet.Body = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int read = stream.Read(packet.Body, offset, length - offset);
                if (read <= 0)
                {
                    throw new IOException("Connection closed");
                }
                offset += read;
            }
            return packet;
        }

        private static void WritePacket(NetworkStream stream, byte header, byte[] body)
        {
            byte[] length = EncodeRemainingLength(body.Length);
            stream.WriteByte(header);
            stream.Write(length, 0, length.Length);
            if (body.Length > 0)
            {
                stream.Write(body, 0, body.Length);
            }
            stream.Flush();
        }

        private static byte[] EncodeString(string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            return Combine(new byte[] { (byte)(bytes.Length >> 8), (byte)(bytes.Length & 0xFF) }, bytes);
        }

        private static byte[] EncodeRemainingLength(int length)
        {
            List<byte> bytes = new List<byte>();
            int value = length;
            do
            {
                int digit = value % 128;
                value = value / 128;
                if (value > 0)
                {
                    digit = digit | 0x80;
                }
                bytes.Add((byte)digit);
            }
            while (value > 0);
            return bytes.ToArray();
        }

        private static byte[] Combine(params byte[][] arrays)
        {
            int total = 0;
            for (int i = 0; i < arrays.Length; i++)
            {
                total += arrays[i].Length;
            }
            byte[] result = new byte[total];
            int offset = 0;
            for (int i = 0; i < arrays.Length; i++)
            {
                Buffer.BlockCopy(arrays[i], 0, result, offset, arrays[i].Length);
                offset += arrays[i].Length;
            }
            return result;
        }
    }

    internal sealed class GcuOneShot
    {
        private const string ClientId = "UWPClient_9";
        private const string UserName = "UWPClient_User_9";
        private const string Password = "UWPClient_Pwd888881772688_9";

        public static void SendFanAction(string action)
        {
            using (TcpClient client = new TcpClient())
            {
                client.NoDelay = true;
                client.Connect("127.0.0.1", 13688);
                using (NetworkStream stream = client.GetStream())
                {
                    stream.ReadTimeout = 3000;
                    stream.WriteTimeout = 3000;
                    MqttUtil.SendConnect(stream, ClientId, UserName, Password);
                    MqttPacket ack = MqttUtil.ReadPacket(stream);
                    if (ack.Type != 2 || ack.Body.Length < 2 || ack.Body[1] != 0)
                    {
                        throw new IOException("MQTT connect was rejected");
                    }

                    MqttUtil.SendPublish(stream, "Fan/Control", "{\"Action\":\"" + action + "\"}", 1, 1);
                    try
                    {
                        for (int i = 0; i < 20; i++)
                        {
                            MqttPacket packet = MqttUtil.ReadPacket(stream);
                            if (packet.Type == 4)
                            {
                                break;
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
        }
    }

    internal sealed class GcuMqtt : IDisposable
    {
        private const string ClientId = "UWPClient_7";
        private const string UserName = "UWPClient_User_7";
        private const string Password = "UWPClient_Pwd888881772688_7";

        private Thread _thread;
        private volatile bool _disposed;
        private volatile bool _connected;
        private volatile bool _fanBoostOn;
        private volatile bool _stateKnown;
        private int _pendingToggles;
        private DateTime _nextStatusCheck = DateTime.MinValue;

        public event Action<bool> FanBoostChanged;
        public event Action<bool> ConnectionChanged;

        public bool IsConnected
        {
            get { return _connected; }
        }

        public bool StateKnown
        {
            get { return _stateKnown; }
        }

        public bool FanBoostOn
        {
            get { return _fanBoostOn; }
        }

        public void Start()
        {
            if (_thread != null)
            {
                return;
            }
            _thread = new Thread(new ThreadStart(ConnectionLoop));
            _thread.IsBackground = true;
            _thread.Name = "GcuMqtt";
            _thread.Start();
        }

        public void RequestToggle()
        {
            int pending = Interlocked.Increment(ref _pendingToggles);
            if (pending > 5)
            {
                Interlocked.Exchange(ref _pendingToggles, 5);
            }
            Log.Write("Toggle requested, pending=" + pending);
        }

        public void Dispose()
        {
            _disposed = true;
        }

        private void ConnectionLoop()
        {
            while (!_disposed)
            {
                TcpClient client = null;
                NetworkStream stream = null;
                bool wasConnected = false;
                try
                {
                    client = new TcpClient();
                    client.NoDelay = true;
                    client.Connect("127.0.0.1", 13688);
                    stream = client.GetStream();
                    stream.ReadTimeout = 5000;
                    stream.WriteTimeout = 5000;

                    MqttUtil.SendConnect(stream, ClientId, UserName, Password);
                    MqttPacket ack = MqttUtil.ReadPacket(stream);
                    if (ack.Type != 2 || ack.Body.Length < 2 || ack.Body[1] != 0)
                    {
                        throw new IOException("MQTT CONNACK failed, return code=" + (ack.Body.Length > 1 ? ack.Body[1].ToString() : "?"));
                    }

                    int packetId = 1;
                    MqttUtil.SendSubscribe(stream, packetId++, "Fan/Status", 0);
                    DateTime subscribeDeadline = DateTime.Now.AddSeconds(5);
                    bool subscribed = false;
                    while (!subscribed && DateTime.Now < subscribeDeadline)
                    {
                        MqttPacket packet = MqttUtil.ReadPacket(stream);
                        if (packet.Type == 9)
                        {
                            subscribed = true;
                        }
                        else if (packet.Type == 3)
                        {
                            ProcessPublish(packet);
                        }
                    }
                    if (!subscribed)
                    {
                        throw new IOException("MQTT SUBACK timeout");
                    }

                    // Make sure the Copilot key is enabled in the vendor firmware.
                    MqttUtil.SendPublish(stream, "Setting/Control", "{\"Action\":\"COPILOTKEY_UNLOCK\"}", 1, NextPacketId(ref packetId));
                    MqttUtil.SendPublish(stream, "Fan/Control", "{\"Action\":\"GETSTATUS\"}", 1, NextPacketId(ref packetId));

                    _connected = true;
                    _stateKnown = false;
                    _nextStatusCheck = DateTime.MinValue;
                    wasConnected = true;
                    RaiseConnection(true);
                    Log.Write("Connected to GCU MQTT as " + ClientId + " and requested Fan/Status");

                    DateTime stateDeadline = DateTime.Now.AddSeconds(5);
                    int lastPing = Environment.TickCount;
                    while (!_disposed)
                    {
                        while (stream.DataAvailable)
                        {
                            MqttPacket packet = MqttUtil.ReadPacket(stream);
                            if (packet.Type == 3)
                            {
                                ProcessPublish(packet);
                            }
                        }

                        if (_stateKnown && Interlocked.CompareExchange(ref _pendingToggles, 0, 0) > 0)
                        {
                            ToggleOnce(stream, ref packetId);
                        }

                        if (_nextStatusCheck != DateTime.MinValue && DateTime.Now >= _nextStatusCheck)
                        {
                            MqttUtil.SendPublish(stream, "Fan/Control", "{\"Action\":\"GETSTATUS\"}", 1, NextPacketId(ref packetId));
                            _nextStatusCheck = DateTime.MinValue;
                        }

                        if (!_stateKnown && DateTime.Now > stateDeadline)
                        {
                            throw new IOException("Fan/Status timeout");
                        }

                        if (unchecked(Environment.TickCount - lastPing) > 5000)
                        {
                            MqttUtil.SendPing(stream);
                            lastPing = Environment.TickCount;
                        }

                        Thread.Sleep(5);
                    }
                }
                catch (Exception ex)
                {
                    if (!_disposed)
                    {
                        Log.Write("MQTT connection error: " + ex.Message);
                    }
                }
                finally
                {
                    _connected = false;
                    _stateKnown = false;
                    if (wasConnected)
                    {
                        RaiseConnection(false);
                    }
                    try { if (stream != null) stream.Close(); } catch { }
                    try { if (client != null) client.Close(); } catch { }
                }

                if (!_disposed)
                {
                    Thread.Sleep(2000);
                }
            }
        }

        private void ToggleOnce(NetworkStream stream, ref int packetId)
        {
            bool target = !_fanBoostOn;
            string action = target ? "FAN_BOOST_ON" : "FAN_BOOST_OFF";
            MqttUtil.SendPublish(stream, "Fan/Control", "{\"Action\":\"" + action + "\"}", 1, NextPacketId(ref packetId));
            Interlocked.Decrement(ref _pendingToggles);
            _fanBoostOn = target;
            _stateKnown = true;
            Log.Write("Sent " + action);
            RaiseFanBoostChanged(target);
            _nextStatusCheck = DateTime.Now.AddMilliseconds(700);
        }

        private void ProcessPublish(MqttPacket packet)
        {
            if (packet.Body.Length < 2)
            {
                return;
            }
            int topicLength = (packet.Body[0] << 8) | packet.Body[1];
            if (packet.Body.Length < 2 + topicLength)
            {
                return;
            }
            string topic = Encoding.UTF8.GetString(packet.Body, 2, topicLength);
            int qos = (packet.Flags >> 1) & 3;
            int offset = 2 + topicLength + (qos > 0 ? 2 : 0);
            if (offset > packet.Body.Length)
            {
                return;
            }
            if (topic != "Fan/Status")
            {
                return;
            }

            string payload = Encoding.UTF8.GetString(packet.Body, offset, packet.Body.Length - offset);
            Match match = Regex.Match(payload, "\"FanBoostEnable\"\\s*:\\s*\"?([01])\"?");
            if (!match.Success)
            {
                return;
            }

            bool on = match.Groups[1].Value == "1";
            bool wasKnown = _stateKnown;
            bool previous = _fanBoostOn;
            _fanBoostOn = on;
            _stateKnown = true;
            if (!wasKnown || previous != on)
            {
                Log.Write("FanBoostEnable=" + (on ? "1" : "0"));
                RaiseFanBoostChanged(on);
            }
        }

        private static int NextPacketId(ref int packetId)
        {
            int value = packetId;
            packetId++;
            if (packetId > 65535)
            {
                packetId = 1;
            }
            if (value == 0)
            {
                value = 1;
            }
            return value;
        }

        private void RaiseFanBoostChanged(bool on)
        {
            Action<bool> handler = FanBoostChanged;
            if (handler != null)
            {
                try { handler(on); } catch { }
            }
        }

        private void RaiseConnection(bool connected)
        {
            Action<bool> handler = ConnectionChanged;
            if (handler != null)
            {
                try { handler(connected); } catch { }
            }
        }
    }

    internal sealed class KeyboardHook : IDisposable
    {
        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const uint VK_F23 = 0x86;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll")]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        private IntPtr _hookId = IntPtr.Zero;
        private LowLevelKeyboardProc _proc;
        private bool _f23BlockedDown;
        private volatile bool _controlCenterOpen;

        public event Action CopilotPressed;

        public void SetControlCenterOpen(bool open)
        {
            _controlCenterOpen = open;
        }

        public bool Install()
        {
            _proc = HookCallback;
            _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
            if (_hookId == IntPtr.Zero)
            {
                Log.Write("SetWindowsHookEx failed: " + Marshal.GetLastWin32Error());
                return false;
            }
            return true;
        }

        public void Dispose()
        {
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                try
                {
                    int message = wParam.ToInt32();
                    KBDLLHOOKSTRUCT keyboard = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                    if (keyboard.vkCode == VK_F23)
                    {
                        if (message == WM_KEYDOWN || message == WM_SYSKEYDOWN)
                        {
                            if (!_controlCenterOpen)
                            {
                                _f23BlockedDown = false;
                                return CallNextHookEx(_hookId, nCode, wParam, lParam);
                            }
                            if (!_f23BlockedDown)
                            {
                                _f23BlockedDown = true;
                                Log.Write("F23 keydown intercepted");
                                Action handler = CopilotPressed;
                                if (handler != null)
                                {
                                    try { handler(); } catch (Exception ex) { Log.Write("Copilot handler error: " + ex.Message); }
                                }
                            }
                            return (IntPtr)1;
                        }
                        if (message == WM_KEYUP || message == WM_SYSKEYUP)
                        {
                            bool blocked = _f23BlockedDown;
                            _f23BlockedDown = false;
                            if (blocked)
                            {
                                return (IntPtr)1;
                            }
                            return CallNextHookEx(_hookId, nCode, wParam, lParam);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("Keyboard hook error: " + ex.Message);
                }
            }
            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }
    }

    public static class DaemonEntry
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MSG
        {
            public IntPtr hwnd;
            public uint message;
            public UIntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int pt_x;
            public int pt_y;
        }

        [DllImport("user32.dll")]
        private static extern bool PeekMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

        [DllImport("user32.dll")]
        private static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll")]
        private static extern IntPtr DispatchMessage(ref MSG lpMsg);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        private const uint PM_REMOVE = 0x0001;

        private static bool HasProcess(string processName)
        {
            Process[] processes = null;
            try
            {
                processes = Process.GetProcessesByName(processName);
                return processes.Length > 0;
            }
            catch
            {
                return false;
            }
            finally
            {
                if (processes != null)
                {
                    for (int i = 0; i < processes.Length; i++)
                    {
                        try { processes[i].Dispose(); } catch { }
                    }
                }
            }
        }

        private static bool IsControlCenterRunning()
        {
            if (HasProcess("SystrayComponent"))
            {
                return true;
            }
            return IsControlCenterWindowOpen();
        }

        private static bool IsControlCenterWindowOpen()
        {
            Process[] processes = null;
            try
            {
                processes = Process.GetProcessesByName("CCUWinUI");
                for (int i = 0; i < processes.Length; i++)
                {
                    try
                    {
                        IntPtr window = processes[i].MainWindowHandle;
                        if (window != IntPtr.Zero && IsWindowVisible(window))
                        {
                            return true;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (processes != null)
                {
                    for (int i = 0; i < processes.Length; i++)
                    {
                        try { processes[i].Dispose(); } catch { }
                    }
                }
            }
            return false;
        }

        public static void Run(string directory)
        {
            Log.Configure(directory);
            string stopFile = Path.Combine(directory, "stop.flag");
            string pidFile = Path.Combine(directory, "daemon.pid");
            try { if (File.Exists(stopFile)) File.Delete(stopFile); } catch { }

            bool createdNew;
            using (Mutex mutex = new Mutex(true, "Local\\CopilotFanBoostTray", out createdNew))
            {
                if (!createdNew)
                {
                    Log.Write("Another FanBoost instance is already running");
                    return;
                }

                try { File.WriteAllText(pidFile, Process.GetCurrentProcess().Id.ToString()); } catch { }
                Log.Write("Daemon starting");

                GcuMqtt mqtt = new GcuMqtt();
                KeyboardHook hook = new KeyboardHook();
                hook.CopilotPressed += delegate { mqtt.RequestToggle(); };
                bool controlCenterOpen = IsControlCenterRunning();
                hook.SetControlCenterOpen(controlCenterOpen);
                bool installed = hook.Install();
                Log.Write("Keyboard hook installed: " + installed);
                Log.Write("Control center " + (controlCenterOpen ? "running; fan hotkey enabled" : "not running; fan hotkey disabled"));
                mqtt.Start();

                Thread monitor = new Thread(delegate()
                {
                    bool last = controlCenterOpen;
                    while (!File.Exists(stopFile))
                    {
                        bool now = IsControlCenterRunning();
                        if (now != last)
                        {
                            hook.SetControlCenterOpen(now);
                            last = now;
                            Log.Write("Control center " + (now ? "running; fan hotkey enabled" : "not running; fan hotkey disabled"));
                        }
                        Thread.Sleep(1000);
                    }
                });
                monitor.IsBackground = true;
                monitor.Start();

                MSG msg;
                while (!File.Exists(stopFile))
                {
                    while (PeekMessage(out msg, IntPtr.Zero, 0, 0, PM_REMOVE))
                    {
                        TranslateMessage(ref msg);
                        DispatchMessage(ref msg);
                    }
                    Thread.Sleep(10);
                }

                hook.Dispose();
                mqtt.Dispose();
                try { if (File.Exists(pidFile)) File.Delete(pidFile); } catch { }
                try { if (File.Exists(stopFile)) File.Delete(stopFile); } catch { }
                Log.Write("Daemon stopped");
            }
        }

        public static void SendFanOn()
        {
            GcuOneShot.SendFanAction("FAN_BOOST_ON");
        }

        public static void SendFanOff()
        {
            GcuOneShot.SendFanAction("FAN_BOOST_OFF");
        }
    }

}
