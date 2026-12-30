using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Sprites;

namespace Pokemulator.Core.Reports;

/// <summary>What the party list shows about one Pokemon.</summary>
public sealed record PartyMember(string Key, string Name, int Level, int Hp, int MaxHp, bool IsDead, bool IsEgg, bool AtLevelCap, SpriteKey Sprite = default)
{
    public static List<PartyMember> ReadAll(GameSession session)
    {
        List<PartyMember> party = [];
        session.Synchronized(() =>
        {
            int cap = session.Latest is { } game ? session.Tracker?.CurrentCap(game)?.TopLevel ?? int.MaxValue : int.MaxValue;
            foreach (Pokemon pokemon in session.Latest?.Party ?? [])
            {
                bool dead = session.Tracker?.Run?.Find(pokemon.Key)?.IsDead ?? false;
                party.Add(new PartyMember(pokemon.Key, pokemon.IsEgg ? "Egg" : pokemon.Nickname, pokemon.Level, pokemon.Hp, pokemon.MaxHp, dead, pokemon.IsEgg, pokemon.Level >= cap, pokemon.Sprite));
            }
        });
        return party;
    }
}
