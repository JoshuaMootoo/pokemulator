using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using static Pokemulator.Core.GameBoy.CodeFinder;

namespace Pokemulator.Core.GameBoy.Gen2;

/// <summary>
/// Makes Gold, Silver or Crystal refuse things, by changing the running copy of its code. The ROM file is never touched,
/// and everything goes back to normal when a restriction ends.
/// </summary>
internal sealed class Gen2Enforcer : IRuleEnforcer
{
    private const byte JumpAlways = 0xC3, JumpIfZero = 0xCA, JumpIfNoCarry = 0xD2, LoadD = 0x16, Compare = 0xFE, Return = 0xC9, LoadHl = 0x21, ShortJump = 0x18;

    private readonly Gen2Reader _reader;
    private readonly LevelCap? _cap;
    private readonly ItemTable? _items;

    public Gen2Enforcer(IGameMemory memory, Gen2Reader reader)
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
        private const int HookSize = 16;

        private readonly Patch _check, _hook, _ceiling, _barCeiling, _candy;
        private readonly uint _hookAddress, _continue, _skip;

        private LevelCap(IGameMemory memory, uint check, uint hook, uint ceiling, uint barCeiling, uint candy)
        {
            _check = new Patch(memory, check, 3);
            _hook = new Patch(memory, hook, HookSize);
            _ceiling = new Patch(memory, ceiling, 2);
            _barCeiling = new Patch(memory, barCeiling, 2);
            _candy = new Patch(memory, candy, 2);
            _hookAddress = hook;
            _continue = check + 3;
            _skip = memory.ReadU16(check + 1);
        }

        public static LevelCap? Create(IGameMemory memory, Gen2Layout layout)
        {
            // Skips a party member that took no part: ld a,c / and a / pop bc / jp z, next
            uint? check = memory.FindOnly(layout.GainExperience, 0x60, 0x79, 0xA7, 0xC1, JumpIfZero, Any, Any);
            // Works out the most experience it could have, at level 100. The moving bar does the same.
            uint? ceiling = memory.FindOnly(layout.GainExperience, 0x160, LoadD, Formulas.MaxLevel);
            uint? barCeiling = memory.FindOnly(layout.AnimateExperience, 0x80, LoadD, Formulas.MaxLevel);
            // The Rare Candy looks at the level: ld a,[hl] / cp 100 / jp nc, no effect
            uint? candy = memory.FindOnly(layout.UseRareCandy, 0x20, 0x7E, Compare, Formulas.MaxLevel, JumpIfNoCarry, Any, Any);
            return check is { } c && ceiling is { } e && barCeiling is { } b && candy is { } r && memory.FindRoom(layout.GainExperience, HookSize) is { } room
                ? new LevelCap(memory, c + 3, room, e, b, r + 1) : null;
        }

