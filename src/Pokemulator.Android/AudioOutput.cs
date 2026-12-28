using Android.Media;
using Pokemulator.Core.Emulation;

namespace Pokemulator.Android;

/// <summary>Plays the game's sound. Writes block while the buffer is full, which keeps the game at the right speed.</summary>
internal sealed class AudioOutput : IAudioSink, IDisposable
{
    private const double FramesPerSecond = 59.7; // Near enough the same on every Game Boy.

    private readonly AudioTrack _track;
    private short[] _buffer = [];

    public AudioOutput()
    {
        int minimum = AudioTrack.GetMinBufferSize(Emulator.SampleRate, ChannelOut.Stereo, Encoding.Pcm16bit);
        // Three frames is enough to ride out a slow one without a noticeable delay.
        int threeFrames = (int)(Emulator.SampleRate / FramesPerSecond * 3) * 4;
        _track = new AudioTrack.Builder()
            .SetAudioAttributes(new AudioAttributes.Builder()
                .SetUsage(AudioUsageKind.Game)!
                .SetContentType(AudioContentType.Music)!
                .Build()!)
            .SetAudioFormat(new AudioFormat.Builder()
                .SetSampleRate(Emulator.SampleRate)!
                .SetChannelMask(ChannelOut.Stereo)
                .SetEncoding(Encoding.Pcm16bit)!
                .Build()!)
            .SetBufferSizeInBytes(Math.Max(minimum, threeFrames))
            .SetPerformanceMode(AudioTrackPerformanceMode.LowLatency)
            .Build();
        _track.Play();
    }

    public bool Muted
    {
        set => _track.SetVolume(value ? 0 : 1);
    }

    public void Write(ReadOnlySpan<short> stereoSamples)
    {
        if (_buffer.Length < stereoSamples.Length)
            _buffer = new short[stereoSamples.Length];
        stereoSamples.CopyTo(_buffer);
        int written = _track.Write(_buffer, 0, stereoSamples.Length, WriteMode.Blocking);
        if (written < stereoSamples.Length)
            Thread.Sleep(16); // The audio device went away. Keep roughly the right speed without it.
    }

    public void Dispose()
    {
        _track.Release();
        _track.Dispose();
    }
}
