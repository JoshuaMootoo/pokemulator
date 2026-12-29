using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>
/// Makes the game itself refuse things, by changing a few instructions in the running copy. The ROM file is never
/// touched, and everything goes back to normal when a restriction ends.
/// </summary>
/// <remarks>
/// The instructions are found in the ROM by looking for what each function is known to do. If a function does not look
/// as expected, that restriction is reported as unavailable. Much of this code is only in memory during a battle, so
/// changes are made again each time the game loads it.
/// </remarks>
internal sealed class Gen4Enforcer : IRuleEnforcer
{
    private const int MaxLevel = 100;
    private const ushort DoNothing = 0x46C0; // mov r8, r8

    private readonly Gen4Reader _reader;
    private readonly LoadedCode? _gainExperience, _shouldLevelUp, _useBattleItem, _fillBattleBag, _canRepeatLastItem;
    private readonly LoadedCode[] _useItem;

    public Gen4Enforcer(IGameMemory memory, Gen4Reader reader, NdsRom rom)
    {
        _reader = reader;
        Gen4Layout layout = reader.Layout;
        _gainExperience = Find(layout.GainExperience, FindExperienceCheck);
        _shouldLevelUp = Find(layout.ShouldLevelUp, FindLevelUpChecks);
        LoadedCode?[] items = [.. layout.UseItem.Select(f => Find(f, FindItemLevelCheck))];
        _useItem = [.. items.OfType<LoadedCode>()];
        CanCapLevels = _gainExperience is not null && _shouldLevelUp is not null && _useItem.Length == items.Length;

        _useBattleItem = Find(layout.UseBattleItem, FindStorageChecks);
        _fillBattleBag = Find(layout.FillBattleBag, FindPocketCount);
        _canRepeatLastItem = Find(layout.CanRepeatLastItem, FindStart);

        LoadedCode? Find(GameFunction function, Func<ushort[], List<int>?> search)
        {
            (uint start, byte[] code) = function.Overlay is { } overlay ? rom.ReadOverlay(overlay) : (NdsRom.ProgramStart, reader.Program);
            int offset = (int)(function.Address - start);
            if (offset < 0 || offset + function.Size > code.Length)
                return null;
            var instructions = new ushort[function.Size / 2];
            for (int i = 0; i < instructions.Length; i++)
                instructions[i] = BitConverter.ToUInt16(code, offset + i * 2);
            return search(instructions) is { } places ? new LoadedCode(memory, function.Address, instructions, places) : null;
        }
    }

    public bool CanCapLevels { get; }
    public bool CanBlockPokeBalls => _useBattleItem is not null;
    public bool CanBlockBattleItems => _fillBattleBag is not null && _canRepeatLastItem is not null;

    public IReadOnlyList<string> Unavailable =>
    [
        .. CanCapLevels ? Array.Empty<string>() : ["the level cap"],
        .. CanBlockPokeBalls ? Array.Empty<string>() : ["one catch per area"],
        .. CanBlockBattleItems ? Array.Empty<string>() : ["no items in battle"],
    ];

    public void Apply(Restrictions wanted, GameSnapshot game)
    {
        byte cap = (byte)Math.Clamp(wanted.LevelCap, 1, MaxLevel);
        bool capped = CanCapLevels && cap < MaxLevel;

        // "Is it 100?" becomes "is it at or above the cap?".
        _gainExperience?.Set(capped, (place, code) => place == 0 ? WithNumber(code, cap) : (ushort)((code & 0x00FF) | (code >> 8 == 0xD0 ? 0xD200 : 0xD300)));
        // The Day Care asks this too, but it raises Pokemon outside of battle and is not the player's doing.
        _shouldLevelUp?.Set(capped && game.InBattle, (_, code) => WithNumber(code, cap));
        foreach (LoadedCode item in _useItem)
            item.Set(capped, (_, code) => WithNumber(code, cap));

        // The checks for a full party and full PC no longer get skipped over, so the game says there is no room.
        _useBattleItem?.Set(wanted.BlockPokeBalls, (_, _) => DoNothing);

        // Only the first of the bag's five kinds of battle item goes in, which is the Poke Balls.
        bool noItems = CanBlockBattleItems && wanted.BlockBattleItems;
        _fillBattleBag?.Set(noItems, (_, code) => WithNumber(code, 1));
        const ushort setR0ToZero = 0x2000, goBack = 0x4770; // movs r0, #0 and bx lr.
        _canRepeatLastItem?.Set(noItems, (place, _) => place == 0 ? setR0ToZero : goBack);

        if (wanted.ForceSetMode)
            _reader.UseSetMode();
        if (game.PlayerIsFree)
            _reader.KeepFainted(wanted.KeepFainted);
    }

