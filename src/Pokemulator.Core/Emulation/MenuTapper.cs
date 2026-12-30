using System.Collections.Concurrent;
using Pokemulator.Core.Games;

namespace Pokemulator.Core.Emulation;

/// <summary>
/// Turns taps on a game's menus into button presses, for games made before touch screens. It presses one button at a
/// time and looks where the cursor went before the next, so it never has to guess. Only <see cref="Tap"/> may be called
/// from another thread than the game's.
/// </summary>
/// <param name="readMenu">Returns the menu the game is waiting on, or null.</param>
internal sealed class MenuTapper(Func<OpenMenu?> readMenu)
{
    private const int HoldFrames = 2, RestFrames = 2;
    private const int MostPresses = 40; // More than the longest way across any menu.
    private const int MostKept = 12;
    private const int AwayFrames = 60; // Some menus stop listening for a moment after the cursor moves, to show something.
    private const int PatienceFrames = 90; // Long enough for the keyboard to change pages.

    private readonly ConcurrentQueue<ScreenPoint> _arrived = new();
    private readonly Queue<ScreenPoint> _kept = new();
    private (string Menu, int Choice)? _target;
    private GameKeys _pressed;
    private int _hold, _rest, _presses, _away, _patience;

    public void Tap(ScreenPoint point) => _arrived.Enqueue(point);

    /// <summary>The buttons to hold for the next frame. The player's own come first, and call off any tap.</summary>
    public GameKeys Next(GameKeys player)
    {
        if (player != GameKeys.None)
        {
            Clear();
            return player;
        }
        if (_hold == 0 && _rest == 0 && _target is null && _patience == 0 && _arrived.IsEmpty)
            return GameKeys.None;

        _patience = Math.Max(0, _patience - 1);
        TakeArrivals();
        if (_hold > 0)
        {
            _hold--;
            return _pressed;
        }
        if (_rest > 0)
        {
            _rest--;
            return GameKeys.None;
        }
        return Press();
    }

    public void Clear()
    {
        _arrived.Clear();
        _kept.Clear();
        _target = null;
        _hold = _rest = _patience = 0;
    }

    private void TakeArrivals()
    {
        while (_arrived.TryDequeue(out ScreenPoint point))
        {
            OpenMenu? menu = readMenu();
            if (menu is { KeepsTaps: true } || (menu is null && _patience > 0))
            {
                if (_kept.Count < MostKept)
                    _kept.Enqueue(point);
                _patience = PatienceFrames;
                continue;
            }
            _kept.Clear();
            _patience = 0;
            _target = null;
            Aim(menu, point);
        }
    }

    private void Aim(OpenMenu? menu, ScreenPoint point)
    {
        _presses = _away = 0;
        _target = menu?.At(point) is { } choice ? (menu.Name, choice.Id) : null;
    }

    private GameKeys Press()
    {
        if (_target is null && _kept.Count == 0)
            return GameKeys.None;
        OpenMenu? menu = readMenu();
        if (menu is { KeepsTaps: false })
            _kept.Clear(); // They were for the menu before.
        else if (_target is null && menu is not null)
            Aim(menu, _kept.Dequeue());
        if (_target is not { } target)
        {
            if (_patience == 0)
                _kept.Clear();
            return GameKeys.None;
        }
        if (menu is null && ++_away <= AwayFrames)
            return GameKeys.None;
        _away = 0;
        if (menu?.Name != target.Menu || menu.Find(target.Choice) is not { } choice || ++_presses > MostPresses)
        {
            _target = null;
            return GameKeys.None;
        }
        if (choice.IsLast)
            _target = null;
        if (menu.KeepsTaps)
            _patience = PatienceFrames;
        (_pressed, _hold, _rest) = (choice.Next, HoldFrames - 1, RestFrames);
        return _pressed;
    }
}
