using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Gen3;

/// <summary>
/// The Pokemon that Unbound's scripts hand over or set up a battle with, and the tables its engine uses for swarms and raids.
/// Found by following every script on every map. Battles where the game itself forbids catching are left out.
/// </summary>
internal static class UnboundSpecials
{
    public const uint Swarms = 0x08A7DA12;
    public const int SwarmCount = 24;

    /// <summary>A row for each area, which has a list of Pokemon for each number of stars.</summary>
    public const uint Raids = 0x08A516EC;
    public const int FirstRaidArea = 87, RaidStars = 7;
    public const uint RaidLevels = 0x08A6B0F8;

    private const string OneOfThree = "One of three, from Professor Log", NotChosen = "One of the two you did not start with";
    private const string Badges = "One of three, with more as you earn badges", Fossil = "Revived from its fossil", Prize = "A prize";
    private const string Mission = "For finishing a mission", Ring = "Through the ring in the air", OnceChampion = "Once you are the Champion";

    /// <summary>The areas of the trades in the order of the game's table. Those in the middle are two choices of one trade.</summary>
    private static readonly int[] TradeAreas = [90, 92, 95, 96, 121, 121, 146];

    /// <param name="Command">The script command that gives the Pokemon or sets the battle, with its species and level.</param>
    private sealed record Special(int Area, SpecialKind Kind, uint Command, string? Note = null)
    {
        /// <summary>The command that picks the species, where one script hands over any of several.</summary>
        public uint SpeciesFrom { get; init; }

        /// <summary>For the few that are picked by code and not by a script.</summary>
        public int Species { get; init; }

        public ScriptedPokemon Place => new(
            Species != 0 ? 0 : SpeciesFrom != 0 ? SpeciesFrom + 3 : Command + 1, Kind == SpecialKind.Egg ? 0 : Command + 3, Species);

        public IEnumerable<(uint Address, byte Command)> Commands
        {
            get
            {
                const byte setVariable = 0x16, givePokemon = 0x79, giveEgg = 0x7A, setWildBattle = 0xB6;
                yield return (Command, Kind switch { SpecialKind.OneOff => setWildBattle, SpecialKind.Egg => giveEgg, _ => givePokemon });
                if (SpeciesFrom != 0)
                    yield return (SpeciesFrom, setVariable);
            }
        }
    }

    /// <summary>What should be at every address used here.</summary>
    internal static IEnumerable<(uint Address, byte Command)> Commands => All.SelectMany(s => s.Commands);

    /// <summary>Adds them all, unless this is a version of Unbound that keeps its scripts elsewhere.</summary>
    public static GameLayout AddTo(GameLayout layout, IGameMemory memory) =>
        !Commands.All(c => memory.ReadU8(c.Address) == c.Command) ? layout : layout with
        {
            Family = layout.Family with
            {
                Gifts = [.. All.Select(s => new GameFamily.Gift(s.Area, s.Kind, s.Note))],
                TradeAreas = TradeAreas,
            },
            Gifts = [.. All.Select(s => s.Place)],
            HasSwarmsAndRaids = true,
        };

