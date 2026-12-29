using System.Runtime.InteropServices;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen5;

/// <summary>
/// Makes the game itself refuse things, by changing a few instructions in the running copy. The ROM file is never
/// touched, and everything goes back to normal when a restriction ends.
/// </summary>
/// <remarks>
/// The instructions are found in the ROM by what they do, because each version has them somewhere else. If they are
/// not there exactly once, that restriction is reported as unavailable. The code comes and goes in memory, so changes
/// are made again each time the game loads it.
/// </remarks>
internal sealed class Gen5Enforcer : IRuleEnforcer
{
    private const int MaxLevel = 100, PokeBall = 4, XAttack = 57;
    private const int IfLower = 3, IfHigherOrSame = 2, IfEqual = 0, IfNotEqual = 1, IfAtLeast = 10;

    // Each of these has one comparison with level 100. The number is its position.
    private static readonly (CodePattern Pattern, int Check) GainExperience =
        (new(0x7E2A /* ldrb r2, [r5, #0x18] */, 0x1C0E, 0x2A64, CodePattern.Branch(IfLower)), 2);
    private static readonly (CodePattern Pattern, int Check) ShareExperience =
        (new(0x210F /* movs r1, #level */, 0x1C04, CodePattern.Call, CodePattern.CallEnd, 0x2864, CodePattern.Branch(IfAtLeast)), 4);
    private static readonly (CodePattern Pattern, int Check) CanUseCandy =
        (new(0x219E /* movs r1, #level */, 0x2200, CodePattern.Call, CodePattern.CallEnd, 0x2864, CodePattern.Branch(IfHigherOrSame)), 4);
    private static readonly (CodePattern Pattern, int Check) UseCandy =
        (new(0x211C /* movs r1, #raises level */, CodePattern.Call, CodePattern.CallEnd, 0x2800, CodePattern.Branch(IfEqual),
            0x9816 /* ldr r0, [sp, #0x58] */, 0x2864, CodePattern.Branch(IfAtLeast)), 6);

    // An item that revives, but not by raising the level, only works on a Pokemon with no HP.
    private static readonly (CodePattern Pattern, int Check) Revive =
        (new(0x211C /* movs r1, #raises level */, CodePattern.Call, CodePattern.CallEnd, 0x2800, CodePattern.Branch(IfNotEqual),
            0x2D00 /* cmp r5, #0 */, CodePattern.Branch(IfNotEqual)), 6);

    // Battles have their own copy of that rule.
    private static readonly (CodePattern Pattern, int Check) ReviveInBattle =
        (new(0x9200, CodePattern.Call, CodePattern.CallEnd, 0x2800 /* cmp r0, #0 */, CodePattern.Branch(IfEqual), 0x1C28,
            CodePattern.Call, CodePattern.CallEnd, 0x1C07, 0x1C30, 0x212C, 0x1C3A), 4);

    // Where the function that fills the battle bag looks up which kinds an item is, after checking that there is one.
    private static readonly CodePattern AskPockets = new(0x8811 /* ldrh r1, [r2] */, 0x2900, CodePattern.Branch(IfEqual),
        0x8850 /* ldrh r0, [r2, #2] */, 0x2800, CodePattern.Branch(IfEqual), 0x9803 /* ldr r0, [sp, #0xc] */, 0x2300, 0x5C40, 0x4684);

    private readonly Gen5Reader _reader;
    private readonly LoadedCode[] _levelChecks;
    private readonly LoadedCode? _fillBattleBag, _revive, _reviveInBattle;
    private readonly byte[] _pockets;
    private BattlePockets _allowed = BattlePockets.All;

