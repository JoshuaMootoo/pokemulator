using System.Globalization;
using Pokemulator.Core.Emulation;
using Pokemulator.Core.Input;

namespace Pokemulator.Tests;

public class InputTests
{
    [Fact]
    public void Layouts_survive_saving_in_any_language()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE"); // Writes 0.5 as 0,5.
        try
        {
            var layout = new ButtonLayout { Opacity = 0.35f, ["A"] = new ButtonPlace(0.25f, 0.75f, 1.5f) };
            ButtonLayout read = ButtonLayout.Parse(layout.ToString());
            Assert.Equal(new ButtonPlace(0.25f, 0.75f, 1.5f), read["A"]);
            Assert.Equal(0.35f, read.Opacity);
            Assert.Null(read["B"]);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void Layouts_arranged_around_centred_menu_buttons_keep_them_there()
    {
        ButtonLayout old = ButtonLayout.Parse("A=0.5,0.5,1");
        Assert.True(old.HasCentredMenuButtons);
        Assert.True(ButtonLayout.Parse(old.ToString()).HasCentredMenuButtons);
        old.Reset();
        Assert.False(old.HasCentredMenuButtons);

        Assert.False(ButtonLayout.Parse("").HasCentredMenuButtons);
        Assert.False(ButtonLayout.Parse("Opacity=0.5").HasCentredMenuButtons);
        var arranged = new ButtonLayout { ["A"] = new ButtonPlace(0.5f, 0.5f, 1) };
        Assert.False(ButtonLayout.Parse(arranged.ToString()).HasCentredMenuButtons);
    }

    [Fact]
    public void Damaged_settings_are_skipped_or_brought_into_range()
    {
        ButtonLayout layout = ButtonLayout.Parse("A=9,-1,50;B=1,2;=;L=NaN,0,1;Opacity=0;R=0.5,0.5,1");
        Assert.Equal(new ButtonPlace(1, 0, ButtonLayout.LargestScale), layout["A"]);
        Assert.Null(layout["B"]);
        Assert.Null(layout["L"]);
        Assert.NotNull(layout["R"]);
        Assert.Equal(ButtonLayout.FaintestOpacity, layout.Opacity);

        Assert.Equal("5=A", ControllerBindings.Parse("x=A;5=A;6=Nothing;7=99;8").ToString());
    }

    [Fact]
    public void Binding_a_button_moves_it_from_its_old_action()
    {
        var bindings = new ControllerBindings(new Dictionary<int, InputAction> { [1] = InputAction.A, [2] = InputAction.B, [3] = InputAction.A });
        bindings.Bind(2, InputAction.A);
        Assert.Equal([2], bindings.CodesFor(InputAction.A));
        Assert.Empty(bindings.CodesFor(InputAction.B));
        Assert.Equal(InputAction.A, ControllerBindings.Parse(bindings.ToString()).Find(2));
    }

    [Fact]
    public void A_trigger_reported_twice_acts_once()
    {
        var state = new ControllerState(new ControllerBindings(new Dictionary<int, InputAction> { [1] = InputAction.Speed, [2] = InputAction.A }));
        Assert.Equal([InputAction.Speed], state.SetAxes([1]));
        Assert.Empty(state.SetButton(1, true));
        Assert.Empty(state.SetAxes([]));
        Assert.Empty(state.SetButton(1, false));
        Assert.Equal([InputAction.Speed], state.SetButton(1, true));

        state.SetButton(2, true);
        Assert.Equal(GameKeys.A, state.Keys);
        state.Release();
        Assert.Equal(GameKeys.None, state.Keys);
    }

    [Theory]
    [InlineData(0.3f, 0.3f, new int[0])]
    [InlineData(0f, -1f, new[] { 10 })]
    [InlineData(0.2f, 0.9f, new[] { 11 })]
    [InlineData(-0.7f, -0.7f, new[] { 10, 12 })]
    [InlineData(1f, 0f, new[] { 13 })]
    public void Sticks_give_eight_directions(float x, float y, int[] expected) =>
        Assert.Equal(expected, ControllerState.StickDirections(x, y, 10));
}
