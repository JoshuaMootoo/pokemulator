namespace Pokemulator.Core.Input;

/// <summary>Tells a tap from a finger that rests or slides, for one finger at a time.</summary>
/// <param name="reach">How far a finger can move and still be tapping.</param>
public sealed class TapFinder(float reach)
{
    private const long LongestMilliseconds = 500;

    private int? _finger;
    private float _x, _y;
    private long _time;

    public void Down(int finger, float x, float y, long time) => (_finger, _x, _y, _time) = (finger, x, y, time);

    /// <summary>Returns whether the finger that lifted had tapped.</summary>
    public bool Up(int finger, float x, float y, long time)
    {
        if (finger != _finger)
            return false;
        _finger = null;
        float dx = x - _x, dy = y - _y;
        return time - _time <= LongestMilliseconds && dx * dx + dy * dy <= reach * reach;
    }

    public void Cancel() => _finger = null;
}
