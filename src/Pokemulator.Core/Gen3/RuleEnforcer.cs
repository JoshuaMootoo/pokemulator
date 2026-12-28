using Pokemulator.Core.Emulation;

namespace Pokemulator.Core.Gen3;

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
/// Makes the game itself refuse things, by changing a few instructions in the running copy. The ROM file is never
/// touched, and everything goes back to normal when a restriction ends.
/// </summary>
/// <remarks>
/// The instructions are found by looking for what each function is known to do. If a function does not look as
/// expected, that restriction is reported as unavailable and nothing is changed.
/// </remarks>
internal sealed class RuleEnforcer
{
    private const int MaxLevel = 100;

    private readonly LevelCheck[] _levelChecks;

    // The Poke Ball function asks whether there is room for a catch. This makes the answer always no.
    private readonly Patch? _pokeBalls;

    // The start of each battle item function, replaced with a jump to where the Poke Ball function refuses.
    private readonly (Patch Patch, byte[] Refusal)[] _battleItems;

    // "The BOX is full." becomes "Against my rules", which is the same length.
    private readonly Patch? _message;

    private readonly OwnRulesSwitch? _ownRules;
    private readonly GameReader _reader;

    public RuleEnforcer(IGameMemory memory, GameReader reader)
    {
        _reader = reader;
        GameLayout layout = reader.Layout;
        if (layout.OwnRules is { } own)
        {
            _ownRules = new OwnRulesSwitch(memory, own);
            _levelChecks = [];
            _battleItems = [];
            CanCapLevels = _ownRules.CanCapLevels;
            return;
        }
        LevelCheck[]? experience = FindLevelChecks(memory, layout.GainExperience, count: 2);
        LevelCheck[]?[] items = [.. layout.UseItem.Select(f => FindLevelChecks(memory, f, count: 1))];
        CanCapLevels = experience is not null && items.All(i => i is not null);
        _levelChecks = CanCapLevels ? [.. experience!, .. items.SelectMany(i => i!)] : [];

        _message = Patch.Create(memory, layout.BoxFullMessage, Gen3Text.Encode("The BOX is full."));
        _battleItems = [];
        if (_message is null || FindStorageCheck(memory, layout) is not { } check)
            return;
        _pokeBalls = new Patch(memory, check, SayFull.Length);
        _battleItems = FindBattleItems(memory, layout, check) ?? [];
    }

    public bool CanCapLevels { get; }
    public bool CanBlockPokeBalls => _pokeBalls is not null || _ownRules is { CanBlockCatching: true };
    public bool CanBlockBattleItems => _battleItems.Length > 0;

    /// <summary>What this copy of the game cannot be made to refuse, described for the player.</summary>
    public IReadOnlyList<string> Unavailable =>
    [
        .. CanCapLevels ? Array.Empty<string>() : ["the level cap"],
        .. CanBlockPokeBalls ? Array.Empty<string>() : ["one catch per area"],
        .. CanBlockBattleItems ? Array.Empty<string>() : _ownRules is not null ? ["no items in wild battles"] : ["no items in battle"],
    ];

    public void Apply(Restrictions wanted, bool playerIsFree)
    {
        byte cap = (byte)Math.Clamp(wanted.LevelCap, 1, MaxLevel);
        _ownRules?.Apply(wanted, cap);
        foreach (LevelCheck check in _levelChecks)
            check.Patch.Set(cap < MaxLevel ? check.WithCap(cap) : null);

        _pokeBalls?.Set(wanted.BlockPokeBalls ? SayFull : null);
        bool showsMessage = (wanted.BlockPokeBalls && CanBlockPokeBalls) || (wanted.BlockBattleItems && CanBlockBattleItems);
        _message?.Set(showsMessage ? Gen3Text.Encode("Against my rules") : null);
        foreach ((Patch patch, byte[] refusal) in _battleItems)
            patch.Set(wanted.BlockBattleItems ? refusal : null);

        if (wanted.ForceSetMode)
            _reader.UseSetMode();
        if (playerIsFree)
            _reader.KeepFainted(wanted.KeepFainted);
    }

    /// <summary>Finds each place a function compares a level with 100, or null if there are not as many as expected.</summary>
    private static LevelCheck[]? FindLevelChecks(IGameMemory memory, CodeRange function, int count)
    {
        var found = new List<LevelCheck>();
        ushort[] code = ReadCode(memory, function);
        for (int i = 0; i < code.Length - 1; i++)
        {
            // "cmp rN, #100" then a branch taken when equal, or when not equal.
            if ((code[i] & 0xF8FF) == (0x2800 | MaxLevel) && code[i + 1] >> 8 is 0xD0 or 0xD1)
                found.Add(new LevelCheck(new Patch(memory, function.Address + (uint)i * 2, 4), code[i], code[i + 1]));
        }
        return found.Count == count ? [.. found] : null;
    }

    /// <summary>Finds where the Poke Ball function calls the one that checks for room.</summary>
    private static uint? FindStorageCheck(IGameMemory memory, GameLayout layout)
    {
        ushort[] code = ReadCode(memory, layout.UsePokeBall);
        for (int i = 0; i < code.Length - 1; i++)
        {
            uint address = layout.UsePokeBall.Address + (uint)i * 2;
            if (CallTarget(address, code[i], code[i + 1]) == layout.IsStorageFull)
                return address;
        }
        return null;
    }

