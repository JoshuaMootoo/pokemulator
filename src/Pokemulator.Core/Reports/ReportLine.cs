using Pokemulator.Core.Sprites;

namespace Pokemulator.Core.Reports;

/// <summary>How a line of text should feel. Each app picks its own colours.</summary>
public enum Tone { Normal, Muted, Good, Warning, Bad }

/// <param name="IsSmall">For notes and descriptions under a line.</param>
/// <param name="StartsGroup">Leaves a gap above.</param>
/// <param name="Sprite">A Pokemon to show beside it.</param>
public sealed record ReportLine(string Text, Tone Tone = Tone.Normal, bool IsSmall = false, bool StartsGroup = false, SpriteKey? Sprite = null);
