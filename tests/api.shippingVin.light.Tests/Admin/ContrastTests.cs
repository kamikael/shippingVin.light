using admin.shippingVin.light.Components.Shared;
using admin.shippingVin.light.Theme;
using MudBlazor;
using MudBlazor.Utilities;

namespace api.shippingVin.light.Tests.Admin;

/// <summary>Contraste WCAG 2.1 niveau AA : 4,5:1 pour le texte normal (les badges font 12 px).</summary>
public sealed class ContrastTests
{
    private const double AaNormalText = 4.5;

    private static readonly PaletteLight Palette = (PaletteLight)BoitExpressTheme.Theme.PaletteLight;

    public static TheoryData<string, MudColor, MudColor> PalettePairs => new()
    {
        { "Bouton principal (or)", Palette.Primary, Palette.PrimaryContrastText },
        { "Bouton secondaire (vin)", Palette.Secondary, Palette.SecondaryContrastText },
        { "Info", Palette.Info, Palette.InfoContrastText },
        { "Succès", Palette.Success, Palette.SuccessContrastText },
        { "Avertissement (or)", Palette.Warning, Palette.WarningContrastText },
        { "Erreur", Palette.Error, Palette.ErrorContrastText },
        { "Texte sur la page", Palette.Background, Palette.TextPrimary },
        { "Texte secondaire sur la page", Palette.Background, Palette.TextSecondary },
        { "Texte sur carte", Palette.Surface, Palette.TextPrimary },
        { "Texte secondaire sur carte", Palette.Surface, Palette.TextSecondary },
        { "Lien (vin) sur carte", Palette.Surface, Palette.Secondary },
        { "Erreur sur carte", Palette.Surface, Palette.Error },
        { "Barre latérale", Palette.DrawerBackground, Palette.DrawerText },
        { "Barre du haut", Palette.AppbarBackground, Palette.AppbarText },
    };

    public static TheoryData<string, string, string> BrandPairs => new()
    {
        { "Menu actif", BrandColors.SidebarActive, BrandColors.GoldLight },
        { "Menu survolé", BrandColors.SidebarHover, BrandColors.GoldLight },
        { "Libellé « Administration »", BrandColors.Ink, BrandColors.SidebarLabel },
        { "Pastille à valider", BrandColors.Gold, BrandColors.Ink },
        { "Lien Se déconnecter", BrandColors.SidebarHover, BrandColors.GoldLight },
        { "Commission (or foncé) sur carte", BrandColors.White, BrandColors.GoldText },
        { "Sous-titre connexion", BrandColors.White, BrandColors.Muted },
    };

    [Theory]
    [MemberData(nameof(PalettePairs))]
    public void Theme_colors_pass_AA(string usage, MudColor background, MudColor text) =>
        AssertAa(usage, background, text);

    [Theory]
    [MemberData(nameof(BrandPairs))]
    public void Layout_colors_pass_AA(string usage, string background, string text) =>
        AssertAa(usage, new MudColor(background), new MudColor(text));

    [Fact]
    public void Every_badge_tone_passes_AA()
    {
        foreach (var (tone, (background, text)) in BadgeTones.Colors)
        {
            AssertAa($"Badge {tone}", new MudColor(background), new MudColor(text));
        }
    }

    [Fact]
    public void Never_white_text_on_gold()
    {
        var gold = new MudColor(BrandColors.Gold);
        var white = new MudColor(BrandColors.White);

        Assert.NotEqual(white, Palette.PrimaryContrastText);
        Assert.NotEqual(white, Palette.WarningContrastText);
        Assert.DoesNotContain(BadgeTones.Colors.Values,
            c => new MudColor(c.Background) == gold && new MudColor(c.Text) == white);
        // Et pour cause : blanc sur or ne passe pas AA.
        Assert.True(ContrastRatio(gold, white) < AaNormalText);
    }

    private static void AssertAa(string usage, MudColor background, MudColor text)
    {
        var ratio = ContrastRatio(background, text);
        Assert.True(ratio >= AaNormalText, $"{usage} : contraste {ratio:0.00}:1 < {AaNormalText}:1");
    }

    private static double ContrastRatio(MudColor a, MudColor b)
    {
        var (l1, l2) = (Luminance(a), Luminance(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    private static double Luminance(MudColor color)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
    }
}
