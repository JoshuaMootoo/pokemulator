using System.Numerics;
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
    private const int MaxLevel = 100, PokeBall = 4;
    private const int IfLower = 3, IfHigherOrSame = 2, IfEqual = 0, IfAtLeast = 10;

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

    // The loop that puts an item in each of the battle bag's four pockets that it belongs in.
    private static readonly CodePattern PocketsStart = new(0x9803 /* ldr r0, [sp, #0xc] */, 0x2300, 0x5C40, 0x4684);
    private static readonly CodePattern PocketsEnd = new(0x1C5B /* adds r3, r3, #1 */, 0x2B04, CodePattern.Branch(IfLower));

    private readonly Gen5Reader _reader;
    private readonly LoadedCode[] _levelChecks;
    private readonly LoadedCode? _fillBattleBag;
    private readonly byte _ballPocket;
    private bool _noItems;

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

        ReadOnlySpan<byte> pockets = rom.ReadArchive(layout.BattlePockets)[0];
        int ballPocket = pockets.Length > PokeBall ? BitOperations.TrailingZeroCount((uint)pockets[PokeBall]) : int.MaxValue;
        if (ballPocket < 4)
        {
            _ballPocket = (byte)ballPocket;
            (uint bagStart, ushort[] bag) = Load(layout.BattleBagOverlay);
            _fillBattleBag = FindPockets(bagStart, bag);
        }

        (uint, ushort[]) Load(int overlay)
        {
            (uint address, byte[] code) = rom.ReadOverlay(overlay);
            return (address, MemoryMarshal.Cast<byte, ushort>(code).ToArray());
        }

        LoadedCode? FindCheck(uint start, ushort[] code, (CodePattern Pattern, int Check) wanted)
        {
            int at = wanted.Pattern.FindIn(code);
            return at >= 0 && wanted.Pattern.FindIn(code, at + 1) < 0
                ? new LoadedCode(memory, start + (uint)at * 2, code[at..(at + wanted.Pattern.Length)], [wanted.Check]) : null;
        }

        LoadedCode? FindPockets(uint start, ushort[] code)
        {
            const int longest = 48;
            int first = PocketsStart.FindIn(code);
            if (first < 0 || PocketsStart.FindIn(code, first + 1) >= 0)
                return null;
            int last = PocketsEnd.FindIn(code, first);
            return last >= 0 && last - first <= longest
                ? new LoadedCode(memory, start + (uint)first * 2, code[first..(last + PocketsEnd.Length)], [1, last - first + 1]) : null;
        }
    }

    public bool CanCapLevels { get; }
    public bool CanBlockBattleItems => _fillBattleBag is not null;

    public IReadOnlyList<string> Unavailable =>
    [
        .. CanCapLevels ? Array.Empty<string>() : ["the level cap"],
        .. CanBlockBattleItems ? Array.Empty<string>() : ["no items in battle"],
        "refusing only some items",
    ];

    public void Apply(Restrictions wanted, GameSnapshot game)
    {
        byte cap = (byte)Math.Clamp(wanted.LevelCap, 1, MaxLevel);
        foreach (LoadedCode check in _levelChecks)
            check.Set(CanCapLevels && cap < MaxLevel, (_, code) => WithNumber(code, cap));

        _reader.BlockCatching(wanted.BlockPokeBalls);

        _noItems = CanBlockBattleItems && wanted.BlockBattleItems && wanted.BlockedItems == ItemKinds.All;
        if (_noItems && game.InBattle)
            _reader.ForgetLastItem();

        if (wanted.ForceSetMode)
            _reader.UseSetMode();
        if (game.PlayerIsFree)
            _reader.KeepFainted(wanted.KeepFainted);
    }

    /// <summary>Only the pocket with the Poke Balls gets filled. The game loads the code just two frames before it runs.</summary>
    public void OnFrame() =>
        _fillBattleBag?.Set(_noItems, (place, code) => WithNumber(code, place == 0 ? _ballPocket : (byte)(_ballPocket + 1)));

    private static ushort WithNumber(ushort instruction, byte number) => (ushort)((instruction & 0xFF00) | number);
}