    private static (Patch, byte[])[]? FindBattleItems(IGameMemory memory, GameLayout layout, uint storageCheck)
    {
        // Run the same opening instructions as the Poke Ball function, then join it just after it finds there is no room.
        int openingSize = (int)(storageCheck - layout.UsePokeBall.Address);
        ushort[] opening = ReadCode(memory, layout.UsePokeBall with { Size = openingSize });
        if (opening.Any(DependsOnPosition))
            return null;

        uint resume = storageCheck + (uint)SayFull.Length;
        var items = new List<(Patch, byte[])>();
        foreach (CodeRange function in layout.UseBattleItem)
        {
            uint jumpAddress = function.Address + (uint)openingSize + 2;
            int distance = (int)resume - (int)(jumpAddress + 4);
            if (openingSize + 4 > function.Size || distance is < -2048 or > 2046)
                return null;
            ushort[] refusal = [.. opening, SetR0ToOne, (ushort)(0xE000 | ((distance / 2) & 0x7FF))];
            items.Add((new Patch(memory, function.Address, refusal.Length * 2), ToBytes(refusal)));
        }
        return [.. items];
    }

    private const ushort SetR0ToOne = 0x2001; // movs r0, #1
    private const ushort DoNothing = 0x46C0; // mov r8, r8

    /// <summary>Takes the place of a call that returns whether storage is full.</summary>
    private static readonly byte[] SayFull = ToBytes([SetR0ToOne, DoNothing]);

    /// <summary>Whether an instruction would do something else if it were moved: loads relative to it, and branches.</summary>
    private static bool DependsOnPosition(ushort instruction) =>
        instruction >> 11 is 0b01001 or 0b10100 || instruction >> 12 is 0xD or 0xE or 0xF;

    /// <summary>Where a call goes, or null if the two halves are not a call.</summary>
    private static uint? CallTarget(uint address, ushort high, ushort low)
    {
        if (high >> 11 != 0b11110 || low >> 11 != 0b11111)
            return null;
        int offset = ((high & 0x7FF) << 21 >> 9) | ((low & 0x7FF) << 1);
        return (uint)(address + 4 + offset);
    }

    private static ushort[] ReadCode(IGameMemory memory, CodeRange function)
    {
        var code = new ushort[function.Size / 2];
        for (int i = 0; i < code.Length; i++)
            code[i] = memory.ReadU16(function.Address + (uint)i * 2);
        return code;
    }

    private static byte[] ToBytes(ushort[] code) => [.. code.SelectMany(c => new[] { (byte)c, (byte)(c >> 8) })];

    private sealed record LevelCheck(Patch Patch, ushort Compare, ushort Branch)
    {
        /// <summary>Turns "is 100" into "is at or above the cap", and "is not 100" into "is below the cap".</summary>
        public byte[] WithCap(byte cap)
        {
            const int branchIfEqual = 0xD0, branchIfNotLess = 0xDA, branchIfLess = 0xDB;
            int branch = Branch >> 8 == branchIfEqual ? branchIfNotLess : branchIfLess;
            return [cap, (byte)(Compare >> 8), (byte)Branch, (byte)branch];
        }
    }

    /// <summary>Uses the rules a game already has, in place of adding them to its code.</summary>
    private sealed class OwnRulesSwitch
    {
        private const ushort Return = 0x4770; // bx lr
        private const byte NoItems = 2;

        private readonly IGameMemory _memory;
        private readonly uint _itemSetting;
        private readonly Patch? _cap;
        private readonly Patch[] _capIsOff;
        private readonly Patch? _catching;
        private byte? _chosenItemSetting;

        public OwnRulesSwitch(IGameMemory memory, OwnRules rules)
        {
            _memory = memory;
            _itemSetting = rules.ItemsInTrainerBattles;
            _catching = Find(rules.CatchingIsBlocked);
            Patch?[] branches = [.. rules.CapIsOff.Select(Find)];
            _capIsOff = [.. branches.OfType<Patch>()];
            _cap = _capIsOff.Length == branches.Length ? Find(rules.LevelCap) : null;

            Patch? Find(KnownCode code) => Patch.Create(memory, code.Address, ToBytes(code.Expected));
        }

        public bool CanCapLevels => _cap is not null;
        public bool CanBlockCatching => _catching is not null;

        public void Apply(Restrictions wanted, byte cap)
        {
            if (_cap is not null)
            {
                bool capped = cap < MaxLevel;
                _cap.Set(capped ? ToBytes([(ushort)(0x2000 | cap), Return]) : null); // movs r0, #cap
                foreach (Patch branch in _capIsOff)
                    branch.Set(capped ? ToBytes([DoNothing]) : null);
            }
            _catching?.Set(wanted.BlockPokeBalls ? ToBytes([SetR0ToOne, Return]) : null);
            SetTrainerBattleItems(wanted.BlockBattleItems);
        }

        /// <summary>This one is a setting in the player's save, so it is put back to what they had.</summary>
        private void SetTrainerBattleItems(bool block)
        {
            byte current = _memory.ReadU8(_itemSetting);
            if (block && current != NoItems)
            {
                _chosenItemSetting = current;
                _memory.Write(_itemSetting, [NoItems]);
            }
            else if (!block && _chosenItemSetting is { } chosen)
            {
                if (current == NoItems)
                    _memory.Write(_itemSetting, [chosen]);
                _chosenItemSetting = null;
            }
        }
    }

    private sealed class Patch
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
}
