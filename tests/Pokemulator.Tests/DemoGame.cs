using Pokemulator.Core.Games;
using Pokemulator.Core.Gen3;
using static Pokemulator.Tests.FakeRom;

namespace Pokemulator.Tests;

/// <summary>A short scripted playthrough: starter, a catch, a missed encounter, a death and a badge.</summary>
internal static class DemoGame
{
    private const uint Player = 0x1234ABCD;

    public static FakeRom Create(bool randomised, GameLayout? layout = null)
    {
        var rom = new FakeRom(randomised, layout);
        int start = layout?.Family.FirstArea ?? 0;
        if (randomised)
            rom.SetEvolution(Mudkip, 0, Pikachu);

        byte[] starter = PokemonBytes.Make(1000, Player, Mudkip, "Muddy", level: 5);
        byte[] wild = PokemonBytes.Make(2001, Player, Poochyena, "POOCHYENA", level: 3, hp: 14, maxHp: 14);
        byte[] caught = PokemonBytes.Make(2001, Player, Poochyena, "Biter", level: 3, hp: 14, maxHp: 14);
        byte[] boxed = PokemonBytes.Make(77, Player, Bulbasaur, "Boxed");

        return rom
            .SetBox(10, 0, boxed)
            .SetParty(10, 0, starter)
            .LoadSave(10, Player, "JOSH")
            .Walk(10, start + Littleroot)
            .GivePokeBalls(150)
            .Walk(160, start + Route101)
            .StartBattle(200, BattleTypes.None, wild)
            .SetParty(300, 1, caught)
            .EndBattle(300, BattleOutcome.Caught)
            .Walk(400, start + Route102)
            .StartBattle(450, BattleTypes.None, PokemonBytes.Make(3002, Player, Wurmple, "WURMPLE"))
            .EndBattle(550, BattleOutcome.Won)
            .StartBattle(650, BattleTypes.Trainer, PokemonBytes.Make(4003, 5, Zigzagoon, "ZIGZAGOON"))
            .SetHp(750, 1, 0)
            .EndBattle(850, BattleOutcome.Won)
            .SetBadges(900, 1);
    }

    /// <summary>The same playthrough, which then ends in a whiteout.</summary>
    public static FakeRom CreateWhiteout()
    {
        FakeRom rom = Create(randomised: false);
        return rom
            .StartBattle(1000, BattleTypes.Trainer, PokemonBytes.Make(4004, 5, Zigzagoon, "ZIGZAGOON"))
            .SetHp(1050, 0, 0)
            .SetHp(1050, 1, 0)
            .EndBattle(1100, BattleOutcome.Lost)
            .SetHp(1160, 0, 20);
    }
}
