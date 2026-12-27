using Pokemulator.Core.Emerald;
using static Pokemulator.Tests.FakeEmeraldRom;

namespace Pokemulator.Tests;

/// <summary>A short scripted playthrough: starter, a catch, a missed encounter, a death and a badge.</summary>
internal static class DemoGame
{
    private const uint Player = 0x1234ABCD;

    public static FakeEmeraldRom Create(bool randomised)
    {
        var rom = new FakeEmeraldRom(lowerCaseNames: randomised);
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
            .Walk(10, Littleroot)
            .GivePokeBalls(150)
            .Walk(160, Route101)
            .StartBattle(200, BattleTypes.None, wild)
            .SetParty(300, 1, caught)
            .EndBattle(300, BattleOutcome.Caught)
            .Walk(400, Route102)
            .StartBattle(450, BattleTypes.None, PokemonBytes.Make(3002, Player, Wurmple, "WURMPLE"))
            .EndBattle(550, BattleOutcome.Won)
            .StartBattle(650, BattleTypes.Trainer, PokemonBytes.Make(4003, 5, Zigzagoon, "ZIGZAGOON"))
            .SetHp(750, 1, 0)
            .EndBattle(850, BattleOutcome.Won)
            .SetBadges(900, 1);
    }
}
