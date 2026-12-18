using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.PixelFormats;

namespace api.shippingVin.light.Data.Seed;

/// <summary>
/// Images de démonstration dessinées par le code (aucune photo tierce, donc aucun droit à gérer) :
/// bouteilles et coffrets pour les produits, logos, façades et documents pour les magasins.
/// </summary>
public static class DemoImages
{
    public const int ProductSize = 800;

    public enum Shape
    {
        WineBottle,
        ChampagneBottle,
        BeerBottle,
        Box
    }

    /// <summary>Style d'un produit : forme, couleur du verre / de la boîte, capsule, étiquette, fond.</summary>
    public sealed record ProductLook(Shape Shape, Rgb24 Glass, Rgb24 Foil, Rgb24 Label, Rgb24 Band, Rgb24 Background);

    /// <summary>
    /// Photo n° <paramref name="variant"/> d'un produit : 0 = de face, 1 = plus près, 2 = fond plus sombre (vue « ambiance »).
    /// </summary>
    public static Task<MemoryStream> ProductAsync(ProductLook look, int variant)
    {
        var scale = variant == 1 ? 1.25 : 1.0;
        var background = variant == 2 ? Mix(look.Background, new Rgb24(10, 4, 2), 0.75) : look.Background;
        var lightBottom = Mix(background, new Rgb24(255, 255, 255), variant == 2 ? 0.05 : 0.35);

        using var image = new Image<Rgb24>(ProductSize, ProductSize);
        image.ProcessPixelRows(rows =>
        {
            for (var y = 0; y < rows.Height; y++)
            {
                var row = rows.GetRowSpan(y);
                var t = y / (double)rows.Height;
                var bg = Mix(background, lightBottom, t);
                for (var x = 0; x < row.Length; x++)
                {
                    // Coordonnées dans le repère de l'objet (centré, mis à l'échelle pour le zoom).
                    var ox = (x - 400) / scale;
                    var oy = (y - 420) / scale + 420;
                    row[x] = ProductPixel(look, ox, oy, bg);
                }
            }
        });

        return EncodeAsync(image);
    }

    /// <summary>Logo : disque à la couleur du magasin, anneau or, silhouette de verre au centre.</summary>
    public static Task<MemoryStream> LogoAsync(Rgb24 color)
    {
        const int size = 400;
        var gold = new Rgb24(234, 160, 34);
        using var image = new Image<Rgb24>(size, size);
        image.ProcessPixelRows(rows =>
        {
            for (var y = 0; y < size; y++)
            {
                var row = rows.GetRowSpan(y);
                for (var x = 0; x < size; x++)
                {
                    var dx = x - 200.0;
                    var dy = y - 200.0;
                    var r = Math.Sqrt(dx * dx + dy * dy);
                    row[x] = r > 196 ? new Rgb24(255, 255, 255)
                        : r > 176 ? gold
                        : WineGlass(dx, dy) ? gold
                        : Mix(color, new Rgb24(0, 0, 0), r / 600);
                }
            }
        });

        return EncodeAsync(image);
    }

    /// <summary>Façade : ciel, mur, auvent rayé, vitrine éclairée et porte.</summary>
    public static Task<MemoryStream> FacadeAsync(Rgb24 wall, Rgb24 awning)
    {
        const int width = 1200;
        const int height = 800;
        var sky = new Rgb24(150, 196, 230);
        var window = new Rgb24(249, 199, 75);
        var frame = new Rgb24(10, 4, 2);
        using var image = new Image<Rgb24>(width, height);
        image.ProcessPixelRows(rows =>
        {
            for (var y = 0; y < height; y++)
            {
                var row = rows.GetRowSpan(y);
                for (var x = 0; x < width; x++)
                {
                    Rgb24 c;
                    if (y < 140)
                    {
                        c = Mix(sky, new Rgb24(255, 255, 255), y / 200.0);
                    }
                    else if (y > 720)
                    {
                        c = new Rgb24(120, 112, 104); // trottoir
                    }
                    else if (y is >= 220 and < 300)
                    {
                        c = (x / 80) % 2 == 0 ? awning : new Rgb24(251, 247, 238); // auvent
                    }
                    else if (x is >= 140 and < 700 && y is >= 340 and < 680)
                    {
                        var border = x < 152 || x >= 688 || y < 352 || y >= 668 || Math.Abs(x - 420) < 6;
                        c = border ? frame : Mix(window, new Rgb24(255, 255, 255), (y - 340) / 900.0); // vitrine
                    }
                    else if (x is >= 820 and < 1020 && y is >= 360 and < 720)
                    {
                        c = x is >= 990 and < 1004 && y is >= 520 and < 560 ? window : Mix(frame, wall, 0.2); // porte
                    }
                    else
                    {
                        c = Mix(wall, new Rgb24(0, 0, 0), (y - 140) / 2000.0);
                    }

                    row[x] = c;
                }
            }
        });

        return EncodeAsync(image);
    }

