using System.Diagnostics;
using Pokemulator.Core.Emulation;
using SDL;
using static SDL.SDL3;

namespace Pokemulator.Desktop;

/// <summary>Plays the game's sound. Writes block while enough is waiting to be played, which keeps the game at the right speed.</summary>
internal sealed unsafe class AudioOutput : IAudioSink, IDisposable
{
    private const int BytesPerFrame = 4; // Two 16-bit channels.

    /// <summary>Rides out a slow picture or two without a noticeable delay.</summary>
    private const int MostWaiting = Emulator.SampleRate / 25 * BytesPerFrame;

    private static readonly TimeSpan GivesUpAfter = TimeSpan.FromMilliseconds(250);

    private readonly SDL_AudioStream* _stream;
    private long _next = Stopwatch.GetTimestamp();

    public AudioOutput()
    {
        var format = new SDL_AudioSpec { format = SDL_AUDIO_S16, channels = 2, freq = Emulator.SampleRate };
        // This follows the PC's default device when it changes, such as when headphones are plugged in.
        if (SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO))
            _stream = SDL_OpenAudioDeviceStream(SDL_AUDIO_DEVICE_DEFAULT_PLAYBACK, &format, null, 0);
        if (_stream is not null)
            SDL_ResumeAudioStreamDevice(_stream);
    }

    public bool Muted
    {
        set
        {
            if (_stream is not null)
                SDL_SetAudioStreamGain(_stream, value ? 0 : 1);
        }
    }

    public void Write(ReadOnlySpan<short> stereoSamples)
    {
        if (_stream is null)
        {
            WaitForClock(stereoSamples.Length / 2);
            return;
        }
        long start = Stopwatch.GetTimestamp();
        while (SDL_GetAudioStreamQueued(_stream) > MostWaiting)
        {
            if (Stopwatch.GetElapsedTime(start) > GivesUpAfter)
            {
                SDL_ClearAudioStream(_stream); // The device has stopped playing. Do not let sound pile up for its return.
                break;
            }
            SDL_DelayNS(500_000);
        }
        fixed (short* samples = stereoSamples)
            SDL_PutAudioStreamData(_stream, (nint)samples, stereoSamples.Length * sizeof(short));
    }

    public void Dispose()
    {
        if (_stream is not null)
            SDL_DestroyAudioStream(_stream);
        SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO);
    }

    /// <summary>Keeps the right speed on a PC with nothing to play sound on.</summary>
    private void WaitForClock(int frames)
    {
        long now = Stopwatch.GetTimestamp();
        // After a pause, carry on from now instead of rushing to catch up.
        _next = Math.Max(_next, now - Stopwatch.Frequency / 10) + frames * Stopwatch.Frequency / Emulator.SampleRate;
        if (_next > now)
            SDL_DelayPrecise((ulong)((_next - now) * 1_000_000_000 / Stopwatch.Frequency));
    }
}