        public void Set(int level)
        {
            byte cap = (byte)Math.Clamp(level, 1, Formulas.MaxLevel);
            if (cap == Formulas.MaxLevel)
            {
                foreach (Patch patch in new[] { _check, _hook, _ceiling, _barCeiling, _candy })
                    patch.Set(null);
                return;
            }
            // Pokemon at or above the cap are passed over. The others stop at it. BC points at the one in question.
            const byte addHlBc = 0x09, loadAFromHl = 0x7E;
            _hook.Set(
            [
                JumpIfZero, Low(_skip), High(_skip),
                LoadHl, (byte)PokemonShape.Gen2.Level, 0, addHlBc, loadAFromHl,
                Compare, cap, JumpIfNoCarry, Low(_skip), High(_skip),
                JumpAlways, Low(_continue), High(_continue),
            ]);
            _check.Set([JumpAlways, Low(_hookAddress), High(_hookAddress)]);
            _ceiling.Set([LoadD, cap]);
            _barCeiling.Set([LoadD, cap]);
            _candy.Set([Compare, cap]);
        }
    }

    /// <summary>
    /// The list of what each item does. Swapping entries makes the game say "This isn't the time to use that!" and keep the
    /// item. Only done in battle, since a potion is fine between them.
    /// </summary>
    private sealed class ItemTable
    {
        private const int Items = 0xB3, RoutineSize = 5;

        private readonly Patch _patch, _routine;
        private readonly byte[] _original = new byte[Items * 2];
        private readonly byte[] _refuse, _refuseAloud, _refusal;
        private readonly bool[] _needsMessage;

        private ItemTable(IGameMemory memory, Gen2Layout layout, uint table, uint room, ushort worked)
        {
            // Items used on a party member go back to the bag without a word. After the others, the bag says it itself.
            const int attributeSize = 7, menus = 6, battleMenu = 0xF, chooseFromParty = 5;
            _needsMessage = [.. Enumerable.Range(0, Items).Select(i =>
                (memory.ReadU8(layout.ItemAttributes + (uint)(i * attributeSize) + menus) & battleMenu) == chooseFromParty)];
            _refuseAloud = [Low(layout.UseItemNotTime), High(layout.UseItemNotTime)];
            memory.Read(table, _original);
            _patch = new Patch(memory, table, _original.Length);
            _routine = new Patch(memory, room, RoutineSize);
            _refuse = [Low(room), High(room)];
            const byte clearA = 0xAF, storeA = 0xEA;
            _refusal = [clearA, storeA, Low(worked), High(worked), Return];
        }

        public static ItemTable? Create(IGameMemory memory, Gen2Layout layout)
        {
            // ld a,1 / ld [worked],a and then ld a,[item] / dec a / ld hl, table / rst jump / ret, with the table straight after.
            uint? worked = memory.FindOnly(layout.UseItem, 0x20, 0x3E, 1, 0xEA, Any, Any);
            uint? jump = memory.FindOnly(layout.UseItem, 0x20, 0x3D, LoadHl, Any, Any, Any, Return);
            if (worked is not { } w || jump is not { } j || memory.FindRoom(layout.UseItem, RoutineSize) is not { } room)
                return null;
            uint table = memory.ReadPointer(j + 2);
            const int masterBall = 1, ultraBall = 2, pokeBall = 5;
            ushort ball = memory.ReadU16(table + (masterBall - 1) * 2);
            bool looksRight = table == j + 6 && ball is >= 0x4000 and < 0x8000
                && memory.ReadU16(table + (ultraBall - 1) * 2) == ball && memory.ReadU16(table + (pokeBall - 1) * 2) == ball
                && memory.ReadU8(layout.UseItemNotTime) == LoadHl && memory.ReadU8(layout.UseItemNotTime + 3) == ShortJump;
            return looksRight ? new ItemTable(memory, layout, table, room, memory.ReadU16(w + 3)) : null;
        }

        public void Set(bool blockBalls, bool blockOthers, ItemKinds others)
        {
            if (!blockBalls && !blockOthers)
            {
                _patch.Set(null);
                _routine.Set(null);
                return;
            }
            byte[] table = [.. _original];
            for (int item = 1; item <= Items; item++)
            {
                if (IsBall(item) ? blockBalls : blockOthers && IsOneOf(others, item))
                    (_needsMessage[item - 1] ? _refuseAloud : _refuse).CopyTo(table, (item - 1) * 2);
            }
            _routine.Set(_refusal);
            _patch.Set(table);
        }

        private static bool IsBall(int item) => item is 0x01 or 0x02 or 0x04 or 0x05 or 0x9D or 0x9F or 0xA0 or 0xA1 or 0xA4 or 0xA5 or 0xA6 or 0xB1;

        private static bool IsOneOf(ItemKinds kinds, int item) =>
            kinds == ItemKinds.All || (item is 0x21 or 0x29 or 0x2C or 0x31 or (>= 0x33 and <= 0x35)) == (kinds == ItemKinds.Boosters);
    }
}
