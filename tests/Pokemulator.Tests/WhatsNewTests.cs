using System.Runtime.CompilerServices;
using Pokemulator.Core.Reports;

namespace Pokemulator.Tests;

public sealed class WhatsNewTests
{
    [Fact]
    public void Starts_with_the_version_both_apps_have()
    {
        string src = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "src");
        Assert.Contains($"<ApplicationDisplayVersion>{WhatsNew.ThisVersion}<", File.ReadAllText(Path.Combine(src, "Pokemulator.Android", "Pokemulator.Android.csproj")));
        Assert.Contains($"<Version>{WhatsNew.ThisVersion}<", File.ReadAllText(Path.Combine(src, "Pokemulator.Desktop", "Pokemulator.Desktop.csproj")));
        Assert.All(WhatsNew.All, v => Assert.NotEmpty(v.Changes));
    }

    [Fact]
    public void Shows_only_what_the_player_has_not_seen()
    {
        Assert.Empty(WhatsNew.Since(null, isNewPlayer: true));
        Assert.Equal(WhatsNew.ThisVersion, Assert.Single(WhatsNew.Since(null, isNewPlayer: false)).Version);
        Assert.Empty(WhatsNew.Since(WhatsNew.ThisVersion, isNewPlayer: false));
        Assert.Equal(WhatsNew.All.TakeWhile(v => v.Version != "0.18.0"), WhatsNew.Since("0.18.0", isNewPlayer: false));
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;
}