    /// <summary>Document scanné factice (registre du commerce, licence) : page blanche, lignes de texte, tampon.</summary>
    public static Task<MemoryStream> DocumentAsync(Rgb24 stamp)
    {
        const int width = 1000;
        const int height = 1400;
        using var image = new Image<Rgb24>(width, height);
        image.ProcessPixelRows(rows =>
        {
            for (var y = 0; y < height; y++)
            {
                var row = rows.GetRowSpan(y);
                for (var x = 0; x < width; x++)
                {
                    var c = new Rgb24(250, 250, 247);
                    if (y is >= 120 and < 160 && x is >= 250 and < 750)
                    {
                        c = new Rgb24(40, 40, 40); // titre
                    }
                    else if (y >= 260 && y < 1000 && (y - 260) % 48 < 14 && x >= 100 && x < 900 - ((y / 48) % 3) * 90)
                    {
                        c = new Rgb24(150, 150, 150); // lignes de texte
                    }

                    var dx = x - 720.0;
                    var dy = y - 1180.0;
                    var r = Math.Sqrt(dx * dx + dy * dy);
                    if (r is > 100 and < 114 || r is > 70 and < 76)
                    {
                        c = stamp; // tampon
                    }

                    row[x] = c;
                }
            }
        });

        return EncodeAsync(image);
    }

    private static Rgb24 ProductPixel(ProductLook look, double x, double y, Rgb24 background)
    {
        // Ombre portée au sol.
        var shadow = ((x * x) / (150.0 * 150.0)) + ((y - 735) * (y - 735) / (22.0 * 22.0));
        var floor = shadow < 1 ? Mix(background, new Rgb24(0, 0, 0), 0.35 * (1 - shadow)) : background;

        if (look.Shape == Shape.Box)
        {
            return BoxPixel(look, x, y) ?? floor;
        }

        var (neckTop, shoulderTop, shoulderBottom, neckHalf, bodyHalf, labelTop, labelBottom, foilBottom) = look.Shape switch
        {
            Shape.ChampagneBottle => (110.0, 250.0, 380.0, 30.0, 100.0, 450.0, 620.0, 300.0),
            Shape.BeerBottle => (170.0, 300.0, 420.0, 24.0, 82.0, 470.0, 620.0, 205.0),
            _ => (110.0, 260.0, 330.0, 26.0, 92.0, 440.0, 620.0, 190.0),
        };
        const double bottom = 730;

        if (y < neckTop || y > bottom)
        {
            return floor;
        }

        double half;
        if (y < shoulderTop)
        {
            half = neckHalf + (y < neckTop + 14 ? 4 : 0); // bague du goulot
        }
        else if (y < shoulderBottom)
        {
            var t = (y - shoulderTop) / (shoulderBottom - shoulderTop);
            half = neckHalf + (bodyHalf - neckHalf) * Math.Sin(t * Math.PI / 2); // épaule arrondie
        }
        else
        {
            half = bodyHalf;
            var fromBottom = bottom - y;
            if (fromBottom < 16)
            {
                half -= 16 - Math.Sqrt(Math.Max(0, 256 - (16 - fromBottom) * (16 - fromBottom))); // coins arrondis
            }
        }

        if (Math.Abs(x) > half)
        {
            return floor;
        }

        var edge = Math.Abs(x) / half;
        Rgb24 baseColor;
        if (y < foilBottom)
        {
            baseColor = look.Foil;
        }
        else if (y >= labelTop && y < labelBottom && edge < 0.9)
        {
            var bandTop = labelTop + (labelBottom - labelTop) * 0.55;
            baseColor = y >= bandTop && y < bandTop + 28 ? look.Band : look.Label;
        }
        else
        {
            baseColor = look.Glass;
        }

        // Volume : plus sombre sur les bords, reflet vertical à gauche.
        var shaded = Mix(baseColor, new Rgb24(0, 0, 0), 0.45 * edge * edge);
        var highlight = Math.Exp(-Math.Pow((x / half + 0.45) / 0.08, 2));
        return Mix(shaded, new Rgb24(255, 255, 255), 0.45 * highlight);
    }

    private static Rgb24? BoxPixel(ProductLook look, double x, double y)
    {
        // Coffret en perspective simple : face avant + dessus + côté.
        if (x is >= -200 and < 140 && y is >= 300 and < 720)
        {
            var band = y is >= 470 and < 540;
            var window = x is >= -150 and < 90 && y is >= 340 and < 450;
            return band ? look.Band : window ? look.Foil : Mix(look.Glass, new Rgb24(0, 0, 0), (x + 200) / 1200);
        }

        if (y is >= 240 and < 300 && x >= -200 + (300 - y) && x < 140 + (300 - y))
        {
            return Mix(look.Glass, new Rgb24(255, 255, 255), 0.2); // dessus
        }

        if (x is >= 140 and < 200 && y >= 300 - (x - 140) && y < 720 - (x - 140))
        {
            return Mix(look.Glass, new Rgb24(0, 0, 0), 0.4); // côté
        }

        return null;
    }

    private static bool WineGlass(double dx, double dy)
    {
        var bowl = dy is >= -90 and < 10 && Math.Abs(dx) < 60 * Math.Sqrt(Math.Max(0, 1 - Math.Pow((dy + 40) / 100, 2))) && dy > -80;
        var stem = Math.Abs(dx) < 6 && dy is >= 10 and < 80;
        var foot = Math.Abs(dx) < 45 && dy is >= 80 and < 92;
        return bowl || stem || foot;
    }

    private static Rgb24 Mix(Rgb24 a, Rgb24 b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new Rgb24(
            (byte)Math.Round(a.R + (b.R - a.R) * t),
            (byte)Math.Round(a.G + (b.G - a.G) * t),
            (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    private static async Task<MemoryStream> EncodeAsync(Image image)
    {
        var output = new MemoryStream();
        await image.SaveAsJpegAsync(output, new JpegEncoder { Quality = 82 });
        output.Position = 0;
        return output;
    }
}
