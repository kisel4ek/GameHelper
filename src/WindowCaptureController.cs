using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace GameHelper
{
    internal sealed class WindowCaptureController : IDisposable
    {
        private const string EventPrefix = "Local\\GameHelper.WindowStretch.";
        private EventWaitHandle _stopEvent;
        private EventWaitHandle _readyEvent;
        private EventWaitHandle _stateEvent;
        private EventWaitHandle _toggleEvent;
        private Process _process;
        private IntPtr _target;

        public bool IsRunning
        {
            get
            {
                try { return _process != null && !_process.HasExited; }
                catch { return false; }
            }
        }

        public string Start(IntPtr target)
        {
            if (target == IntPtr.Zero) return "Окно игры не выбрано.";
            Stop();

            string helper = Path.Combine(Application.StartupPath, "WindowCaptureHost.exe");
            if (!File.Exists(helper))
                return "Модуль захвата не найден. Пересоберите GameHelper с установленным Visual Studio C++ Build Tools.";

            string suffix = target.ToInt64().ToString("X");
            try
            {
                bool created;
                _stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, EventPrefix + "Stop." + suffix, out created);
                if (!created)
                {
                    _stopEvent.Dispose();
                    _stopEvent = null;
                    return "Для этого окна уже запущен модуль растяжения.";
                }
                _readyEvent = new EventWaitHandle(false, EventResetMode.ManualReset, EventPrefix + "Ready." + suffix, out created);
                if (!created)
                {
                    _stopEvent.Dispose();
                    _stopEvent = null;
                    _readyEvent.Dispose();
                    _readyEvent = null;
                    return "Событие готовности уже используется другим модулем.";
                }

                _stateEvent = new EventWaitHandle(false, EventResetMode.ManualReset, EventPrefix + "State." + suffix, out created);
                if (!created)
                {
                    _stopEvent.Dispose();
                    _stopEvent = null;
                    _readyEvent.Dispose();
                    _readyEvent = null;
                    _stateEvent.Dispose();
                    _stateEvent = null;
                    return "Событие состояния уже используется другим модулем.";
                }
                _toggleEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventPrefix + "Toggle." + suffix, out created);
                if (!created)
                {
                    _stopEvent.Dispose();
                    _stopEvent = null;
                    _readyEvent.Dispose();
                    _readyEvent = null;
                    _stateEvent.Dispose();
                    _stateEvent = null;
                    _toggleEvent.Dispose();
                    _toggleEvent = null;
                    return "Событие переключения уже используется другим модулем.";
                }

                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = helper;
                info.Arguments = "0x" + target.ToInt64().ToString("X") + " " + Process.GetCurrentProcess().Id.ToString();
                info.WorkingDirectory = Application.StartupPath;
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                _process = Process.Start(info);
                if (_process == null)
                {
                    _stopEvent.Dispose();
                    _stopEvent = null;
                    _readyEvent.Dispose();
                    _readyEvent = null;
                    _stateEvent.Dispose();
                    _stateEvent = null;
                    _toggleEvent.Dispose();
                    _toggleEvent = null;
                    return "Не удалось запустить модуль Windows Graphics Capture.";
                }
                _target = target;

                return "Модуль захвата запускается...";
            }
            catch (Exception ex)
            {
                Stop();
                return "Не удалось включить растяжение: " + ex.Message;
            }
        }

        public bool IsReady
        {
            get { return _readyEvent != null && _readyEvent.WaitOne(0); }
        }

        public int ExitCode
        {
            get
            {
                try { return _process != null && _process.HasExited ? _process.ExitCode : -1; }
                catch { return -1; }
            }
        }

        public bool StretchActive
        {
            get { return _stateEvent != null && _stateEvent.WaitOne(0); }
        }

        public void ToggleStretch()
        {
            if (_toggleEvent != null && IsRunning) _toggleEvent.Set();
        }

        public string Stop()
        {
            bool wasRunning = IsRunning;
            string result = "Модуль растяжения остановлен; исходное окно восстановлено.";
            try
            {
                if (_stopEvent != null) _stopEvent.Set();
                if (_process != null && !_process.HasExited)
                {
                    if (!_process.WaitForExit(5000))
                    {
                        _process.Kill();
                        _process.WaitForExit(2000);
                        result = "Модуль принудительно завершён. Перезапустите игру, если окно не вернулось к исходному размеру.";
                    }
                }
            }
            catch (Exception ex)
            {
                result = "Ошибка остановки модуля: " + ex.Message;
            }
            finally
            {
                if (_process != null)
                {
                    _process.Dispose();
                    _process = null;
                }
                if (_stopEvent != null)
                {
                    _stopEvent.Dispose();
                    _stopEvent = null;
                }
                if (_readyEvent != null)
                {
                    _readyEvent.Dispose();
                    _readyEvent = null;
                }
                if (_stateEvent != null)
                {
                    _stateEvent.Dispose();
                    _stateEvent = null;
                }
                if (_toggleEvent != null)
                {
                    _toggleEvent.Dispose();
                    _toggleEvent = null;
                }
                _target = IntPtr.Zero;
            }
            if (!wasRunning && result == "Модуль растяжения остановлен; исходное окно восстановлено.")
                return "Модуль растяжения не был запущен.";
            return result;
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
