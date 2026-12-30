using Pokemulator.Core.Tracking;

namespace Pokemulator.Tests;

/// <summary>What the games say when a Pokemon dies, and what the record makes of it.</summary>
public sealed class BattleLogTests
{
    [Theory]
    // Game Boy and Game Boy Color
    [InlineData("to Pidgey's Gust", "Enemy PIDGEY used GUST!", "Critical hit!")]
    [InlineData("from poison", "Enemy PIDGEY used GUST!", "BLAZE used EMBER!", "BLAZE's hurt by poison!")]
    [InlineData("from poison", "BLAZE is hurt by poison!")]
    [InlineData("from its burn", "BLAZE's hurt by the burn!")]
    [InlineData("to Leech Seed", "Enemy ODDISH used ABSORB!", "LEECH SEED saps BLAZE!")]
    [InlineData("from recoil", "BLAZE used TAKE DOWN!", "BLAZE's hit with recoil!")]
    [InlineData("in a sandstorm", "The SANDSTORM hits BLAZE!")]
    [InlineData("to Fire Spin", "BLAZE's hurt by FIRE SPIN!")]
    [InlineData("by crashing after a missed kick", "Enemy ZUBAT used BITE!", "BLAZE used HI JUMP KICK!", "BLAZE's attack missed!", "BLAZE kept going and", "kept going and crashed!")]
    // Game Boy Advance
    [InlineData("to Zigzagoon's Tackle", "Wild ZIGZAGOON used TACKLE!", "It's super effective!")]
    [InlineData("to Mr. Mime's Confusion", "Foe MR. MIME used CONFUSION!")]
    [InlineData("from poison", "Foe GRIMER used POUND!", "BLAZE is hurt by poison!")]
    [InlineData("to Spikes", "Go! BLAZE!", "BLAZE is hurt by SPIKES!")]
    [InlineData("in a sandstorm", "The sandstorm rages.", "BLAZE is buffeted by the sandstorm!")]
    [InlineData("in the hail", "BLAZE is pelted by HAIL!")]
    [InlineData("to Carvanha's Rough Skin", "BLAZE used TACKLE!", "Wild CARVANHA's ROUGH SKIN hurt BLAZE!")]
    [InlineData("to Gastly's Destiny Bond", "BLAZE used EMBER!", "Foe GASTLY fainted!", "Foe GASTLY took BLAZE with it!")]
    [InlineData("to Perish Song", "Foe LAPRAS used SING!", "BLAZE’s PERISH count fell to 0!")]
    [InlineData("after using Explosion", "Foe ONIX used BIND!", "BLAZE used EXPLOSION!")]
    [InlineData("to a curse", "BLAZE is afflicted by the CURSE!")]
    // DS
    [InlineData("to Starly's Wing Attack", "The wild Starly used Wing Attack!")]
    [InlineData("to Onix's Rock Throw", "The foe's Onix used Rock Throw!")]
    [InlineData("to Stealth Rock", "Pointed stones dug into Blaze!")]
    [InlineData("from its Life Orb", "Blaze used Ember!", "Blaze lost some of its HP!")]
    [InlineData("from poison", "Blaze was hurt by poison!")]
    [InlineData("from recoil", "Blaze is damaged by recoil!")]
    [InlineData("in the hail", "Blaze is buffeted by the hail!")]
    public void Says_what_a_pokemon_died_of(string expected, params string[] messages)
    {
        BattleLog log = After(messages);
        Assert.Equal(expected, log.CauseOfDeath("BLAZE"));
        log.Add("BLAZE fainted!");
        log.Add("Foe ABRA used POUND!");
        Assert.Equal(expected, log.CauseOfDeath("BLAZE"));
    }

    [Fact]
    public void Tells_whose_confusion_it_was()
    {
        BattleLog own = After("Foe ZUBAT used SUPERSONIC!", "BLAZE is confused!", "It hurt itself in its confusion!");
        Assert.Equal("by hurting itself in confusion", own.CauseOfDeath("BLAZE"));

        BattleLog theirs = After("Foe ZUBAT is confused!", "It hurt itself in its confusion!", "BLAZE is hurt by poison!");
        Assert.Equal("from poison", theirs.CauseOfDeath("BLAZE"));
        Assert.Null(After("Foe ZUBAT is confused!", "It hurt itself in its confusion!").CauseOfDeath("BLAZE"));
    }

    [Fact]
    public void Leaves_out_what_happened_to_others()
    {
        BattleLog log = After("Foe NUMEL used MAGNITUDE!", "Magnitude 9!", "Foe ZUBAT is hurt by poison!", "ASH is hurt by its burn!");
        Assert.Equal("to Numel's Magnitude", log.CauseOfDeath("BLAZE"));
        Assert.Null(After("BLAZE used EMBER!", "ASH used an item").CauseOfDeath("BLAZE"));
    }

    [Fact]
    public void Puts_together_text_written_a_letter_at_a_time()
    {
        BattleLog log = After("Enemy", "Enemy PID", "Enemy PIDGEY us", "Enemy PIDGEY used GU", "Enemy PIDGEY used GUST!");
        Assert.Equal("to Pidgey's Gust", log.CauseOfDeath("BLAZE"));
    }

    [Fact]
    public void Ignores_what_the_last_battle_left_behind()
    {
        var log = new BattleLog("Wild ZUBAT used BITE!");
        log.Add("Wild ZUBAT used BITE!");
        log.Add("Wild PIDGEY appeared!");
        Assert.Null(log.CauseOfDeath("BLAZE"));
    }

    private static BattleLog After(params string[] messages)
    {
        var log = new BattleLog(null);
        foreach (string message in messages)
            log.Add(message);
        return log;
    }
}
