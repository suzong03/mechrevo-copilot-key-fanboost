using System;
using System.IO;
using System.Threading;
using CopilotFanBoost;

namespace CopilotFanBoost.Provider
{
    internal static class Program
    {
        private static void Log(string logPath, string message)
        {
            try
            {
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine);
            }
            catch
            {
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            string logDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CopilotFanBoost");
            string logPath = Path.Combine(logDirectory, "provider.log");
            try
            {
                Directory.CreateDirectory(logDirectory);
            }
            catch
            {
            }

            string joined = string.Join(" ", args);
            Log(logPath, "args=" + joined);

            string lower = joined.ToLowerInvariant();
            bool isStop =
                lower.IndexOf("state=up", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("copilot-key/stop", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("copilot-key/up", StringComparison.Ordinal) >= 0;
            if (isStop)
            {
                Log(logPath, "stop activation ignored");
                return 0;
            }

            string mutexName = @"Local\CopilotFanBoost.ProviderToggleMutex";
            Mutex mutex = null;
            bool lockTaken = false;
            try
            {
                mutex = new Mutex(false, mutexName);
                try
                {
                    lockTaken = mutex.WaitOne(0);
                }
                catch (AbandonedMutexException)
                {
                    lockTaken = true;
                }
                if (!lockTaken)
                {
                    Log(logPath, "another activation is already toggling");
                    return 0;
                }

                string statePath = Path.Combine(logDirectory, "provider-last-toggle.txt");
                long lastTicks = 0;
                try
                {
                    if (File.Exists(statePath))
                    {
                        long.TryParse(File.ReadAllText(statePath), out lastTicks);
                    }
                }
                catch
                {
                }

                long now = DateTime.UtcNow.Ticks;
                if (lastTicks != 0 && now - lastTicks < TimeSpan.FromMilliseconds(350).Ticks)
                {
                    Log(logPath, "duplicate activation within 350ms ignored");
                    return 0;
                }

                try
                {
                    File.WriteAllText(statePath, now.ToString());
                }
                catch
                {
                }

                try
                {
                    string action = GcuOneShot.ToggleFanBoost();
                    Log(logPath, "toggle command sent: " + action);
                }
                catch (Exception ex)
                {
                    Log(logPath, "toggle error: " + ex.Message);
                }
            }
            finally
            {
                if (lockTaken && mutex != null)
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
                if (mutex != null)
                {
                    mutex.Dispose();
                }
            }

            return 0;
        }
    }
}
