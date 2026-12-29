using System.Runtime.InteropServices;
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

    private const int IfEqual = 0, IfNotEqual = 1;

    // Where the function that fills the battle bag asks which kinds an item is, after checking that there is one.
    private static readonly CodePattern AskPockets = new(0x8828 /* ldrh r0, [r5] */, 0x2800, CodePattern.Branch(IfEqual),
        0x8869 /* ldrh r1, [r5, #2] */, 0x2900, CodePattern.Branch(IfEqual), 0x6822, 0x210D /* movs r1, #pockets */, 0x68D2,
        CodePattern.Call, CodePattern.CallEnd, 0x1C07 /* adds r7, r0, #0 */);

    // An item that revives, but not by raising the level, only works on a Pokemon with no HP.
    private static readonly CodePattern CheckFainted = new(0x2119 /* movs r1, #raises level */, CodePattern.Call, CodePattern.CallEnd,
        0x2800, CodePattern.Branch(IfNotEqual), 0x2D00 /* cmp r5, #0 */, CodePattern.Branch(IfNotEqual));

    // Battles have their own copy of that rule. The number for HP differs by one between the games.
    private static readonly CodePattern CheckFaintedInBattle = new(new(0x21A2 /* movs r1, #hp */, 0xFFFE), 0x2200, CodePattern.Call, CodePattern.CallEnd,
        0x2800, CodePattern.Branch(IfNotEqual), 0x2001, 0x9008 /* str r0, [sp, #0x20] */);

    private readonly Gen4Reader _reader;
    private readonly LoadedCode? _gainExperience, _shouldLevelUp, _useBattleItem, _fillBattleBag, _revive, _reviveInBattle;
    private readonly LoadedCode[] _useItem;

    public Gen4Enforcer(IGameMemory memory, Gen4Reader reader, NdsRom rom)
    {
        _reader = reader;
        Gen4Layout layout = reader.Layout;
        _gainExperience = Find(layout.GainExperience, FindExperienceCheck);
        _shouldLevelUp = Find(layout.ShouldLevelUp, FindLevelUpChecks);
        LoadedCode?[] items = [.. layout.UseItem.Select(f => Find(f, code => FindItemLevelCheck(code, layout.LevelAttribute)))];
        _useItem = [.. items.OfType<LoadedCode>()];
        CanCapLevels = _gainExperience is not null && _shouldLevelUp is not null && _useItem.Length == items.Length;

        _useBattleItem = Find(layout.UseBattleItem, FindStorageChecks);
        _fillBattleBag = Find(layout.FillBattleBag, code => AskPockets.FindOnce(code) is { } at ? [at + 1, at + AskPockets.Length - 1] : null);
        _revive = Find(layout.UseItem[0], code => CheckFainted.FindOnce(code) is { } at ? [at + CheckFainted.Length - 1] : null);
        if (layout.GainExperience.Overlay is { } battleOverlay)
        {
            (uint address, byte[] code) = rom.ReadOverlay(battleOverlay);
            _reviveInBattle = CheckFaintedInBattle.Load(memory, address, MemoryMarshal.Cast<byte, ushort>(code), 5);
        }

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
    public bool CanBlockBattleItems => _fillBattleBag is not null;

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

        // An empty place in the bag has no item and none of it. Checking for one of the two leaves room to narrow down the kinds.
        BattlePockets allowed = CanBlockBattleItems ? wanted.AllowedPockets() : BattlePockets.All;
        _fillBattleBag?.Set(allowed != BattlePockets.All, (place, _) => place == 0
            ? (ushort)(0x2700 | (int)allowed)  // movs r7, #allowed
            : (ushort)0x4007);                 // ands r7, r0
        if (allowed != BattlePockets.All && game.InBattle)
            _reader.ForgetLastItem(allowed);

        // The game says it will not have any effect, and the item is not used up.
        _revive?.Set(wanted.RefuseRevival, (_, code) => CodePattern.Always(code));
        _reviveInBattle?.Set(wanted.RefuseRevival, (_, code) => CodePattern.Always(code));

        if (wanted.ForceSetMode)
            _reader.UseSetMode();
        if (game.PlayerIsFree || game.InBattle)
            _reader.KeepFainted(wanted.KeepFainted, game.InBattle);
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
    private static List<int>? FindItemLevelCheck(ushort[] code, byte levelAttribute)
    {
        const int reach = 48;
        int asked = Array.IndexOf(code, (ushort)(0x2100 | levelAttribute)); // movs r1, #level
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
}
