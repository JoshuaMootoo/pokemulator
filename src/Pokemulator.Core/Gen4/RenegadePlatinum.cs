using System.Security.Cryptography;
using Pokemulator.Core.Games;
using Pokemulator.Core.Nds;

namespace Pokemulator.Core.Gen4;

/// <summary>
/// Renegade Platinum, a hack by Drayano. It changes what is in Platinum's files and a few numbers in its code, but
/// leaves everything in the same places. Only the Pokemon that are given out or placed on maps differ for the tracker.
/// </summary>
internal static class RenegadePlatinum
{
    private const string TitleScreen = "demo/title/titledemo.narc";

    /// <summary>Its title screen in version 1.3.0, which none of its optional patches changes, and randomising does not either.</summary>
    private const string TitleScreenHash = "E01B1AD077BF6FF79619C2FDFF0FCDC014A4D82E11F7AC39D006623CD8C5B57B";

    private const string AfterDistortionWorld = "After the Distortion World", AfterChampion = "After the Champion";
    private const string Quiz = "From the interviewer, for the right answers and a battle";

    public static bool Is(NdsRom rom) =>
        rom.GameCode == Gen4Layout.Platinum.GameCode && rom.HasFile(TitleScreen)
        && Convert.ToHexString(SHA256.HashData(rom.ReadFile(TitleScreen))) == TitleScreenHash;

    public static Gen4Layout Layout { get; } = Gen4Layout.Platinum with
    {
        Title = "Pokemon Renegade Platinum",
        Scripted =
        [
            new(414, SpecialKind.Gift, "From your mother"),
            new(422, SpecialKind.Gift, "From Rowan's briefcase, the two you did not choose", Choice: null),
            new(29, SpecialKind.Egg, "One of these at random", Variable: 0x8004, Choice: null),
            new(6, SpecialKind.Gift, Quiz, Choice: null),
            new(48, SpecialKind.Gift, Quiz, Choice: null),
            new(64, SpecialKind.Gift, "From Steven"),
            new(428, SpecialKind.Gift, Quiz, Choice: null),
            new(65, SpecialKind.Egg, "From Cynthia"),
            new(75, SpecialKind.Gift, "After beating Jupiter"),
            new(130, SpecialKind.Gift, "From an old lady, for hearing her story"),
            new(293, SpecialKind.Egg, "From Riley"),
            new(370, SpecialKind.Egg),
            new(200, SpecialKind.OneOff, "Only on Fridays"),
            new(284, SpecialKind.OneOff),
            new(302, SpecialKind.OneOff, "In the painting with red eyes"),
            new(300, SpecialKind.OneOff, "In the television"),
            new(356, SpecialKind.OneOff, "At the Hallowed Tower"),
            new(203, SpecialKind.OneOff, "With the GS Ball from Celestic Town"),
            new(240, SpecialKind.OneOff, "With a Jigglypuff, after following the clues"),
            new(342, SpecialKind.OneOff, "After finding it in three other places"),
            new(582, SpecialKind.OneOff),
            new(313, SpecialKind.OneOff, AfterDistortionWorld),
            new(316, SpecialKind.OneOff, AfterDistortionWorld),
            new(319, SpecialKind.OneOff, AfterDistortionWorld),
            new(209, SpecialKind.OneOff, AfterDistortionWorld),
            new(200, SpecialKind.OneOff, AfterDistortionWorld, Skip: 1),
            new(245, SpecialKind.OneOff, AfterDistortionWorld, Skip: 1),
            new(354, SpecialKind.OneOff, AfterDistortionWorld),
            new(366, SpecialKind.OneOff, AfterDistortionWorld),
            new(373, SpecialKind.OneOff, AfterDistortionWorld),
            new(588, SpecialKind.OneOff, $"{AfterDistortionWorld}, with Relicanth and Wailord"),
            new(590, SpecialKind.OneOff, $"{AfterDistortionWorld}, with Relicanth and Wailord"),
            new(592, SpecialKind.OneOff, $"{AfterDistortionWorld}, with Relicanth and Wailord"),
            new(132, SpecialKind.OneOff, AfterChampion),
            new(172, SpecialKind.OneOff, $"{AfterChampion}, with the Jade Orb"),
            new(209, SpecialKind.OneOff, $"{AfterChampion}, with the Blue Orb", Skip: 3),
            new(263, SpecialKind.OneOff, $"{AfterChampion}, with the Red Orb"),
            new(259, SpecialKind.OneOff, $"{AfterChampion}, with the Odd Invitation"),
            new(467, SpecialKind.OneOff, $"{AfterChampion}, with the Silver Wing", Skip: 2),
            new(361, SpecialKind.OneOff, $"{AfterChampion}, with the Rainbow Wing"),
            new(584, SpecialKind.OneOff, $"{AfterChampion}, with the Adamant Orb"),
            new(585, SpecialKind.OneOff, $"{AfterChampion}, with the Lustrous Orb"),
            new(270, SpecialKind.OneOff, "If it was not caught in the Distortion World"),
            new(283, SpecialKind.OneOff, $"{AfterChampion}, with Regirock, Regice and Registeel"),
            new(261, SpecialKind.OneOff, AfterChampion),
            new(261, SpecialKind.OneOff, $"{AfterChampion}, with the Soul Dew", Skip: 1),
            new(261, SpecialKind.OneOff, $"{AfterChampion}, with the Soul Dew", Skip: 2),
            new(265, SpecialKind.OneOff, "After the story in Stark Mountain"),
            new(321, SpecialKind.OneOff, "With the Member Card, after Cresselia"),
            new(274, SpecialKind.OneOff, $"{AfterChampion}, with Oak's Letter"),
            new(510, SpecialKind.OneOff, $"{AfterChampion}, with the Azure Flute"),
        ],
        TradeMaps = [54, 76, 432, 499],
        Roaming = [],
        Sinnoh = Gen4Layout.Platinum.Sinnoh! with
        {
            HoneyTreesAreScripted = true,
            FeebasMap = null, // The usual rods find it anywhere on this map.
            TrophyGardenMap = null,
        },
    };
}
