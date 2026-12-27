using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Emerald;

/// <summary>What the game should currently stop the player doing.</summary>
public sealed record Restrictions
{
    /// <summary>Pokemon at or above this level gain no experience and cannot eat Rare Candies.</summary>
    public int LevelCap { get; init; } = 100;
    public bool BlockPokeBalls { get; init; }
    public bool BlockBattleItems { get; init; }
    public bool ForceSetMode { get; init; }

    /// <summary>Party members to keep at 0 HP.</summary>
    public IReadOnlyCollection<string> KeepFainted { get; init; } = [];
}

/// <summary>
/// Makes Emerald itself refuse things, by changing a few instructions in the running copy of the game. The ROM file
/// is never touched, and everything goes back to normal when a restriction ends.
/// </summary>
internal sealed class RuleEnforcer
{
    // Each patch is only used if the original bytes are what we expect.

    // "cmp r0, #100" then a branch taken when equal or not. Becomes "at or above the cap".
    private readonly Patch _experience, _experienceAfterLevel, _rareCandy;

    // The Poke Ball item code checks for a full box. This always takes the "no room" path.
    private readonly Patch _pokeBalls;

    // Starts of the functions for each kind of battle item. These jump to the same refusal message.
    private readonly Patch[] _battleItems;

    // "The BOX is full." becomes "Against my rules", which is the same length.
    private readonly Patch _message;

    private readonly IGameMemory _memory;
    private readonly EmeraldReader _reader;

    public RuleEnforcer(IGameMemory memory, EmeraldReader reader)
    {
        _memory = memory;
        _reader = reader;
        _experience = new Patch(memory, 0x0804A5BE, [0x64, 0x28, 0x12, 0xD1]);
        _experienceAfterLevel = new Patch(memory, 0x0804A88E, [0x64, 0x28, 0x4B, 0xD0]);
        _rareCandy = new Patch(memory, 0x0806C17C, [0x64, 0x28, 0x24, 0xD0]);
        _pokeBalls = new Patch(memory, 0x080FE3A4, [0x14, 0xD1]);
        _message = new Patch(memory, 0x085E9125, Gen3Text.Encode("The BOX is full."));
        _battleItems = [.. BattleItemFunctions.Select(f => new Patch(memory, f.Address, f.Start))];
    }

    // Stat boosters, medicine, Sacred Ash, PP restorers, escape items and the Enigma Berry
    private static readonly (uint Address, byte[] Start)[] BattleItemFunctions =
    [
        (0x080FE4B8, [0x10, 0xB5, 0x00, 0x06, 0x04, 0x0E, 0x10, 0x49, 0x10, 0x48]),
        (0x080FE590, [0x00, 0xB5, 0x00, 0x06, 0x00, 0x0E, 0x03, 0x4A, 0x03, 0x49]),
        (0x080FE5AC, [0x00, 0xB5, 0x00, 0x06, 0x00, 0x0E, 0x03, 0x4A, 0x03, 0x49]),
        (0x080FE5C8, [0x00, 0xB5, 0x00, 0x06, 0x00, 0x0E, 0x03, 0x4A, 0x03, 0x49]),
        (0x080FE5E4, [0x10, 0xB5, 0x00, 0x06, 0x04, 0x0E, 0x0A, 0x48, 0x00, 0x68]),
        (0x080FE77C, [0x10, 0xB5, 0x00, 0x06, 0x04, 0x0E, 0x06, 0x48, 0x00, 0x88]),
    ];

    public void Apply(Restrictions wanted, bool playerIsFree)
    {
        byte cap = (byte)Math.Clamp(wanted.LevelCap, 1, 100);
        const byte branchIfLess = 0xDB, branchIfNotLess = 0xDA;
        _experience.Set(cap < 100, [cap, 0x28, 0x12, branchIfLess]);
        _experienceAfterLevel.Set(cap < 100, [cap, 0x28, 0x4B, branchIfNotLess]);
        _rareCandy.Set(cap < 100, [cap, 0x28, 0x24, branchIfNotLess]);

        _pokeBalls.Set(wanted.BlockPokeBalls, [0x14, 0xE0]);
        _message.Set(wanted.BlockPokeBalls || wanted.BlockBattleItems, Gen3Text.Encode("Against my rules"));
        for (int i = 0; i < _battleItems.Length; i++)
            _battleItems[i].Set(wanted.BlockBattleItems, RefusalCode(BattleItemFunctions[i].Address));

        if (wanted.ForceSetMode)
            _reader.UseSetMode();
        if (playerIsFree)
            _reader.KeepFainted(wanted.KeepFainted);
    }

    /// <summary>Sets up the registers as the Poke Ball function does, then jumps to where it shows its message.</summary>
    private static byte[] RefusalCode(uint address)
    {
        const uint showMessage = 0x080FE3D0;
        const int instructions = 5;
        int distance = (int)showMessage - (int)(address + (instructions - 1) * 2 + 4);
        ushort jump = (ushort)(0xE000 | ((distance / 2) & 0x7FF));
        return
        [
            0x30, 0xB5, // push {r4, r5, lr}
            0x00, 0x06, // lsls r0, r0, #24
            0x04, 0x0E, // lsrs r4, r0, #24
            0x25, 0x1C, // adds r5, r4, #0
            (byte)jump, (byte)(jump >> 8), // b showMessage
        ];
    }

    private sealed class Patch
    {
        private readonly IGameMemory _memory;
        private readonly uint _address;
        private readonly byte[] _original;
        private readonly bool _supported;
        private byte[] _current;

        public Patch(IGameMemory memory, uint address, byte[] original)
        {
            _memory = memory;
            _address = address;
            _original = _current = original;
            var found = new byte[original.Length];
            memory.Read(address, found);
            _supported = found.AsSpan().SequenceEqual(original);
        }

        public void Set(bool on, byte[] changed)
        {
            byte[] wanted = on ? changed : _original;
            if (!_supported || wanted.AsSpan().SequenceEqual(_current))
                return;
            _memory.Write(_address, wanted);
            _current = wanted;
        }
    }
}
