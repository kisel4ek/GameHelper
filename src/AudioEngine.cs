using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace GameHelper
{
    internal static class AudioDevices
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WAVEINCAPS
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public uint dwFormats;
            public ushort wChannels;
            public ushort wReserved1;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WAVEOUTCAPS
        {
            public ushort wMid;
            public ushort wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string szPname;
            public uint dwFormats;
            public ushort wChannels;
            public ushort wReserved1;
            public uint dwSupport;
        }

        [DllImport("winmm.dll")]
        private static extern int waveInGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveInGetDevCapsW")]
        private static extern int waveInGetDevCaps(UIntPtr deviceId, out WAVEINCAPS caps, UIntPtr size);

        [DllImport("winmm.dll")]
        private static extern int waveOutGetNumDevs();

        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveOutGetDevCapsW")]
        private static extern int waveOutGetDevCaps(UIntPtr deviceId, out WAVEOUTCAPS caps, UIntPtr size);

        public static string[] Inputs()
        {
            List<string> names = new List<string>();
            int count = 0;
            try { count = waveInGetNumDevs(); } catch { }
            for (int i = 0; i < count; i++)
            {
                WAVEINCAPS caps;
                if (waveInGetDevCaps(new UIntPtr((uint)i), out caps, new UIntPtr((uint)Marshal.SizeOf(typeof(WAVEINCAPS)))) == 0)
                    names.Add(caps.szPname);
            }
            return names.ToArray();
        }

        public static string[] Outputs()
        {
            List<string> names = new List<string>();
            int count = 0;
            try { count = waveOutGetNumDevs(); } catch { }
            for (int i = 0; i < count; i++)
            {
                WAVEOUTCAPS caps;
                if (waveOutGetDevCaps(new UIntPtr((uint)i), out caps, new UIntPtr((uint)Marshal.SizeOf(typeof(WAVEOUTCAPS)))) == 0)
                    names.Add(caps.szPname);
            }
            return names.ToArray();
        }

        public static string OutputName(uint device)
        {
            WAVEOUTCAPS caps;
            if (waveOutGetDevCaps(new UIntPtr(device), out caps, new UIntPtr((uint)Marshal.SizeOf(typeof(WAVEOUTCAPS)))) == 0)
                return caps.szPname;
            return "";
        }

        public static string DefaultOutput()
        {
            return OutputName(0xFFFFFFFF);
        }

        public static int IndexOf(string[] names, string name)
        {
            if (names == null) return -1;
            for (int i = 0; i < names.Length; i++)
            {
                if (string.Equals(names[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return -1;
        }
    }

    internal static class AudioPresetWriter
    {
        public static readonly string[] PresetNames = new string[] { "Шаги", "Выстрелы", "Тихий фон", "Свои" };

        public static void PresetValues(int preset, out int sharpness, out int bass, out int volume)
        {
            switch (preset)
            {
                case 1:
                    sharpness = 3; bass = 4; volume = -3;
                    break;
                case 2:
                    sharpness = 4; bass = -4; volume = -2;
                    break;
                case 3:
                    sharpness = 6; bass = 0; volume = -2;
                    break;
                default:
                    sharpness = 7; bass = -2; volume = -3;
                    break;
            }
        }
    }

    internal sealed class Biquad
    {
        private double _b0, _b1, _b2, _a1, _a2;
        private double _x1, _x2, _y1, _y2;

        private void Set(double b0, double b1, double b2, double a0, double a1, double a2)
        {
            _b0 = b0 / a0;
            _b1 = b1 / a0;
            _b2 = b2 / a0;
            _a1 = a1 / a0;
            _a2 = a2 / a0;
            _x1 = _x2 = _y1 = _y2 = 0;
        }

        public Biquad Clone()
        {
            Biquad copy = new Biquad();
            copy._b0 = _b0; copy._b1 = _b1; copy._b2 = _b2;
            copy._a1 = _a1; copy._a2 = _a2;
            return copy;
        }

        public void Peaking(double rate, double frequency, double gainDb, double q)
        {
            double a = Math.Pow(10.0, gainDb / 40.0);
            double w = 2.0 * Math.PI * frequency / rate;
            double alpha = Math.Sin(w) / (2.0 * q);
            double cos = Math.Cos(w);
            Set(1.0 + alpha * a, -2.0 * cos, 1.0 - alpha * a, 1.0 + alpha / a, -2.0 * cos, 1.0 - alpha / a);
        }

        public void LowShelf(double rate, double frequency, double gainDb, double q)
        {
            double a = Math.Pow(10.0, gainDb / 40.0);
            double w = 2.0 * Math.PI * frequency / rate;
            double cos = Math.Cos(w);
            double alpha = Math.Sin(w) / (2.0 * q);
            double beta = 2.0 * Math.Sqrt(a) * alpha;
            Set(a * ((a + 1.0) - (a - 1.0) * cos + beta),
                2.0 * a * ((a - 1.0) - (a + 1.0) * cos),
                a * ((a + 1.0) - (a - 1.0) * cos - beta),
                (a + 1.0) + (a - 1.0) * cos + beta,
                -2.0 * ((a - 1.0) + (a + 1.0) * cos),
                (a + 1.0) + (a - 1.0) * cos - beta);
        }

        public void HighShelf(double rate, double frequency, double gainDb, double q)
        {
            double a = Math.Pow(10.0, gainDb / 40.0);
            double w = 2.0 * Math.PI * frequency / rate;
            double cos = Math.Cos(w);
            double alpha = Math.Sin(w) / (2.0 * q);
            double beta = 2.0 * Math.Sqrt(a) * alpha;
            Set(a * ((a + 1.0) + (a - 1.0) * cos + beta),
                -2.0 * a * ((a - 1.0) + (a + 1.0) * cos),
                a * ((a + 1.0) + (a - 1.0) * cos - beta),
                (a + 1.0) - (a - 1.0) * cos + beta,
                2.0 * ((a - 1.0) - (a + 1.0) * cos),
                (a + 1.0) - (a - 1.0) * cos - beta);
        }

        public void HighPass(double rate, double frequency, double q)
        {
            double w = 2.0 * Math.PI * frequency / rate;
            double cos = Math.Cos(w);
            double alpha = Math.Sin(w) / (2.0 * q);
            Set((1.0 + cos) / 2.0, -(1.0 + cos), (1.0 + cos) / 2.0, 1.0 + alpha, -2.0 * cos, 1.0 - alpha);
        }

        public double Process(double input)
        {
            double output = _b0 * input + _b1 * _x1 + _b2 * _x2 - _a1 * _y1 - _a2 * _y2;
            _x2 = _x1;
            _x1 = input;
            _y2 = _y1;
            _y1 = output;
            return output;
        }
    }

    internal sealed class AudioChain
    {
        private readonly Biquad[] _left;
        private readonly Biquad[] _right;
        private readonly double _gain;

        public AudioChain(int rate, int preset, int sharpness, int bass, int volume)
        {
            List<Biquad> list = new List<Biquad>();
            Biquad filter;
            if (preset == 1)
            {
                filter = new Biquad(); filter.LowShelf(rate, 140.0, 4.0 + bass * 0.4, 0.7); list.Add(filter);
                filter = new Biquad(); filter.Peaking(rate, 1000.0, -2.0, 1.0); list.Add(filter);
                filter = new Biquad(); filter.Peaking(rate, 2800.0, 1.0 + sharpness * 0.3, 1.1); list.Add(filter);
                filter = new Biquad(); filter.HighShelf(rate, 7000.0, -3.0, 0.7); list.Add(filter);
            }
            else if (preset == 2)
            {
                filter = new Biquad(); filter.HighPass(rate, 160.0, 0.707); list.Add(filter);
                filter = new Biquad(); filter.LowShelf(rate, 180.0, -3.0 + bass * 0.5, 0.7); list.Add(filter);
                filter = new Biquad(); filter.Peaking(rate, 2600.0, 2.0 + sharpness * 0.5, 1.2); list.Add(filter);
                filter = new Biquad(); filter.Peaking(rate, 5200.0, 1.0 + sharpness * 0.25, 1.3); list.Add(filter);
            }
            else
            {
                filter = new Biquad(); filter.HighPass(rate, 120.0, 0.707); list.Add(filter);
                filter = new Biquad(); filter.LowShelf(rate, 180.0, bass, 0.7); list.Add(filter);
                filter = new Biquad(); filter.Peaking(rate, 2600.0, sharpness * 0.9, 1.1); list.Add(filter);
                filter = new Biquad(); filter.Peaking(rate, 4300.0, sharpness * 0.55, 1.2); list.Add(filter);
                filter = new Biquad(); filter.HighShelf(rate, 8000.0, sharpness * 0.2, 0.7); list.Add(filter);
            }

            _left = new Biquad[list.Count];
            _right = new Biquad[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                _left[i] = list[i];
                _right[i] = list[i].Clone();
            }
            _gain = Math.Pow(10.0, volume / 20.0);
        }

        public void Process(short[] data, int frames, ref double sum, ref double peak)
        {
            for (int i = 0; i < frames; i++)
            {
                double left = data[i * 2] / 32768.0;
                double right = data[i * 2 + 1] / 32768.0;
                for (int f = 0; f < _left.Length; f++)
                {
                    left = _left[f].Process(left);
                    right = _right[f].Process(right);
                }
                left = Limit(left * _gain);
                right = Limit(right * _gain);
                sum += left * left + right * right;
                if (Math.Abs(left) > peak) peak = Math.Abs(left);
                if (Math.Abs(right) > peak) peak = Math.Abs(right);
                data[i * 2] = (short)Math.Max(-32767, Math.Min(32767, left * 32767.0));
                data[i * 2 + 1] = (short)Math.Max(-32767, Math.Min(32767, right * 32767.0));
            }
        }

        private static double Limit(double value)
        {
            double magnitude = Math.Abs(value);
            if (magnitude <= 0.8) return value;
            double soft = 0.8 + 0.19 * Math.Tanh((magnitude - 0.8) / 0.19);
            return value < 0 ? -soft : soft;
        }
    }

    internal sealed class AudioRouter : IDisposable
    {
        public static readonly AudioRouter Shared = new AudioRouter();

        [StructLayout(LayoutKind.Sequential, Pack = 2)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        private const uint CallbackEvent = 0x00050000;
        private const uint WhdrDone = 0x00000001;
        private const uint WaveMapper = 0xFFFFFFFF;

        [DllImport("winmm.dll")]
        private static extern int waveInOpen(out IntPtr handle, uint device, ref WAVEFORMATEX format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")]
        private static extern int waveInPrepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveInUnprepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveInAddBuffer(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveInStart(IntPtr handle);
        [DllImport("winmm.dll")]
        private static extern int waveInStop(IntPtr handle);
        [DllImport("winmm.dll")]
        private static extern int waveInReset(IntPtr handle);
        [DllImport("winmm.dll")]
        private static extern int waveInClose(IntPtr handle);

        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(out IntPtr handle, uint device, ref WAVEFORMATEX format, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveOutUnprepareHeader(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr handle, IntPtr header, int size);
        [DllImport("winmm.dll")]
        private static extern int waveOutReset(IntPtr handle);
        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr handle);

        [DllImport("kernel32.dll")]
        private static extern IntPtr CreateEvent(IntPtr attributes, bool manual, bool initial, IntPtr name);
        [DllImport("kernel32.dll")]
        private static extern int WaitForSingleObject(IntPtr handle, int milliseconds);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        private Thread _capture;
        private Thread _render;
        private volatile bool _running;
        private IntPtr _in;
        private IntPtr _out;
        private IntPtr _inEvent;
        private IntPtr _outEvent;
        private IntPtr[] _inHeaders;
        private IntPtr[] _inBuffers;
        private IntPtr[] _outHeaders;
        private IntPtr[] _outBuffers;
        private int _rate = 48000;
        private int _bufferFrames = 960;
        private short[] _ring;
        private int _ringHead;
        private int _ringCount;
        private readonly object _sync = new object();
        private short[] _scratch;
        private short[] _outScratch;
        private AudioChain _chain;
        private volatile float _level;
        private volatile float _peak;
        private long _frames;
        private long _underruns;
        private long _drops;
        private string _lastError = "";
        private string _source = "";
        private string _target = "";
        private int _preset;
        private int _sharpness;
        private int _bass;
        private int _volume;

        public bool Running { get { return _running; } }
        public int Rate { get { return _rate; } }
        public int BufferFrames { get { return _bufferFrames; } }
        public float Level { get { return _level; } }
        public float Peak { get { return _peak; } }
        public long Frames { get { return _frames; } }
        public long Underruns { get { return _underruns; } }
        public long Drops { get { return _drops; } }
        public string LastError { get { return _lastError; } }
        public string Source { get { return _source; } }
        public string Target { get { return _target; } }

        public void Retune(int preset, int sharpness, int bass, int volume)
        {
            _preset = preset;
            _sharpness = sharpness;
            _bass = bass;
            _volume = volume;
            _chain = new AudioChain(_rate, preset, sharpness, bass, volume);
        }

        public bool Start(string source, string target, int preset, int sharpness, int bass, int volume)
        {
            Stop();
            _lastError = "";
            _source = source == null ? "" : source;
            _target = target == null ? "" : target;
            _preset = preset;
            _sharpness = sharpness;
            _bass = bass;
            _volume = volume;
            _frames = 0;
            _underruns = 0;
            _drops = 0;
            _level = 0f;
            _peak = 0f;

            string[] inputs = AudioDevices.Inputs();
            string[] outputs = AudioDevices.Outputs();
            if (inputs.Length == 0)
            {
                _lastError = "Нет ни одного записывающего устройства: Windows не отдаёт звук без виртуального кабеля.";
                return false;
            }
            int inputIndex = AudioDevices.IndexOf(inputs, _source);
            if (inputIndex < 0) inputIndex = 0;
            _source = inputs[inputIndex];
            int outputIndex = AudioDevices.IndexOf(outputs, _target);
            uint outDevice = outputIndex >= 0 ? (uint)outputIndex : WaveMapper;
            if (outputIndex >= 0 && outputs.Length > 0) _target = outputs[outputIndex];
            else
            {
                string fallback = AudioDevices.OutputName(WaveMapper);
                _target = fallback.Length > 0 ? fallback : "Устройство по умолчанию";
            }

            int[] rates = new int[] { 48000, 44100, 32000 };
            for (int i = 0; i < rates.Length; i++)
            {
                if (Open(rates[i], (uint)inputIndex, outDevice))
                {
                    StartThreads();
                    return true;
                }
                CloseDevices();
            }
            if (_lastError.Length == 0) _lastError = "Не удалось открыть устройства: формат 48/44.1/32 кГц не поддерживается.";
            return false;
        }

        private bool Open(int rate, uint inputDevice, uint outputDevice)
        {
            _rate = rate;
            WAVEFORMATEX format = new WAVEFORMATEX();
            format.wFormatTag = 1;
            format.nChannels = 2;
            format.nSamplesPerSec = (uint)rate;
            format.wBitsPerSample = 16;
            format.nBlockAlign = 4;
            format.nAvgBytesPerSec = (uint)(rate * 4);
            format.cbSize = 0;

            _inEvent = CreateEvent(IntPtr.Zero, false, false, IntPtr.Zero);
            _outEvent = CreateEvent(IntPtr.Zero, false, false, IntPtr.Zero);
            int rc = waveInOpen(out _in, inputDevice, ref format, _inEvent, IntPtr.Zero, CallbackEvent);
            if (rc != 0)
            {
                _lastError = "Источник не открылся в формате " + rate + " Гц (код " + rc + ").";
                return false;
            }
            rc = waveOutOpen(out _out, outputDevice, ref format, _outEvent, IntPtr.Zero, CallbackEvent);
            if (rc != 0)
            {
                _lastError = "Устройство вывода не открылось в формате " + rate + " Гц (код " + rc + ").";
                return false;
            }

            _bufferFrames = Math.Max(480, rate / 50);
            int bytes = _bufferFrames * 4;
            int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
            _scratch = new short[_bufferFrames * 2];
            _outScratch = new short[_bufferFrames * 2];
            _ring = new short[rate * 2 * 3 / 10];
            _ringHead = 0;
            _ringCount = 0;
            _chain = new AudioChain(rate, _preset, _sharpness, _bass, _volume);

            _inHeaders = new IntPtr[4];
            _inBuffers = new IntPtr[4];
            for (int i = 0; i < 4; i++)
            {
                _inBuffers[i] = Marshal.AllocHGlobal(bytes);
                Zero(_inBuffers[i], bytes);
                WAVEHDR header = new WAVEHDR();
                header.lpData = _inBuffers[i];
                header.dwBufferLength = (uint)bytes;
                _inHeaders[i] = Marshal.AllocHGlobal(headerSize);
                Marshal.StructureToPtr(header, _inHeaders[i], false);
                waveInPrepareHeader(_in, _inHeaders[i], headerSize);
                waveInAddBuffer(_in, _inHeaders[i], headerSize);
            }

            _outHeaders = new IntPtr[4];
            _outBuffers = new IntPtr[4];
            for (int i = 0; i < 4; i++)
            {
                _outBuffers[i] = Marshal.AllocHGlobal(bytes);
                Zero(_outBuffers[i], bytes);
                WAVEHDR header = new WAVEHDR();
                header.lpData = _outBuffers[i];
                header.dwBufferLength = (uint)bytes;
                _outHeaders[i] = Marshal.AllocHGlobal(headerSize);
                Marshal.StructureToPtr(header, _outHeaders[i], false);
                waveOutPrepareHeader(_out, _outHeaders[i], headerSize);
            }
            return true;
        }

        private void StartThreads()
        {
            _running = true;
            int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
            for (int i = 0; i < _outHeaders.Length; i++)
            {
                waveOutWrite(_out, _outHeaders[i], headerSize);
            }
            waveInStart(_in);
            _render = new Thread(RenderLoop);
            _render.IsBackground = true;
            _render.Priority = ThreadPriority.AboveNormal;
            _render.Start();
            _capture = new Thread(CaptureLoop);
            _capture.IsBackground = true;
            _capture.Priority = ThreadPriority.Highest;
            _capture.Start();
        }

        private static void Zero(IntPtr pointer, int bytes)
        {
            byte[] zeros = new byte[bytes];
            Marshal.Copy(zeros, 0, pointer, bytes);
        }

        private void CaptureLoop()
        {
            int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
            while (_running)
            {
                if (WaitForSingleObject(_inEvent, 100) != 0) continue;
                for (int i = 0; i < _inHeaders.Length && _running; i++)
                {
                    WAVEHDR header = (WAVEHDR)Marshal.PtrToStructure(_inHeaders[i], typeof(WAVEHDR));
                    if ((header.dwFlags & WhdrDone) == 0) continue;
                    int frames = (int)(header.dwBytesRecorded / 4);
                    if (frames > _bufferFrames) frames = _bufferFrames;
                    if (frames > 0)
                    {
                        Marshal.Copy(header.lpData, _scratch, 0, frames * 2);
                        double sum = 0;
                        double peak = 0;
                        AudioChain chain = _chain;
                        if (chain != null) chain.Process(_scratch, frames, ref sum, ref peak);
                        _frames += frames;
                        float rms = (float)Math.Sqrt(sum / (frames * 2.0));
                        _level = _level * 0.6f + rms * 0.4f;
                        if (rms > _peak) _peak = rms;
                        else _peak = _peak * 0.97f;
                        Push(_scratch, frames * 2);
                    }
                    header.dwBytesRecorded = 0;
                    header.dwFlags = header.dwFlags & ~WhdrDone;
                    Marshal.StructureToPtr(header, _inHeaders[i], false);
                    waveInAddBuffer(_in, _inHeaders[i], headerSize);
                }
            }
        }

        private void RenderLoop()
        {
            int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
            while (_running)
            {
                if (WaitForSingleObject(_outEvent, 100) != 0) continue;
                for (int i = 0; i < _outHeaders.Length && _running; i++)
                {
                    WAVEHDR header = (WAVEHDR)Marshal.PtrToStructure(_outHeaders[i], typeof(WAVEHDR));
                    if ((header.dwFlags & WhdrDone) == 0) continue;
                    int frames = (int)(header.dwBufferLength / 4);
                    Pull(_outScratch, frames);
                    Marshal.Copy(_outScratch, 0, header.lpData, frames * 2);
                    header.dwFlags = header.dwFlags & ~WhdrDone;
                    Marshal.StructureToPtr(header, _outHeaders[i], false);
                    waveOutWrite(_out, _outHeaders[i], headerSize);
                }
            }
        }

        private void Push(short[] data, int count)
        {
            lock (_sync)
            {
                int free = _ring.Length - _ringCount;
                if (free < count)
                {
                    int drop = count - free;
                    _ringHead = (_ringHead + drop) % _ring.Length;
                    _ringCount -= drop;
                    _drops++;
                }
                for (int i = 0; i < count; i++)
                {
                    _ring[(_ringHead + i) % _ring.Length] = data[i];
                }
                _ringHead = (_ringHead + count) % _ring.Length;
                _ringCount += count;
            }
        }

        private void Pull(short[] destination, int frames)
        {
            int count = frames * 2;
            int got;
            int start;
            lock (_sync)
            {
                got = Math.Min(count, _ringCount);
                start = (_ringHead - _ringCount + _ring.Length) % _ring.Length;
                for (int i = 0; i < got; i++) destination[i] = _ring[(start + i) % _ring.Length];
                _ringCount -= got;
                if (_ringCount < 0) _ringCount = 0;
            }
            if (got < count)
            {
                for (int i = got; i < count; i++) destination[i] = 0;
                _underruns++;
            }
        }

        public void Stop()
        {
            if (!_running && _in == IntPtr.Zero) return;
            _running = false;
            if (_in != IntPtr.Zero) { try { waveInStop(_in); } catch { } }
            if (_out != IntPtr.Zero) { try { waveOutReset(_out); } catch { } }
            if (_in != IntPtr.Zero) { try { waveInReset(_in); } catch { } }
            if (_capture != null) { try { _capture.Join(600); } catch { } _capture = null; }
            if (_render != null) { try { _render.Join(600); } catch { } _render = null; }
            CloseDevices();
            _level = 0f;
            _peak = 0f;
        }

        private void CloseDevices()
        {
            int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
            if (_inHeaders != null)
            {
                for (int i = 0; i < _inHeaders.Length; i++)
                {
                    if (_in != IntPtr.Zero) waveInUnprepareHeader(_in, _inHeaders[i], headerSize);
                    Marshal.FreeHGlobal(_inHeaders[i]);
                    Marshal.FreeHGlobal(_inBuffers[i]);
                }
            }
            if (_outHeaders != null)
            {
                for (int i = 0; i < _outHeaders.Length; i++)
                {
                    if (_out != IntPtr.Zero) waveOutUnprepareHeader(_out, _outHeaders[i], headerSize);
                    Marshal.FreeHGlobal(_outHeaders[i]);
                    Marshal.FreeHGlobal(_outBuffers[i]);
                }
            }
            _inHeaders = null; _inBuffers = null; _outHeaders = null; _outBuffers = null;
            if (_in != IntPtr.Zero) { try { waveInClose(_in); } catch { } _in = IntPtr.Zero; }
            if (_out != IntPtr.Zero) { try { waveOutClose(_out); } catch { } _out = IntPtr.Zero; }
            if (_inEvent != IntPtr.Zero) { CloseHandle(_inEvent); _inEvent = IntPtr.Zero; }
            if (_outEvent != IntPtr.Zero) { CloseHandle(_outEvent); _outEvent = IntPtr.Zero; }
        }

        public void Dispose()
        {
            Stop();
        }

        public static string SelfTest(int preset, int sharpness, int bass, int volume)
        {
            int rate = 48000;
            int[] frequencies = new int[] { 60, 120, 1000, 2600, 4300, 8000 };
            StringBuilder text = new StringBuilder();
            for (int f = 0; f < frequencies.Length; f++)
            {
                AudioChain chain = new AudioChain(rate, preset, sharpness, bass, volume);
                short[] data = new short[rate / 2 * 2];
                for (int i = 0; i < data.Length / 2; i++)
                {
                    short sample = (short)(Math.Sin(2.0 * Math.PI * frequencies[f] * i / rate) * 0.25 * 32767.0);
                    data[i * 2] = sample;
                    data[i * 2 + 1] = sample;
                }
                double sum = 0;
                double peak = 0;
                chain.Process(data, data.Length / 2, ref sum, ref peak);
                double outSum = 0;
                int tailFrames = data.Length / 4;
                for (int i = data.Length / 2 - tailFrames; i < data.Length / 2; i++)
                {
                    double l = data[i * 2] / 32768.0;
                    outSum += l * l;
                }
                double inRms = 0.25 / Math.Sqrt(2.0);
                double outRms = Math.Sqrt(outSum / tailFrames);
                double db = 20.0 * Math.Log10(Math.Max(0.000001, outRms / inRms));
                if (text.Length > 0) text.Append(" · ");
                text.Append(frequencies[f].ToString(CultureInfo.InvariantCulture));
                text.Append(" Гц ");
                text.Append(db.ToString("+0.0;-0.0", CultureInfo.InvariantCulture));
                text.Append(" дБ");
            }
            return text.ToString();
        }
    }
}