    private static readonly Special[] All =
    [
        // Frozen Heights
        new(88, SpecialKind.Starter, 0x09E6E77A, OneOfThree) { SpeciesFrom = 0x09E6E73A }, // Larvitar
        new(88, SpecialKind.Starter, 0x09E6E77A, OneOfThree) { SpeciesFrom = 0x09E6E74E }, // Gible
        new(88, SpecialKind.Starter, 0x09E6E77A, OneOfThree) { SpeciesFrom = 0x09E6E744 }, // Beldum
        new(88, SpecialKind.Gift, 0x09E7A00F), // Magearna
        new(88, SpecialKind.OneOff, 0x09E6E15D), // Articuno
        // Dresco Town
        new(90, SpecialKind.Gift, 0x09EB045C, "Built from the cells you find, and can be taken apart") { SpeciesFrom = 0x09EB0457 }, // Zygarde
        // Crater Town
        new(91, SpecialKind.OneOff, 0x09E5AF39, Ring), // Celesteela
        new(91, SpecialKind.OneOff, 0x09E5B2AD), // Jirachi
        new(91, SpecialKind.OneOff, 0x09E5B4ED), // Clefairy
        // Blizzard City
        new(92, SpecialKind.Egg, 0x09EACB67), // Vulpix
        new(92, SpecialKind.OneOff, 0x09EACDE5), // Crabminble
        // Fallshore City
        new(94, SpecialKind.Gift, 0x09E6B80A, Mission), // Garbodor
        new(94, SpecialKind.Gift, 0x09E6B9A0, Mission), // Mew
        new(94, SpecialKind.Egg, 0x09E6A69B), // Togepi
        new(94, SpecialKind.OneOff, 0x09E7436B), // Lombre
        // Epidimy Town
        new(95, SpecialKind.Egg, 0x09EAE4EE), // Elekid
        // Tarmigan Town
        new(96, SpecialKind.OneOff, 0x09E51BF9), // Arceus
        new(96, SpecialKind.OneOff, 0x09EAB0AE), // Uxie
        // Dehara City
        new(98, SpecialKind.Gift, 0x09E6361E, Badges) { Species = 440 }, // Turtwig
        new(98, SpecialKind.Gift, 0x09E6361E, Badges) { Species = 443 }, // Chimchar
        new(98, SpecialKind.Gift, 0x09E6361E, Badges) { Species = 446 }, // Piplup
        new(98, SpecialKind.OneOff, 0x09E62C83), // Sandygast
        new(98, SpecialKind.OneOff, 0x09E75999), // Voltorb
        new(98, SpecialKind.OneOff, 0x09E759F4), // Electrode
        // Route 4
        new(99, SpecialKind.OneOff, 0x09E87D73, Ring), // Buzzwole
        // Route 2
        new(102, SpecialKind.Gift, 0x09E87053, "For beating everyone on Challenge Road"), // Litleo
        new(102, SpecialKind.OneOff, 0x09E86EF3), // Binacle
        new(102, SpecialKind.OneOff, 0x09E87107, Ring), // Tapu Fini
        // Route 3
        new(103, SpecialKind.OneOff, 0x09E87639), // Sandygast
        // Ruins of Void
        new(104, SpecialKind.Egg, 0x09E99348), // Manaphy
        new(104, SpecialKind.OneOff, 0x09E8BD25), // Suicune
        new(104, SpecialKind.OneOff, 0x09E8CB9B, Ring), // Lugia
        new(104, SpecialKind.OneOff, 0x09E8CC34, Ring), // Ho-Oh
        // Route 5
        new(105, SpecialKind.Gift, 0x09E8802F, Badges) { Species = 548 }, // Snivy
        new(105, SpecialKind.Gift, 0x09E8802F, Badges) { Species = 551 }, // Tepig
        new(105, SpecialKind.Gift, 0x09E8802F, Badges) { Species = 554 }, // Oshawott
        // Route 7
        new(107, SpecialKind.OneOff, 0x09E887FA, Ring), // Stakataka
        // Route 9
        new(109, SpecialKind.OneOff, 0x09E8918E, Ring), // Tapu Bulu
        // Route 11
        new(111, SpecialKind.OneOff, 0x09E835DD, Ring), // Tapu Koko
        // Route 12
        new(112, SpecialKind.Gift, 0x09E843D2, "In the bag"), // Cosmog
        new(112, SpecialKind.OneOff, 0x09E84481, Ring), // Solgaleo
        new(112, SpecialKind.OneOff, 0x09E8451D, Ring), // Lunala
        // Route 13
        new(113, SpecialKind.OneOff, 0x09E848D1), // Deoxys
        // Route 14
        new(114, SpecialKind.OneOff, 0x09E9917B, Ring), // Nihilego
        // Route 16
        new(116, SpecialKind.OneOff, 0x09E8561A), // Kecleon
        // Route 17
        new(117, SpecialKind.OneOff, 0x09E85C8A, Ring), // Tapu Lele
        new(117, SpecialKind.OneOff, 0x09E85DED), // Shellder
        new(117, SpecialKind.OneOff, 0x09E99581), // Sharpedo
        new(117, SpecialKind.OneOff, 0x09EAEBF4), // Keldeo
        // Route 18
        new(118, SpecialKind.OneOff, 0x09EAB167), // Azelf
        // Seaport City
        new(119, SpecialKind.Gift, 0x09E8E7A9, Badges) { Species = 939 }, // Rowlet
        new(119, SpecialKind.Gift, 0x09E8E7A9, Badges) { Species = 942 }, // Litten
        new(119, SpecialKind.Gift, 0x09E8E7A9, Badges) { Species = 945 }, // Popplio
        new(119, SpecialKind.Gift, 0x09E8EC25, "For showing a Pichu"), // Pichu
        new(119, SpecialKind.Gift, 0x09E8F03C, "For hatching enough eggs"), // Ditto
        new(119, SpecialKind.Gift, 0x09E8FA89, "For finding every clown"), // Castform
        new(119, SpecialKind.OneOff, 0x09E8FD33), // Mimikyu
        // Antisis City
        new(120, SpecialKind.OneOff, 0x09E51EA5), // Trubbish
        new(120, SpecialKind.OneOff, 0x09E51ED2), // Garbodor
        // Vivill Town
        new(121, SpecialKind.OneOff, 0x09E9B6C0), // Kyogre
        // Gurun Town
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71E49 }, // Omanyte
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71E5B }, // Kabuto
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71E6D }, // Aerodactyl
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71E7F }, // Lileep
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71E91 }, // Anorith
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71EA3 }, // Cranidos
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71EB5 }, // Shieldon
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71EC7 }, // Tirtouga
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71ED9 }, // Archen
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71EEB }, // Tyrunt
        new(122, SpecialKind.Gift, 0x09E71F43, Fossil) { SpeciesFrom = 0x09E71EFD }, // Amaura
        new(122, SpecialKind.Egg, 0x09E72474), // Larvesta
        new(122, SpecialKind.OneOff, 0x09E72548), // Spiritomb
        // Great Desert
        new(123, SpecialKind.OneOff, 0x09E7189F), // Maractus
        new(123, SpecialKind.OneOff, 0x09E718FA), // Rufflet
        new(123, SpecialKind.OneOff, 0x09E71955), // Vullaby
        new(123, SpecialKind.OneOff, 0x09E719B0, Ring), // Pheromosa
        // Vivill Warehouse
        new(124, SpecialKind.OneOff, 0x09E9CE7D, Ring), // Floette
        // Cinder Volcano
        new(127, SpecialKind.OneOff, 0x09E5826D), // Volcanion
        new(127, SpecialKind.OneOff, 0x09E5830F, OnceChampion), // Heatran
        new(127, SpecialKind.OneOff, 0x09E58386), // Heatran
        new(127, SpecialKind.OneOff, 0x09E589DE), // Moltres
        new(127, SpecialKind.OneOff, 0x09E5A018), // Groudon
        // Frost Mountain
        new(130, SpecialKind.OneOff, 0x09E6D292, Ring), // Necrozma
        // Victory Road
        new(132, SpecialKind.OneOff, 0x09E99E7F), // Cobalion
        new(132, SpecialKind.OneOff, 0x09E99EF6), // Terrakion
        new(132, SpecialKind.OneOff, 0x09E99F6D), // Virizion
        new(132, SpecialKind.OneOff, 0x09E99FE4), // Kyurem
        // Shadow Base
        new(133, SpecialKind.Gift, 0x09E90CC5, NotChosen) { SpeciesFrom = 0x09E6E73A }, // Larvitar
        new(133, SpecialKind.Gift, 0x09E90CC5, NotChosen) { SpeciesFrom = 0x09E6E74E }, // Gible
        new(133, SpecialKind.Gift, 0x09E90CC5, NotChosen) { SpeciesFrom = 0x09E6E744 }, // Beldum
        new(133, SpecialKind.OneOff, 0x09EAB221), // Mesprit
        // KBT Expressway
        new(134, SpecialKind.OneOff, 0x09E784E2), // Carbink
        new(134, SpecialKind.OneOff, 0x09E784E9, OnceChampion), // Carbink
        new(134, SpecialKind.OneOff, 0x09E78518, OnceChampion), // Diancie
        new(134, SpecialKind.OneOff, 0x09E7858F), // Diancie
        // Flower Paradise
        new(136, SpecialKind.OneOff, 0x09E6BEE8), // Shaymin
        // Pokemon League
        new(137, SpecialKind.OneOff, 0x09E7DF5C) { SpeciesFrom = 0x09E7DCA1 }, // Latias
        new(137, SpecialKind.OneOff, 0x09E7DF5C) { SpeciesFrom = 0x09E7DCB1 }, // Latios
        // Thundercap Mt.
        new(138, SpecialKind.OneOff, 0x09E964B9, Ring), // Xurkitree
        new(138, SpecialKind.OneOff, 0x09E97406, OnceChampion), // Zeraora
        new(138, SpecialKind.OneOff, 0x09E9747D), // Zeraora
        new(138, SpecialKind.OneOff, 0x09E97D33), // Zapdos
        // Rift Cave
        new(139, SpecialKind.OneOff, 0x09E82B84), // Palkia
        // Vivill Woods
        new(140, SpecialKind.OneOff, 0x09E9DF39), // Foongus
        new(140, SpecialKind.OneOff, 0x09E9DF94), // Morelull
        new(140, SpecialKind.OneOff, 0x09E9DFEF), // Paras
        new(140, SpecialKind.OneOff, 0x09E9E04A, Ring), // Kartana
        // Antisis Sewers
        new(143, SpecialKind.OneOff, 0x09E52AB3, Ring), // Guzzlord
        // Polder Town
        new(144, SpecialKind.Gift, 0x09E80115, Mission), // Feebas
        new(144, SpecialKind.Gift, 0x09EAF724, Mission), // Rotom
        // Magnolia Town
        new(145, SpecialKind.Gift, 0x09E7B032, "For finding every Vivillon"), // Vivillon
        // Redwood Village
        new(146, SpecialKind.Gift, 0x09E820FE, Mission), // Magikarp
        new(146, SpecialKind.OneOff, 0x09E81A85), // Celebi
        // Cube Corp.
        new(147, SpecialKind.Gift, 0x09E6ADD8, "After the Champion"), // Type: Null
        // Distortion World
        new(151, SpecialKind.OneOff, 0x09E677E7), // Giratina
        // Newmoon Island
        new(152, SpecialKind.OneOff, 0x09E7D677), // Darkrai
        // Frozen Forest
        new(153, SpecialKind.OneOff, 0x09E6D360), // Crabminble
        // Cave of Being
        new(154, SpecialKind.OneOff, 0x09E57A3A), // Dialga
        // Pokemon Day Care
        new(155, SpecialKind.Egg, 0x09E61CE2), // Magby
        // Lost Tunnel
        new(156, SpecialKind.OneOff, 0x09EAC7E6), // Diglett
        new(156, SpecialKind.OneOff, 0x09EAC854), // Golem
        new(156, SpecialKind.OneOff, 0x09EAC8BF), // Dugtrio
        // Icy Hole
        new(157, SpecialKind.OneOff, 0x09E7757D), // Regigigas
        // Crystal Peak
        new(158, SpecialKind.OneOff, 0x09E5CDA4, Ring), // Yveltal
        new(158, SpecialKind.OneOff, 0x09E5D105), // Ditto
        new(158, SpecialKind.OneOff, 0x09E5D7ED, Ring), // Reshiram
        new(158, SpecialKind.OneOff, 0x09E5D886, Ring), // Zekrom
        new(158, SpecialKind.OneOff, 0x09E60547), // Rayquaza
        // Game Corner
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6EFC0 }, // Elekid
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6EFD4 }, // Smeargle
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6EFE8 }, // Hitmontop
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6EFFC }, // Smoochum
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F010 }, // Zebstrika
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F024 }, // Ursaring
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F038 }, // Pansage
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F04C }, // Misdreavus
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F060 }, // Golduck
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F074 }, // Darmanitan
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F088 }, // Skarmory
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F09C }, // Emolga
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F0B0 }, // Hawlucha
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F0C4 }, // Eevee
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F0D8 }, // Klefki
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F0EC }, // Axew
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F100 }, // Porygon
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F114 }, // Unown R
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F128 }, // Torkoal
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F13C }, // Taillow
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F150 }, // Registeel
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F164 }, // Sharpedo
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F178 }, // Nosepass
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F18C }, // Shuppet
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F1A0 }, // Beldum
        new(160, SpecialKind.Gift, 0x09E6F2AE, Prize) { SpeciesFrom = 0x09E6F1B4 }, // Armaldo
        // Fullmoon Island
        new(163, SpecialKind.OneOff, 0x09E6EAC3), // Cresselia
        // Magnolia Fields
        new(182, SpecialKind.OneOff, 0x09E7A5CB, Ring), // Blacphalon
        new(182, SpecialKind.OneOff, 0x09E7A98E), // Landorus
        // Redwood Forest
        new(183, SpecialKind.OneOff, 0x09E8140C, Ring), // Xerneas
        new(183, SpecialKind.OneOff, 0x09E81558), // Snorlax
        // Battleground
        new(187, SpecialKind.Gift, 0x09E55A41, "After winning here"), // Victini
        // Tomb of Borrius
        new(192, SpecialKind.OneOff, 0x09E98AA2), // Magearna
        new(192, SpecialKind.OneOff, 0x09E98AA9, "Or this one, on some difficulties"), // Magearna
        new(192, SpecialKind.OneOff, 0x09E98B01, OnceChampion), // Magearna
        // Desert Ruins
        new(193, SpecialKind.OneOff, 0x09E825FF), // Regirock
        // Frozen Tomb
        new(194, SpecialKind.OneOff, 0x09E82896), // Regice
        // Island Cave
        new(195, SpecialKind.OneOff, 0x09E82A8E), // Registeel
    ];
}
