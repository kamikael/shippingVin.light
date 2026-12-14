using MudBlazor;

namespace admin.shippingVin.light.Theme;

/// <summary>Couleurs de la charte BOIT EXPRESS (maquette « Administration (web) »).</summary>
public static class BrandColors
{
    public const string Gold = "#eaa022";
    public const string GoldHover = "#c37b12";
    public const string GoldLight = "#f9c74b";
    /// <summary>Or foncé, lisible en texte sur fond clair (commissions).</summary>
    public const string GoldText = "#7a4a06";
    public const string Wine = "#79040c";
    public const string Ink = "#0a0402";
    public const string Cream = "#fbf7ee";
    public const string White = "#ffffff";
    public const string Silver = "#e2e0e7";
    public const string Muted = "#5e5650";
    public const string ControlBorder = "#8c8478";
    public const string Danger = "#b3040a";
    public const string Success = "#4f5e00";
    public const string PageBackground = "#f3eee4";

    // Barre latérale noire
    public const string SidebarText = "#d8cfc2";
    public const string SidebarLabel = "#b5aa9c";
    public const string SidebarHover = "#1a1310";
    public const string SidebarActive = "#261c17";
}

public static class BrandFonts
{
    public static readonly string[] Sans = ["Montserrat", "Segoe UI", "Roboto", "system-ui", "sans-serif"];
    public static readonly string[] Serif = ["Playfair Display", "Georgia", "Times New Roman", "serif"];
}

/// <summary>
/// Thème MudBlazor du back office. Règle de la charte : jamais de texte blanc sur l'or —
/// tout ce qui est posé sur l'or (boutons principaux, avertissements, pastilles) est écrit en noir.
/// Les contrastes (AA) sont vérifiés par un test unitaire.
/// </summary>
public static class BoitExpressTheme
{
    public static MudTheme Theme { get; } = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = BrandColors.Gold,
            PrimaryDarken = BrandColors.GoldHover,
            PrimaryLighten = BrandColors.GoldLight,
            PrimaryContrastText = BrandColors.Ink,
            Secondary = BrandColors.Wine,
            SecondaryContrastText = BrandColors.White,
            Tertiary = BrandColors.GoldText,
            TertiaryContrastText = BrandColors.White,
            Info = BrandColors.Wine,
            InfoContrastText = BrandColors.White,
            Success = BrandColors.Success,
            SuccessContrastText = BrandColors.White,
            Warning = BrandColors.Gold,
            WarningContrastText = BrandColors.Ink,
            Error = BrandColors.Danger,
            ErrorContrastText = BrandColors.White,
            Dark = BrandColors.Ink,
            DarkContrastText = BrandColors.Cream,
            Black = BrandColors.Ink,
            TextPrimary = BrandColors.Ink,
            TextSecondary = BrandColors.Muted,
            ActionDefault = BrandColors.Muted,
            Background = BrandColors.PageBackground,
            Surface = BrandColors.White,
            DrawerBackground = BrandColors.Ink,
            DrawerText = BrandColors.SidebarText,
            DrawerIcon = BrandColors.SidebarText,
            AppbarBackground = BrandColors.Ink,
            AppbarText = BrandColors.Cream,
            LinesDefault = BrandColors.Silver,
            LinesInputs = BrandColors.ControlBorder,
            TableLines = BrandColors.Silver,
            Divider = BrandColors.Silver,
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = BrandFonts.Sans, FontSize = "0.9375rem", LineHeight = "1.4667" },
            H1 = new H1Typography { FontFamily = BrandFonts.Sans, FontWeight = "800", FontSize = "1.75rem", LineHeight = "2.125rem" },
            H2 = new H2Typography { FontFamily = BrandFonts.Sans, FontWeight = "700", FontSize = "1.375rem", LineHeight = "1.75rem" },
            H3 = new H3Typography { FontFamily = BrandFonts.Sans, FontWeight = "700", FontSize = "1.125rem", LineHeight = "1.5rem" },
            H4 = new H4Typography { FontFamily = BrandFonts.Serif, FontWeight = "700", FontSize = "1.625rem", LineHeight = "2rem" },
            Button = new ButtonTypography { FontFamily = BrandFonts.Sans, FontWeight = "700", TextTransform = "none" },
            Caption = new CaptionTypography { FontFamily = BrandFonts.Sans, FontWeight = "500", FontSize = "0.8125rem" },
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "12px",
            DrawerWidthLeft = "260px",
        },
    };
}
