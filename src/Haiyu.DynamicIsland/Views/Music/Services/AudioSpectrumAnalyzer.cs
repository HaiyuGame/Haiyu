using System.Runtime.InteropServices;
using Windows.Foundation;
using Windows.Media;
using WinRT;

namespace Haiyu.DynamicIsland.Views.Music.Services;

/// <summary>
/// 零每帧堆分配、Native AOT 安全的实时音频频谱分析器。
/// 使用预分配环形缓冲、Hann 窗函数、原地基-2 Cooley-Tukey FFT 与对数频带聚合。
/// </summary>
internal sealed class AudioSpectrumAnalyzer
{
    public const int FftSize = 1024;
    public const int BandCount = 32;

    private const float DbFloor = -56f;
    private const float MaxSmoothAttack = 0.28f;
    private const float MaxSmoothDecay = 0.015f;
    private const float EnergyThreshold = 0.002f;

    private static readonly Guid MemoryBufferByteAccessIid = new(
        "5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"
    );

    private readonly object _bandLock = new();
    private readonly float[] _sampleRing = new float[FftSize];
    private readonly float[] _hannWindow = new float[FftSize];
    private readonly Complex[] _fftBuffer = new Complex[FftSize];
    private readonly float[] _rawBands = new float[BandCount];
    private readonly float[] _bands = new float[BandCount];
    private readonly int[] _bandEdges = new int[BandCount + 1];

    private int _ringWriteIndex;
    private int _cachedSampleRate;
    private float _smoothedMax = 1e-3f;
    private bool _hasEnergy;

    public AudioSpectrumAnalyzer()
    {
        for (int i = 0; i < FftSize; i++)
        {
            _hannWindow[i] = 0.5f * (1f - MathF.Cos(2f * MathF.PI * i / (FftSize - 1)));
        }

        RebuildBandEdges(48000);
    }

    /// <summary>
    /// 从 <see cref="AudioFrame"/> 中读取 PCM 浮点采样并更新对数频带能量。
    /// </summary>
    public unsafe void ProcessFrame(AudioFrame frame, int channelCount, int sampleRate)
    {
        if (sampleRate > 0 && sampleRate != _cachedSampleRate)
        {
            RebuildBandEdges(sampleRate);
        }

        using var buffer = frame.LockBuffer(AudioBufferAccessMode.Read);
        using var reference = buffer.CreateReference();

        nint refAbi = 0;
        nint byteAccessAbi = 0;
        byte* dataPtr = null;
        uint capacityBytes = 0;

        try
        {
            refAbi = MarshalInterface<IMemoryBufferReference>.FromManaged(reference);
            if (refAbi == 0)
            {
                return;
            }

            Guid iid = MemoryBufferByteAccessIid;
            int hr = Marshal.QueryInterface(refAbi, in iid, out byteAccessAbi);
            if (hr < 0 || byteAccessAbi == 0)
            {
                return;
            }

            // IMemoryBufferByteAccess::GetBuffer 位于 COM 虚表第 3 槽（继承自 IUnknown）。
            nint* vtable = *(nint**)byteAccessAbi;
            hr = ((delegate* unmanaged[Stdcall]<nint, byte**, uint*, int>)vtable[3])(
                byteAccessAbi,
                &dataPtr,
                &capacityBytes
            );
            if (hr < 0 || dataPtr == null || capacityBytes < sizeof(float))
            {
                return;
            }

            int totalFloats = (int)(capacityBytes / sizeof(float));
            int channels = Math.Max(1, channelCount);
            int sampleFrames = totalFloats / channels;
            if (sampleFrames <= 0)
            {
                return;
            }

            ReadOnlySpan<float> pcm = new(dataPtr, totalFloats);
            int writeIdx = _ringWriteIndex;
            for (int i = 0; i < sampleFrames; i++)
            {
                int baseOffset = i * channels;
                float mono = channels >= 2
                    ? (pcm[baseOffset] + pcm[baseOffset + 1]) * 0.5f
                    : pcm[baseOffset];
                _sampleRing[writeIdx] = mono;
                writeIdx = (writeIdx + 1) & (FftSize - 1);
            }
            _ringWriteIndex = writeIdx;
        }
        finally
        {
            if (byteAccessAbi != 0)
            {
                Marshal.Release(byteAccessAbi);
            }
            if (refAbi != 0)
            {
                MarshalInterface<IMemoryBufferReference>.DisposeAbi(refAbi);
            }
        }

        // 将环形缓冲按时间顺序加 Hann 窗写入 FFT 工作数组。
        int readIdx = _ringWriteIndex;
        for (int i = 0; i < FftSize; i++)
        {
            float sample = _sampleRing[(readIdx + i) & (FftSize - 1)];
            _fftBuffer[i] = new Complex(sample * _hannWindow[i], 0.0);
        }

        RunFftInPlace(_fftBuffer);

        float frameMax = 0f;
        for (int b = 0; b < BandCount; b++)
        {
            int start = _bandEdges[b];
            int end = _bandEdges[b + 1];
            if (end <= start)
            {
                end = start + 1;
            }

            double sum = 0.0;
            for (int k = start; k < end; k++)
            {
                sum += _fftBuffer[k].Magnitude;
            }

            float avg = (float)(sum / (end - start));
            _rawBands[b] = avg;
            if (avg > frameMax)
            {
                frameMax = avg;
            }
        }

        float smoothMax = _smoothedMax;
        if (frameMax > smoothMax)
        {
            smoothMax += (frameMax - smoothMax) * MaxSmoothAttack;
        }
        else
        {
            smoothMax += (frameMax - smoothMax) * MaxSmoothDecay;
        }
        if (smoothMax < 1e-4f)
        {
            smoothMax = 1e-4f;
        }
        _smoothedMax = smoothMax;

        bool anyEnergy = false;
        lock (_bandLock)
        {
            for (int b = 0; b < BandCount; b++)
            {
                float ratio = _rawBands[b] / smoothMax;
                float normalized;
                if (ratio <= 1e-6f)
                {
                    normalized = 0f;
                }
                else
                {
                    float db = 20f * MathF.Log10(ratio);
                    if (db < DbFloor)
                    {
                        db = DbFloor;
                    }
                    normalized = Math.Clamp(1f - db / DbFloor, 0f, 1f);
                }

                _bands[b] = normalized;
                if (normalized > EnergyThreshold)
                {
                    anyEnergy = true;
                }
            }

            _hasEnergy = anyEnergy;
        }
    }