    public Gen5Enforcer(IGameMemory memory, Gen5Reader reader, NdsRom rom)
    {
        _reader = reader;
        Gen5Layout layout = reader.Layout;
        (uint battleStart, ushort[] battle) = Load(layout.BattleOverlay);
        (uint itemStart, ushort[] items) = Load(layout.ItemOverlay);
        LoadedCode?[] checks =
        [
            FindCheck(battleStart, battle, GainExperience), FindCheck(battleStart, battle, ShareExperience),
            FindCheck(itemStart, items, CanUseCandy), FindCheck(itemStart, items, UseCandy),
        ];
        _levelChecks = [.. checks.OfType<LoadedCode>()];
        CanCapLevels = _levelChecks.Length == checks.Length;

        _revive = FindCheck(itemStart, items, Revive);
        _reviveInBattle = FindCheck(battleStart, battle, ReviveInBattle);

        _pockets = rom.ReadArchive(layout.BattlePockets)[0].ToArray();
        if (PocketsOf(PokeBall) == BattlePockets.PokeBalls && PocketsOf(XAttack) == BattlePockets.Boosters)
        {
            (uint bagStart, ushort[] bag) = Load(layout.BattleBagOverlay);
            if (AskPockets.FindOnce(bag) is { } at)
                _fillBattleBag = new LoadedCode(memory, bagStart + (uint)at * 2, bag[at..(at + 2 * AskPockets.Length)], [.. Enumerable.Range(0, AskPockets.Length)]);
        }

        (uint, ushort[]) Load(int overlay)
        {
            (uint address, byte[] code) = rom.ReadOverlay(overlay);
            return (address, MemoryMarshal.Cast<byte, ushort>(code).ToArray());
        }

        LoadedCode? FindCheck(uint start, ushort[] code, (CodePattern Pattern, int Check) wanted) => wanted.Pattern.Load(memory, start, code, wanted.Check);
    }

    public bool CanCapLevels { get; }
    public bool CanBlockBattleItems => _fillBattleBag is not null;

    public IReadOnlyList<string> Unavailable =>
    [
        .. CanCapLevels ? Array.Empty<string>() : ["the level cap"],
        .. CanBlockBattleItems ? Array.Empty<string>() : ["no items in battle"],
    ];

    public void Apply(Restrictions wanted, GameSnapshot game)
    {
        byte cap = (byte)Math.Clamp(wanted.LevelCap, 1, MaxLevel);
        foreach (LoadedCode check in _levelChecks)
            check.Set(CanCapLevels && cap < MaxLevel, (_, code) => WithNumber(code, cap));

        _reader.BlockCatching(wanted.BlockPokeBalls);

        _allowed = CanBlockBattleItems ? wanted.AllowedPockets() : BattlePockets.All;
        if (_allowed != BattlePockets.All && game.InBattle)
            _reader.ForgetLastItem(item => (PocketsOf(item) & _allowed) == 0);

        // The game says it will not have any effect, and the item is not used up.
        _revive?.Set(wanted.RefuseRevival, (_, code) => CodePattern.Always(code));
        _reviveInBattle?.Set(wanted.RefuseRevival, (_, code) => CodePattern.Always(code));

        if (wanted.ForceSetMode)
            _reader.UseSetMode();
        if (game.PlayerIsFree)
            _reader.KeepFainted(wanted.KeepFainted);
    }

    /// <summary>Narrows down the kinds of item that go in the battle bag. The game loads the code just two frames before it runs.</summary>
    /// <remarks>An empty place in the bag has no item and none of it. Checking for one of the two leaves room for the rest.</remarks>
    public void OnFrame() => _fillBattleBag?.Set(_allowed != BattlePockets.All, (place, code) => place switch
    {
        0 => 0x8850, // ldrh r0, [r2, #2]
        1 => 0x2800, // cmp r0, #0
        3 => 0x8811, // ldrh r1, [r2]
        4 => 0x9803, // ldr r0, [sp, #0xc]
        5 => 0x5C40, // ldrb r0, [r0, r1]
        6 => (ushort)(0x2300 | (int)_allowed), // movs r3, #allowed
        7 => 0x4018, // ands r0, r3
        8 => 0x2300, // movs r3, #0
        _ => code,
    });

    private BattlePockets PocketsOf(int item) => item < _pockets.Length ? (BattlePockets)_pockets[item] : 0;

    private static ushort WithNumber(ushort instruction, byte number) => (ushort)((instruction & 0xFF00) | number);
}
