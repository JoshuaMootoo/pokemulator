using Pokemulator.Core.Emulation;
using Pokemulator.Core.Games;
using Pokemulator.Core.Sprites;

namespace Pokemulator.Core.Reports;

/// <summary>What the boxes screen shows, and what can be done with each Pokemon on it.</summary>
public sealed class BoxScreen
{
    private readonly GameSession _session;
    private IReadOnlyList<PcBox> _boxes = [];

    public BoxScreen(GameSession session)
    {
        _session = session;
        Refresh();
        Selected = Math.Max(0, _boxes.ToList().FindIndex(b => b.CanMove));
    }

    /// <summary>One Pokemon, in the party or a box.</summary>
    public sealed record Entry(string Key, string Name, int Level, bool IsDead, bool IsEgg, bool InParty, SpriteKey Sprite)
    {
        public string Text => IsEgg ? Name : $"{Name}  ·  {(IsDead ? "dead" : $"level {Level}")}";
    }

    /// <summary>Something the player can choose to do.</summary>
    public sealed record Choice(string Label, BoxMove Move);

    /// <summary>False in games where the app cannot move Pokemon to and from the PC.</summary>
    public bool IsAvailable => _boxes.Count > 0;

    public int Selected { get; private set; }

    public IReadOnlyList<Entry> Party { get; private set; } = [];

    public IReadOnlyList<Entry> Boxed { get; private set; } = [];

    public string Title => $"{_boxes[Selected].Name}  ·  {Boxed.Count} of {_boxes[Selected].Slots.Count}";

    /// <summary>Something to know before moving Pokemon in or out of this box, or null.</summary>
    public string? Note => _boxes[Selected] switch
    {
        { CanMove: false } => "Save in the game once before moving Pokemon in or out of this box.",
        { SavesGame: true } => "Moving Pokemon in or out of this box also saves the game, as changing box at a PC does.",
        _ => null,
    };

    /// <summary>Shows the next box, or the one before it, going round at the ends.</summary>
    public void Turn(int by)
    {
        Selected = (Selected + by + _boxes.Count) % _boxes.Count;
        Refresh();
    }

    public void Refresh()
    {
        _boxes = _session.ReadStorage();
        Selected = Math.Clamp(Selected, 0, Math.Max(0, _boxes.Count - 1));
        Party = [.. PartyMember.ReadAll(_session).Select(p => new Entry(p.Key, p.Name, p.Level, p.IsDead, p.IsEgg, InParty: true, p.Sprite))];
        List<Entry> boxed = [];
        if (IsAvailable)
        {
            _session.Synchronized(() => boxed.AddRange(_boxes[Selected].Slots.OfType<Pokemon>().Select(p =>
                new Entry(p.Key, p.IsEgg ? "Egg" : p.Nickname, p.Level, _session.Tracker?.Run?.Find(p.Key)?.IsDead ?? false, p.IsEgg, InParty: false, p.Sprite))));
        }
        Boxed = boxed;
    }

    public IReadOnlyList<Choice> ChoicesFor(Entry entry)
    {
        PcBox box = _boxes[Selected];
        if (!box.CanMove)
            return [];
        var choices = new List<Choice>();
        if (entry.InParty)
        {
            if (Boxed.Count < box.Slots.Count)
                choices.Add(new Choice($"Put in {box.Name}", new BoxMove(entry.Key, null, Selected)));
            return choices;
        }
        if (Party.Count < PartyMember.Most)
            choices.Add(new Choice("Take into your party", new BoxMove(null, entry.Key)));
        choices.AddRange(Party.Select(p => new Choice($"Swap with {p.Text}", new BoxMove(p.Key, entry.Key))));
        return choices;
    }

    /// <summary>
    /// Puts a party member in the first box with room, or null if there is none. Prefers a box that does not save the
    /// game, and says so if it has to be another.
    /// </summary>
    public Choice? ChoiceToBox(string partyKey)
    {
        if (Party.All(p => p.Key != partyKey))
            return null;
        int[] roomy = [.. Enumerable.Range(0, _boxes.Count).Where(i => _boxes[i].CanMove && _boxes[i].Slots.Contains(null)).OrderBy(i => _boxes[i].SavesGame)];
        if (roomy.Length == 0)
            return null;
        PcBox box = _boxes[roomy[0]];
        return new Choice($"Move to {(box.Name.Trim().Length > 0 ? box.Name : $"box {roomy[0] + 1}")}{(box.SavesGame ? " (saves the game)" : "")}", new BoxMove(partyKey, null, roomy[0]));
    }

    public static Choice ChoiceToParty(Entry boxed) => new("Move to your party", new BoxMove(null, boxed.Key));

    /// <summary>Goes to the first box with a Pokemon that can be taken out, if there is one.</summary>
    public void ShowFirstWithPokemon()
    {
        int first = _boxes.ToList().FindIndex(b => b.CanMove && b.Slots.Any(s => s is not null));
        if (first < 0)
            return;
        Selected = first;
        Refresh();
    }

    /// <summary>Returns what went wrong, or null.</summary>
    public string? Do(Choice choice)
    {
        BoxMoveResult result = _session.TryMove(choice.Move);
        Refresh();
        return result switch
        {
            BoxMoveResult.Done => null,
            BoxMoveResult.NobodyLeft => "That would leave nobody in your party who can fight.",
            BoxMoveResult.HoldsMail => "Take its mail off first. The PC does not take Pokemon that hold mail.",
            BoxMoveResult.PartyFull => "Your party is full.",
            BoxMoveResult.BoxFull => "That box is full.",
            BoxMoveResult.OtherBox => "Save in the game once first.",
            BoxMoveResult.Gone => "That Pokemon has moved.",
            _ => "You can only move Pokemon while you are free to walk around.",
        };
    }
}
