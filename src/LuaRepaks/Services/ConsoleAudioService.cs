using System.Runtime.InteropServices;

namespace LuaToolsGui.Services;

public enum ConsoleSfx
{
    Intro,
    NavLeft,
    NavRight,
    ShelfLeft,
    ShelfRight,
    Confirm,
    Cancel,
    FavoriteOn,
    FavoriteOff,
    Surprise,
}

/// <summary>
/// Zero-dependency, polyphonic 44.1 kHz stereo procedural audio engine for Big Picture mode.
/// Synthesizes PlayStation 5 / Steam Deck-inspired warm glass UI chimes, spatial navigation ticks,
/// a cinematic boot chord, and an optional whisper-quiet breathing ambient pad streamed via Windows waveOut.
/// Safe no-op on systems without an audio output device.
/// </summary>
public sealed class ConsoleAudioService : IDisposable
{
    private const int SampleRate = 44100;
    private const int Channels = 2;
    private const int BufferFrames = 1024;
    private const int BufferCount = 4;
    private const uint WaveMapper = 0xFFFFFFFF;
    private const uint WhdrDone = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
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
    private struct WaveHdr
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

    [DllImport("winmm.dll")]
    private static extern uint waveOutOpen(out IntPtr hWaveOut, uint uDeviceID, ref WaveFormatEx lpFormat, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);