    /// <summary>
    /// 将当前频带快照拷贝到调用方缓冲，返回当前是否存在有效音频能量。
    /// </summary>
    public bool TryCopyBands(Span<float> destination)
    {
        if (destination.IsEmpty)
        {
            return false;
        }

        int count = Math.Min(destination.Length, BandCount);
        lock (_bandLock)
        {
            _bands.AsSpan(0, count).CopyTo(destination);
            return _hasEnergy;
        }
    }

    /// <summary>
    /// 清空历史采样与频带输出。
    /// </summary>
    public void Reset()
    {
        Array.Clear(_sampleRing);
        Array.Clear(_rawBands);
        _ringWriteIndex = 0;
        _smoothedMax = 1e-3f;

        lock (_bandLock)
        {
            Array.Clear(_bands);
            _hasEnergy = false;
        }
    }

    private void RebuildBandEdges(int sampleRate)
    {
        _cachedSampleRate = sampleRate;
        int maxBin = FftSize / 2 - 1;
        float binFreq = (float)sampleRate / FftSize;
        float minFreq = 50f;
        float maxFreq = Math.Min(14000f, sampleRate * 0.45f);
        if (maxFreq <= minFreq)
        {
            maxFreq = minFreq + 1000f;
        }

        double logRatio = Math.Log(maxFreq / minFreq);
        _bandEdges[0] = Math.Clamp((int)MathF.Floor(minFreq / binFreq), 1, maxBin);

        for (int i = 1; i <= BandCount; i++)
        {
            float freq = minFreq * (float)Math.Exp(logRatio * i / BandCount);
            int bin = Math.Clamp((int)MathF.Round(freq / binFreq), _bandEdges[i - 1] + 1, maxBin + 1);
            _bandEdges[i] = Math.Min(bin, maxBin + 1);
        }
    }

    private static void RunFftInPlace(Complex[] buffer)
    {
        int n = buffer.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1)
            {
                j ^= bit;
            }
            j ^= bit;

            if (i < j)
            {
                (buffer[i], buffer[j]) = (buffer[j], buffer[i]);
            }
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            double angle = -2.0 * Math.PI / len;
            Complex wlen = new(Math.Cos(angle), Math.Sin(angle));
            int halfLen = len >> 1;
            for (int i = 0; i < n; i += len)
            {
                Complex w = Complex.One;
                for (int j = 0; j < halfLen; j++)
                {
                    Complex u = buffer[i + j];
                    Complex v = buffer[i + j + halfLen] * w;
                    buffer[i + j] = u + v;
                    buffer[i + j + halfLen] = u - v;
                    w *= wlen;
                }
            }
        }
    }
}
