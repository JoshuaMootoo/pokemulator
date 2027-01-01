using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Sprites;

namespace Pokemulator.Core.Reports;

/// <summary>What the party list shows about one Pokemon.</summary>
/// <param name="LevelProgress">How far it is towards its next level, from 0 to 1, or null where that is not known.</param>
public sealed record PartyMember(string Key, string Name, int Level, int Hp, int MaxHp, bool IsDead, bool IsEgg, bool AtLevelCap, SpriteKey Sprite = default, double? LevelProgress = null,
    Condition Condition = Condition.None)
{
    /// <summary>How many a party has room for.</summary>
    public const int Most = 6;

    /// <summary>For people who have it read out to them.</summary>
    public string Spoken => $"{Name} level {Level}{(IsDead ? " dead" : $" {Hp} of {MaxHp} HP{(Condition.Name() is { } condition ? $" {condition.ToLowerInvariant()}" : "")}")}";

    public static List<PartyMember> ReadAll(GameSession session)
    {
        List<PartyMember> party = [];
        session.Synchronized(() =>
        {
            int cap = session.Latest is { } game ? session.Tracker?.CurrentCap(game)?.TopLevel ?? int.MaxValue : int.MaxValue;
            foreach (Pokemon pokemon in session.Latest?.Party ?? [])
            {
                bool dead = session.Tracker?.Run?.Find(pokemon.Key)?.IsDead ?? false;
                party.Add(new PartyMember(pokemon.Key, pokemon.IsEgg ? "Egg" : pokemon.Nickname, pokemon.Level, pokemon.Hp, pokemon.MaxHp, dead, pokemon.IsEgg, pokemon.Level >= cap, pokemon.Sprite,
                    session.LevelProgressOf(pokemon), dead || pokemon.IsEgg || pokemon.Hp == 0 ? Condition.None : pokemon.Condition));
            }
        });
        return party;
    }
}