    [DllImport("winmm.dll")]
    private static extern uint waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);

    [DllImport("winmm.dll")]
    private static extern uint waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);

    [DllImport("winmm.dll")]
    private static extern uint waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);

    [DllImport("winmm.dll")]
    private static extern uint waveOutReset(IntPtr hWaveOut);

    [DllImport("winmm.dll")]
    private static extern uint waveOutClose(IntPtr hWaveOut);

    private struct ActiveVoice
    {
        public float[] Clip;
        public int Position;
        public float Gain;
        public bool Active;
    }

    private readonly object _gate = new();
    private readonly ActiveVoice[] _voices = new ActiveVoice[16];
    private readonly Dictionary<ConsoleSfx, float[]> _clips = new();
    private readonly float[] _ambientPad;

    private IntPtr _hWaveOut;
    private CancellationTokenSource? _cts;
    private Thread? _audioThread;
    private int _ambientPos;
    private float _ambientGain;
    private float _ambientTargetGain;
    private volatile bool _isMuted;
    private volatile bool _isAmbientEnabled = true;
    private volatile bool _isFocusPaused;

    public bool IsMuted
    {
        get => _isMuted;
        set => _isMuted = value;
    }

    public bool IsAmbientEnabled
    {
        get => _isAmbientEnabled;
        set => _isAmbientEnabled = value;
    }

    /// <summary>Automatically fades ambient sound &amp; silences UI SFX while a launched game owns foreground focus.</summary>
    public bool IsFocusPaused
    {
        get => _isFocusPaused;
        set => _isFocusPaused = value;
    }

    public ConsoleAudioService()
    {
        _clips[ConsoleSfx.Intro] = SynthesizeIntroChord();
        _clips[ConsoleSfx.NavLeft] = SynthesizeNavTick(pitchScale: 0.96f, pan: -0.24f);
        _clips[ConsoleSfx.NavRight] = SynthesizeNavTick(pitchScale: 1.04f, pan: 0.24f);
        _clips[ConsoleSfx.ShelfLeft] = SynthesizeShelfSwitch(ascending: false);
        _clips[ConsoleSfx.ShelfRight] = SynthesizeShelfSwitch(ascending: true);
        _clips[ConsoleSfx.Confirm] = SynthesizeConfirmChime();
        _clips[ConsoleSfx.Cancel] = SynthesizeCancelCue();
        _clips[ConsoleSfx.FavoriteOn] = SynthesizeFavoriteCue(on: true);
        _clips[ConsoleSfx.FavoriteOff] = SynthesizeFavoriteCue(on: false);
        _clips[ConsoleSfx.Surprise] = SynthesizeSurpriseArpeggio();
        _ambientPad = SynthesizeAmbientPadLoop();
    }

    public void StartSession()
    {
        lock (_gate)
        {
            _ambientTargetGain = _isAmbientEnabled ? 0.22f : 0f;
            if (_audioThread is not null) return;

            var fmt = new WaveFormatEx
            {
                wFormatTag = 1, // PCM
                nChannels = Channels,
                nSamplesPerSec = SampleRate,
                wBitsPerSample = 16,
                nBlockAlign = Channels * 2,
                nAvgBytesPerSec = SampleRate * Channels * 2,
                cbSize = 0,
            };

            try
            {
                if (waveOutOpen(out _hWaveOut, WaveMapper, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0)
                {
                    _hWaveOut = IntPtr.Zero;
                    return;
                }
            }
            catch
            {
                _hWaveOut = IntPtr.Zero;
                return;
            }

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _audioThread = new Thread(() => AudioPumpLoop(token))
            {
                Name = "LuaRepaks.ConsoleAudio",
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
            };
            _audioThread.Start();
        }
    }

    public void StopSession()
    {
        Thread? thread;
        CancellationTokenSource? cts;
        lock (_gate)
        {
            _ambientTargetGain = 0f;
            thread = _audioThread;
            cts = _cts;
            _audioThread = null;
            _cts = null;
            Array.Clear(_voices);
        }

        cts?.Cancel();
        if (thread is not null && thread.IsAlive)
            thread.Join(400);
        cts?.Dispose();
    }

    public void Play(ConsoleSfx sfx, float gain = 0.85f)
    {
        if (_isMuted || _isFocusPaused) return;
        if (!_clips.TryGetValue(sfx, out var clip)) return;

        lock (_gate)
        {
            // Find free slot or steal the furthest-along voice
            int slot = -1;
            int maxPos = -1;
            int stealIdx = 0;
            for (int i = 0; i < _voices.Length; i++)
            {
                if (!_voices[i].Active) { slot = i; break; }
                if (_voices[i].Position > maxPos) { maxPos = _voices[i].Position; stealIdx = i; }
            }
            if (slot < 0) slot = stealIdx;

            _voices[slot] = new ActiveVoice
            {
                Clip = clip,
                Position = 0,
                Gain = gain,
                Active = true,
            };
        }
    }

    public void Dispose() => StopSession();

    private void AudioPumpLoop(CancellationToken ct)
    {
        short[][] pcmBuffers = new short[BufferCount][];
        GCHandle[] pins = new GCHandle[BufferCount];
        IntPtr[] hdrPtrs = new IntPtr[BufferCount];
        float[] mixBuf = new float[BufferFrames * Channels];
        uint hdrSize = (uint)Marshal.SizeOf<WaveHdr>();
        int flagsOffset = (int)Marshal.OffsetOf<WaveHdr>(nameof(WaveHdr.dwFlags));

        try
        {
            for (int i = 0; i < BufferCount; i++)
            {
                pcmBuffers[i] = new short[BufferFrames * Channels];
                pins[i] = GCHandle.Alloc(pcmBuffers[i], GCHandleType.Pinned);
                hdrPtrs[i] = Marshal.AllocHGlobal((int)hdrSize);
                var hdr = new WaveHdr
                {
                    lpData = pins[i].AddrOfPinnedObject(),
                    dwBufferLength = (uint)(BufferFrames * Channels * sizeof(short)),
                };
                Marshal.StructureToPtr(hdr, hdrPtrs[i], fDeleteOld: false);
                waveOutPrepareHeader(_hWaveOut, hdrPtrs[i], hdrSize);
                FillAndSubmit(mixBuf, pcmBuffers[i], hdrPtrs[i], flagsOffset, hdrSize);
            }

            while (!ct.IsCancellationRequested)
            {
                bool submitted = false;
                for (int i = 0; i < BufferCount; i++)
                {
                    uint flags = (uint)Marshal.ReadInt32(hdrPtrs[i], flagsOffset);
                    if ((flags & WhdrDone) != 0)
                    {
                        FillAndSubmit(mixBuf, pcmBuffers[i], hdrPtrs[i], flagsOffset, hdrSize);
                        submitted = true;
                    }
                }
                if (!submitted) Thread.Sleep(5);
            }
        }
        catch { /* safe shutdown */ }
        finally
        {
            try { waveOutReset(_hWaveOut); } catch { }
            for (int i = 0; i < BufferCount; i++)
            {
                if (hdrPtrs[i] != IntPtr.Zero)
                {
                    try { waveOutUnprepareHeader(_hWaveOut, hdrPtrs[i], hdrSize); } catch { }
                    Marshal.FreeHGlobal(hdrPtrs[i]);
                    hdrPtrs[i] = IntPtr.Zero;
                }
                if (pins[i].IsAllocated) pins[i].Free();
            }
            try { waveOutClose(_hWaveOut); } catch { }
            _hWaveOut = IntPtr.Zero;
        }
    }

    private void FillAndSubmit(float[] mix, short[] pcm, IntPtr hdrPtr, int flagsOffset, uint hdrSize)
    {
        Array.Clear(mix);
        bool silenced = _isMuted || _isFocusPaused;
        float targetAmb = (!silenced && _isAmbientEnabled) ? _ambientTargetGain : 0f;

        // 1. Mix whisper-quiet breathing PS5 ambient pad with smooth gain slewing
        int ambLen = _ambientPad.Length;
        for (int f = 0; f < BufferFrames; f++)
        {
            _ambientGain += (targetAmb - _ambientGain) * 0.00045f;
            if (_ambientGain > 0.0002f)
            {
                mix[f * 2] += _ambientPad[_ambientPos] * _ambientGain;
                mix[f * 2 + 1] += _ambientPad[_ambientPos + 1] * _ambientGain;
            }
            _ambientPos += 2;
            if (_ambientPos >= ambLen) _ambientPos = 0;
        }

        // 2. Mix all active polyphonic UI chime voices
        if (!silenced)
        {
            lock (_gate)
            {
                for (int v = 0; v < _voices.Length; v++)
                {
                    if (!_voices[v].Active) continue;
                    var clip = _voices[v].Clip;
                    int pos = _voices[v].Position;
                    float g = _voices[v].Gain;
                    int remaining = clip.Length - pos;
                    int toCopy = Math.Min(remaining, mix.Length);

                    for (int s = 0; s < toCopy; s++)
                        mix[s] += clip[pos + s] * g;

                    pos += toCopy;
                    if (pos >= clip.Length) _voices[v].Active = false;
                    else _voices[v].Position = pos;
                }
            }
        }

        // 3. Soft-clip master bus & convert to 16-bit PCM
        for (int s = 0; s < mix.Length; s++)
        {
            float limited = MathF.Tanh(mix[s]);
            pcm[s] = (short)Math.Clamp((int)(limited * 32000f), short.MinValue, short.MaxValue);
        }

        uint curFlags = (uint)Marshal.ReadInt32(hdrPtr, flagsOffset);
        Marshal.WriteInt32(hdrPtr, flagsOffset, (int)(curFlags & ~WhdrDone));
        waveOutWrite(_hWaveOut, hdrPtr, hdrSize);
    }

    // ═══════════════════════════════════════════════════════════════════
    // PROCEDURAL PLAYSTATION-STYLE SOUND SYNTHESIZERS (pure math, stereo)
    // ═══════════════════════════════════════════════════════════════════

    /// <summary>Warm, tactile PlayStation 5 navigation micro-pop with gentle harmonic sheen &amp; stereo pan.</summary>
    internal static float[] SynthesizeNavTick(float pitchScale, float pan)
    {
        int frames = (int)(SampleRate * 0.075f);
        float[] buf = new float[frames * 2];
        float gainL = MathF.Sqrt(0.5f * (1f - pan));
        float gainR = MathF.Sqrt(0.5f * (1f + pan));

        float f0 = 510f * pitchScale;
        float f1 = 765f * pitchScale;

        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)SampleRate;
            float env = MathF.Min(1f, t / 0.0025f) * MathF.Exp(-t * 54f);
            float body = MathF.Sin(2f * MathF.PI * (f0 + 95f * MathF.Exp(-t * 90f)) * t) * 0.65f;
            float glass = MathF.Sin(2f * MathF.PI * f1 * t) * MathF.Exp(-t * 75f) * 0.28f;
            float sample = (body + glass) * env * 0.34f;
            buf[i * 2] = sample * gainL;
            buf[i * 2 + 1] = sample * gainR;
        }
        return buf;
    }

    /// <summary>Silky two-note glassy tab switch cue (LB / RB).</summary>
    internal static float[] SynthesizeShelfSwitch(bool ascending)
    {
        int frames = (int)(SampleRate * 0.24f);
        float[] buf = new float[frames * 2];
        float[] notes = ascending ? [440f, 659.25f] : [587.33f, 440f];
        float[] delays = [0f, 0.042f];
        float[] pans = ascending ? [-0.28f, 0.28f] : [0.28f, -0.28f];

        for (int n = 0; n < notes.Length; n++)
            AddGlassTone(buf, notes[n], delays[n], decayRate: 18f, amp: 0.24f, pan: pans[n]);

        ApplySoftStereoDelay(buf, delayMs: 38, feedback: 0.24f);
        return buf;
    }

    /// <summary>Rewarding PlayStation-style cascading major-9th confirmation chord (A / Play).</summary>
    internal static float[] SynthesizeConfirmChime()
    {
        int frames = (int)(SampleRate * 0.65f);
        float[] buf = new float[frames * 2];
        // E4, B4, F#5, G#5 lush major-9th cascade
        float[] notes = [329.63f, 493.88f, 739.99f, 830.61f];
        float[] delays = [0f, 0.028f, 0.058f, 0.090f];
        float[] pans = [-0.25f, 0.18f, -0.15f, 0.28f];

        for (int n = 0; n < notes.Length; n++)
            AddGlassTone(buf, notes[n], delays[n], decayRate: 6.8f, amp: 0.22f, pan: pans[n]);

        ApplySoftStereoDelay(buf, delayMs: 72, feedback: 0.32f);
        return buf;
    }

    /// <summary>Soft velvet descending back/exit cue (B / Esc).</summary>
    internal static float[] SynthesizeCancelCue()
    {
        int frames = (int)(SampleRate * 0.26f);
        float[] buf = new float[frames * 2];
        AddGlassTone(buf, 493.88f, 0f, decayRate: 19f, amp: 0.20f, pan: 0.15f);
        AddGlassTone(buf, 329.63f, 0.048f, decayRate: 15f, amp: 0.22f, pan: -0.15f);
        return buf;
    }

    /// <summary>Sparkling star chime when pinning/unpinning favorites (Y).</summary>
    internal static float[] SynthesizeFavoriteCue(bool on)
    {
        int frames = (int)(SampleRate * 0.48f);
        float[] buf = new float[frames * 2];
        float[] notes = on ? [523.25f, 659.25f, 783.99f, 1046.50f] : [659.25f, 493.88f];
        for (int n = 0; n < notes.Length; n++)
            AddGlassTone(buf, notes[n], n * 0.036f, decayRate: 9.5f, amp: 0.20f, pan: (n % 2 == 0 ? -0.25f : 0.25f));
        ApplySoftStereoDelay(buf, delayMs: 55, feedback: 0.28f);
        return buf;
    }

    /// <summary>Dreamy rapid harp shimmer arpeggio for Surprise Me.</summary>
    internal static float[] SynthesizeSurpriseArpeggio()
    {
        int frames = (int)(SampleRate * 0.72f);
        float[] buf = new float[frames * 2];
        float[] notes = [392.00f, 493.88f, 587.33f, 739.99f, 987.77f, 1174.66f];
        for (int n = 0; n < notes.Length; n++)
            AddGlassTone(buf, notes[n], n * 0.032f, decayRate: 7.2f, amp: 0.16f, pan: -0.4f + n * 0.16f);
        ApplySoftStereoDelay(buf, delayMs: 65, feedback: 0.34f);
        return buf;
    }

    /// <summary>
    /// Cinematic ~2.6s console boot chime synchronized to the procedural LuaRepaks vector logo assembly:
    /// deep obsidian sub-bass bloom + shimmering emerald glass fifths &amp; major-9th harmonic tail.
    /// </summary>
    internal static float[] SynthesizeIntroChord()
    {
        int frames = (int)(SampleRate * 2.65f);
        float[] buf = new float[frames * 2];

        // 1. Deep warm sub-bass swell (C2 + G2) blooming cleanly from 0.05s to 1.6s
        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)SampleRate;
            float swell = MathF.Min(1f, t / 0.45f) * MathF.Exp(-MathF.Max(0f, t - 0.55f) * 1.65f);
            float sub = MathF.Sin(2f * MathF.PI * 65.41f * t) * 0.36f
                      + MathF.Sin(2f * MathF.PI * 98.00f * t) * 0.20f
                      + MathF.Sin(2f * MathF.PI * 130.81f * t) * 0.14f;
            float s = sub * swell * 0.48f;
            buf[i * 2] += s;
            buf[i * 2 + 1] += s;
        }

        // 2. Shimmering PlayStation-inspired glass chime bloom timed to cube lock-in (0.35s – 1.15s)
        (float freq, float delay, float pan, float amp)[] notes =
        [
            (261.63f, 0.20f, -0.35f, 0.20f), // C4
            (392.00f, 0.38f,  0.32f, 0.22f), // G4
            (493.88f, 0.56f, -0.25f, 0.20f), // B4
            (587.33f, 0.74f,  0.28f, 0.22f), // D5
            (659.25f, 0.92f, -0.18f, 0.24f), // E5 (cube lock-in!)
            (987.77f, 1.05f,  0.36f, 0.16f), // B5 (sparkle halo)
            (1318.51f, 1.12f, -0.32f, 0.10f),// E6 (celestial shimmer)
        ];

        foreach (var (freq, delay, pan, amp) in notes)
            AddGlassTone(buf, freq, delay, decayRate: 1.85f, amp: amp, pan: pan);

        ApplySoftStereoDelay(buf, delayMs: 118, feedback: 0.38f);
        ApplySoftStereoDelay(buf, delayMs: 173, feedback: 0.26f);
        return buf;
    }

    /// <summary>Seamless 12-second looping PlayStation-style warm breathing ambient pad.</summary>
    internal static float[] SynthesizeAmbientPadLoop()
    {
        const float seconds = 12.0f;
        int frames = (int)(SampleRate * seconds);
        float[] buf = new float[frames * 2];

        // Exact integer cycle counts over 12s so loop splice is mathematically click-free!
        float[] baseFreqs = [65.41f, 130.81f, 196.00f, 246.94f, 293.66f, 329.63f];
        float[] exactFreqs = baseFreqs.Select(f => MathF.Round(f * seconds) / seconds).ToArray();
        float[] pans = [0f, -0.25f, 0.25f, -0.45f, 0.45f, 0.15f];

        for (int i = 0; i < frames; i++)
        {
            float t = i / (float)SampleRate;
            float lfoA = 0.65f + 0.35f * MathF.Sin(2f * MathF.PI * (1f / seconds) * t);
            float lfoB = 0.65f + 0.35f * MathF.Cos(2f * MathF.PI * (2f / seconds) * t);

            float sumL = 0f, sumR = 0f;
            for (int k = 0; k < exactFreqs.Length; k++)
            {
                float mod = (k % 2 == 0) ? lfoA : lfoB;
                float amp = (k == 0 ? 0.20f : 0.11f) * mod;
                float val = MathF.Sin(2f * MathF.PI * exactFreqs[k] * t) * amp;
                float p = pans[k];
                sumL += val * MathF.Sqrt(0.5f * (1f - p));
                sumR += val * MathF.Sqrt(0.5f * (1f + p));
            }
            buf[i * 2] = sumL * 0.45f;
            buf[i * 2 + 1] = sumR * 0.45f;
        }
        return buf;
    }

    private static void AddGlassTone(float[] buf, float freq, float delaySec, float decayRate, float amp, float pan)
    {
        int startFrame = (int)(delaySec * SampleRate);
        int totalFrames = buf.Length / 2;
        float gL = MathF.Sqrt(0.5f * (1f - pan));
        float gR = MathF.Sqrt(0.5f * (1f + pan));

        for (int i = startFrame; i < totalFrames; i++)
        {
            float t = (i - startFrame) / (float)SampleRate;
            float attack = MathF.Min(1f, t / 0.008f);
            float env = attack * MathF.Exp(-t * decayRate);
            if (env < 0.0005f && t > 0.02f) break;

            // Pure sine fundamental + subtle airy octave overtone + slight bell fifth shimmer
            float s = MathF.Sin(2f * MathF.PI * freq * t) * 0.72f
                    + MathF.Sin(2f * MathF.PI * freq * 2f * t) * 0.20f * MathF.Exp(-t * decayRate * 1.4f)
                    + MathF.Sin(2f * MathF.PI * freq * 3f * t) * 0.08f * MathF.Exp(-t * decayRate * 2.2f);

            float v = s * env * amp;
            buf[i * 2] += v * gL;
            buf[i * 2 + 1] += v * gR;
        }
    }

    private static void ApplySoftStereoDelay(float[] buf, int delayMs, float feedback)
    {
        int delayFrames = (int)(SampleRate * (delayMs / 1000f));
        int totalFrames = buf.Length / 2;
        for (int i = delayFrames; i < totalFrames; i++)
        {
            // Ping-pong cross-channel reflection for spacious PlayStation acoustics
            buf[i * 2] += buf[(i - delayFrames) * 2 + 1] * feedback;
            buf[i * 2 + 1] += buf[(i - delayFrames) * 2] * feedback;
        }
    }
}
