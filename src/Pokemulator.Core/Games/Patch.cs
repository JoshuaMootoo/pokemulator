using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Games;

/// <summary>A few bytes of the running copy of a game that can be changed and put back.</summary>
internal sealed class Patch
{
    private readonly IGameMemory _memory;
    private readonly uint _address;
    private readonly byte[] _original;
    private byte[] _current;

    public Patch(IGameMemory memory, uint address, int size)
    {
        _memory = memory;
        _address = address;
        _original = new byte[size];
        memory.Read(address, _original);
        _current = _original;
    }

    /// <summary>Returns null if what is there is not what is expected.</summary>
    public static Patch? Create(IGameMemory memory, uint address, byte[] expected)
    {
        var patch = new Patch(memory, address, expected.Length);
        return patch._original.AsSpan().SequenceEqual(expected) ? patch : null;
    }

    /// <summary>Applies a change, or with null puts the original back.</summary>
    public void Set(byte[]? changed)
    {
        byte[] wanted = changed ?? _original;
        if (wanted.AsSpan().SequenceEqual(_current))
            return;
        _memory.Write(_address, wanted);
        _current = wanted;
    }
}
