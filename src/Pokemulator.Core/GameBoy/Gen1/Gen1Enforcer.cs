using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using static Pokemulator.Core.GameBoy.CodeFinder;

namespace Pokemulator.Core.GameBoy.Gen1;

/// <summary>
/// Makes Red, Blue or Yellow refuse things, by changing the running copy of its code. The ROM file is never touched,
/// and everything goes back to normal when a restriction ends.
/// </summary>
internal sealed class Gen1Enforcer : IRuleEnforcer
{
    private const byte JumpAlways = 0xC3, JumpIfZero = 0xCA, JumpIfNoCarry = 0xD2, LoadD = 0x16, Compare = 0xFE, ShortJumpIfZero = 0x28, ShortJumpIfNoCarry = 0x30;
    private const int Items = 83;

    private readonly Gen1Reader _reader;
    private readonly LevelCap? _cap;
    private readonly ItemTable? _items;

    public Gen1Enforcer(IGameMemory memory, Gen1Reader reader)
    {
        _reader = reader;
        _cap = LevelCap.Create(memory, reader.Layout);
        _items = ItemTable.Create(memory, reader.Layout);
    }

    public IReadOnlyList<string> Unavailable =>
    [
        .. _cap is not null ? Array.Empty<string>() : ["the level cap"],
        .. _items is not null ? Array.Empty<string>() : ["one catch per area", "no items in battle"],
    ];

    public void Apply(Restrictions wanted, GameSnapshot game)
    {
        _cap?.Set(wanted.LevelCap);
        _items?.Set(blockBalls: game.InBattle && wanted.BlockPokeBalls, blockOthers: game.InBattle && wanted.BlockBattleItems, wanted.BlockedItems);
        if (wanted.ForceSetMode)
            _reader.UseSetMode();
        if (game.PlayerIsFree || game.InBattle)
            _reader.KeepFainted(wanted.KeepFainted);
    }

    private sealed class LevelCap
    {
        private const int HookSize = 19;

        private readonly Patch _check, _hook, _ceiling, _candy;
        private readonly uint _hookAddress, _continue, _skip;
        private readonly byte _candyDistance;

        private LevelCap(IGameMemory memory, uint check, uint hook, uint ceiling, uint candy)
        {
            _check = new Patch(memory, check, 3);
            _hook = new Patch(memory, hook, HookSize);
            _ceiling = new Patch(memory, ceiling, 2);
            _candy = new Patch(memory, candy, 4);
            _hookAddress = hook;
            _continue = check + 3;
            _skip = memory.ReadU16(check + 1);
            _candyDistance = memory.ReadU8(candy + 3);
        }

        public static LevelCap? Create(IGameMemory memory, Gen1Layout layout)
        {
            // Skips a party member that took no part: ld a,c / and a / pop hl / jp z, next
            uint? check = memory.FindOnly(layout.GainExperience, 0x40, 0x79, 0xA7, 0xE1, JumpIfZero, Any, Any);
            // Works out the most experience it could have, at level 100.
            uint? ceiling = memory.FindOnly(layout.GainExperience, 0x120, LoadD, Formulas.MaxLevel);
            // The Rare Candy looks at the level: ld a,[hl] / cp 100 / jr z, no effect
            uint? candy = memory.FindOnly(layout.UseVitamin, 0x500, 0x7E, Compare, Formulas.MaxLevel, ShortJumpIfZero, Any);
            return check is { } c && ceiling is { } e && candy is { } r && memory.FindRoom(layout.GainExperience, HookSize) is { } room
                ? new LevelCap(memory, c + 3, room, e, r + 1) : null;
        }

        public void Set(int level)
        {
            byte cap = (byte)Math.Clamp(level, 1, Formulas.MaxLevel);
            if (cap == Formulas.MaxLevel)
            {
                _check.Set(null);
                _hook.Set(null);
                _ceiling.Set(null);
                _candy.Set(null);
                return;
            }
            // Pokemon at or above the cap are passed over. The others stop at it.
            const byte pushHl = 0xE5, popHl = 0xE1, loadDe = 0x11, addHlDe = 0x19, loadAFromHl = 0x7E;
            const byte fromHpToLevel = 31; // HL is left pointing at the second byte of the HP.
            _hook.Set(
            [
                JumpIfZero, Low(_skip), High(_skip),
                pushHl, loadDe, fromHpToLevel, 0, addHlDe, loadAFromHl, popHl,
                Compare, cap, JumpIfNoCarry, Low(_skip), High(_skip),
                JumpAlways, Low(_continue), High(_continue), 0,
            ]);
            _check.Set([JumpAlways, Low(_hookAddress), High(_hookAddress)]);
            _ceiling.Set([LoadD, cap]);
            _candy.Set([Compare, cap, ShortJumpIfNoCarry, _candyDistance]);
        }
    }

    /// <summary>
    /// The list of what each item does. Swapping an entry for the game's own "This isn't the time to use that!" refuses
    /// the item without using it up. Only done in battle, since a potion is fine between them.
    /// </summary>
    private sealed class ItemTable
    {
        private readonly Patch _patch;
        private readonly byte[] _original = new byte[Items * 2];
        private readonly byte[] _refusal;

        private ItemTable(IGameMemory memory, Gen1Layout layout)
        {
            memory.Read(layout.UseItemTable, _original);
            _patch = new Patch(memory, layout.UseItemTable, _original.Length);
            _refusal = [Low(layout.UseItemNotTime), High(layout.UseItemNotTime)];
        }

        public static ItemTable? Create(IGameMemory memory, Gen1Layout layout)
        {
            const byte loadHl = 0x21, shortJump = 0x18;
            ushort ball = memory.ReadU16(layout.UseItemTable);
            bool looksRight = ball is >= 0x4000 and < 0x8000
                && Enumerable.Range(1, 3).All(i => memory.ReadU16(layout.UseItemTable + (uint)i * 2) == ball)
                && memory.ReadU8(layout.UseItemNotTime) == loadHl && memory.ReadU8(layout.UseItemNotTime + 3) == shortJump;
            return looksRight ? new ItemTable(memory, layout) : null;
        }

        public void Set(bool blockBalls, bool blockOthers, ItemKinds others)
        {
            if (!blockBalls && !blockOthers)
            {
                _patch.Set(null);
                return;
            }
            byte[] table = [.. _original];
            for (int item = 1; item <= Items; item++)
            {
                // These are what the Safari Zone's Bait and Rock count as.
                const int bait = 0x15, rock = 0x16;
                bool isBall = item is (>= 1 and <= 4) or 8;
                if (isBall ? blockBalls : blockOthers && item is not (bait or rock) && IsOneOf(others, item))
                    _refusal.CopyTo(table, (item - 1) * 2);
            }
            _patch.Set(table);
        }

        private static bool IsOneOf(ItemKinds kinds, int item) =>
            kinds == ItemKinds.All || (item is 0x2E or 0x37 or 0x3A or (>= 0x41 and <= 0x44)) == (kinds == ItemKinds.Boosters);
    }
}