    private static ushort WithNumber(ushort instruction, byte number) => (ushort)((instruction & 0xFF00) | number);

    /// <summary>Whether an instruction compares a register with a number.</summary>
    private static bool Compares(ushort instruction, int number) => (instruction & 0xF8FF) == (0x2800 | number);

    /// <summary>The one place that compares a level with exactly 100, and the branch after it.</summary>
    private static List<int>? FindExperienceCheck(ushort[] code)
    {
        List<int> found = [.. Enumerable.Range(0, code.Length - 1).Where(i => Compares(code[i], MaxLevel) && code[i + 1] >> 8 is 0xD0 or 0xD1)];
        return found.Count == 1 ? [found[0], found[0] + 1] : null;
    }

    /// <summary>Where the function takes 100 as the highest level: once for the most experience and once for the next level.</summary>
    private static List<int>? FindLevelUpChecks(ushort[] code)
    {
        List<int> found = [.. Enumerable.Range(0, code.Length).Where(i => code[i] == (0x2100 | MaxLevel) || Compares(code[i], MaxLevel))];
        return found.Count == 2 && code[found[0]] >> 8 == 0x21 && Compares(code[found[1]], MaxLevel) ? found : null;
    }

    /// <summary>The first comparison with 100 after the function asks for a Pokemon's level. Vitamins compare with 100 too.</summary>
    private static List<int>? FindItemLevelCheck(ushort[] code)
    {
        const ushort askForLevel = 0x21A1; // movs r1, #161
        const int reach = 48;
        int asked = Array.IndexOf(code, askForLevel);
        if (asked < 0)
            return null;
        int check = Array.FindIndex(code, asked, Math.Min(reach, code.Length - asked), c => Compares(c, MaxLevel));
        return check < 0 ? null : [check];
    }

    /// <summary>The branches that skip the "no room left" message, after checking for six in the party and for eighteen full boxes.</summary>
    private static List<int>? FindStorageChecks(ushort[] code)
    {
        const int partySize = 6, boxes = 18, reach = 16;
        List<int> full = [.. Enumerable.Range(0, code.Length - 1).Where(i => Compares(code[i], boxes) && code[i + 1] >> 8 == 0xD1)];
        if (full.Count != 1)
            return null;
        int party = Array.FindLastIndex(code, full[0], Math.Min(reach, full[0]), c => Compares(c, partySize));
        return party >= 0 && code[party + 1] >> 8 == 0xD1 ? [party + 1, full[0] + 1] : null;
    }

    private static List<int>? FindPocketCount(ushort[] code)
    {
        const int pockets = 5;
        int check = Array.FindIndex(code, c => Compares(c, pockets));
        return check >= 0 && check + 1 < code.Length && code[check + 1] >> 12 == 0xD ? [check] : null;
    }

    private static List<int>? FindStart(ushort[] code) => code.Length > 2 && code[0] >> 8 == 0xB5 ? [0, 1] : null; // push {..., lr}

    /// <summary>A function that may or may not be in memory at the moment, with the instructions in it to change.</summary>
    private sealed class LoadedCode(IGameMemory memory, uint address, ushort[] original, List<int> places)
    {
        private const int Sample = 32;

        /// <param name="change">Gives the new instruction for each place, from its position in the list and what it was.</param>
        public void Set(bool changed, Func<int, ushort, ushort> change)
        {
            if (!IsLoaded())
                return;
            for (int i = 0; i < places.Count; i++)
            {
                ushort was = original[places[i]], wanted = changed ? change(i, was) : was;
                uint at = address + (uint)places[i] * 2;
                if (memory.ReadU16(at) != wanted)
                    memory.Write(at, [(byte)wanted, (byte)(wanted >> 8)]);
            }
        }

        /// <summary>Other programs use the same memory in turn, so check that what is there is this function.</summary>
        private bool IsLoaded()
        {
            for (int i = 0; i < Math.Min(Sample, original.Length); i++)
            {
                if (!places.Contains(i) && memory.ReadU16(address + (uint)i * 2) != original[i])
                    return false;
            }
            return true;
        }
    }
}
