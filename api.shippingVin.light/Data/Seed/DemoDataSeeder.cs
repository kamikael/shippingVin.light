using api.shippingVin.light.Cities;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Products;
using api.shippingVin.light.Stores;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Storage;
using SixLabors.ImageSharp.PixelFormats;
using static api.shippingVin.light.Data.Seed.DemoImages;

namespace api.shippingVin.light.Data.Seed;

/// <summary>Jeu de données de démo (section « DemoData ») : désactivé par défaut, jamais hors Development.</summary>
public class DemoDataOptions
{
    public const string SectionName = "DemoData";

    public bool Enabled { get; set; }

    /// <summary>Mot de passe commun des comptes de démo : vient de la configuration (secrets utilisateur), jamais du code.</summary>
    public string? Password { get; set; }
}

/// <summary>
/// Démo interne du sprint 2 : 2 villes (celles de la migration), 4 magasins et 30 produits avec photos.
/// 3 magasins sont actifs (10 produits chacun), le 4e attend la validation de l'admin avec ses documents,
/// pour dérouler : l'admin valide → le magasin ajoute un produit depuis son téléphone → le catalogue le sert.
/// Plus, en mode test : d'autres clients, des livreurs déjà validés (ajoutés aussi à une base de démo existante) et des
/// commandes « à valider » / missions disponibles complétées à chaque démarrage (<see cref="DemoOrders"/>).
/// Idempotent : magasins et 1er client une seule fois ; chaque compte de test seulement s'il n'existe pas encore.
/// </summary>
public static class DemoDataSeeder
{
    public const string EmailDomain = "demo.boitexpress.cm";
    public const string PendingStoreEmail = "bonamoussadi@" + EmailDomain;

    public static async Task SeedDemoDataAsync(this WebApplication app)
    {
        var options = app.Configuration.GetSection(DemoDataOptions.SectionName).Get<DemoDataOptions>();
        if (options is not { Enabled: true })
        {
            return;
        }

        var logger = app.Logger;
        if (!app.Environment.IsDevelopment())
        {
            logger.LogWarning("DemoData ignoré : le jeu de démo n'est chargé qu'en Development.");
            return;
        }

        if (string.IsNullOrWhiteSpace(options.Password))
        {
            logger.LogWarning("DemoData:Password non configuré : jeu de démo non chargé.");
            return;
        }

        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<AppDbContext>();
        var userManager = services.GetRequiredService<UserManager<AppUser>>();
        var storage = services.GetRequiredService<IFileStorage>();

        var suffix = "@" + EmailDomain;
        var cities = await db.Cities.ToDictionaryAsync(c => c.Id);
        if (!cities.ContainsKey(CityConfiguration.DoualaId) || !cities.ContainsKey(CityConfiguration.YaoundeId))
        {
            logger.LogWarning("Villes de départ (Douala, Yaoundé) introuvables : jeu de démo non chargé.");
            return;
        }

        // Mot de passe vérifié avant de créer quoi que ce soit (mêmes règles que les vrais comptes).
        var passwordErrors = new List<string>();
        foreach (var validator in userManager.PasswordValidators)
        {
            var result = await validator.ValidateAsync(userManager, new AppUser { UserName = "demo" + suffix }, options.Password);
            passwordErrors.AddRange(result.Errors.Select(e => e.Description));
        }

        if (passwordErrors.Count > 0)
        {
            logger.LogWarning(
                "DemoData:Password refusé ({Errors}) : jeu de démo non chargé. "
                + "Il faut au moins 8 caractères, une lettre et un chiffre.",
                string.Join(" ; ", passwordErrors));
            return;
        }

        var categories = await db.Categories.ToDictionaryAsync(c => c.Name);
        var seeder = new Run(db, userManager, storage, options.Password, categories);
        if (await db.Users.AnyAsync(u => u.Email != null && u.Email.EndsWith(suffix)))
        {
            logger.LogInformation("Jeu de démo déjà présent.");
            await SeedTestDataAsync(db, seeder, logger);
            return;
        }

        // Tout ou rien : en cas d'échec, ni comptes à moitié créés (qui bloqueraient le prochain essai)
        // ni fichiers orphelins. L'API démarre quand même.
        // (Stratégie d'exécution : obligatoire avec les nouvelles tentatives de Npgsql.)
        try
        {
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await seeder.DeleteSavedFilesAsync(); // tentative précédente éventuelle

                await using var transaction = await db.Database.BeginTransactionAsync();
                foreach (var store in Stores)
                {
                    await seeder.AddStoreAsync(store);
                }

                await seeder.AddClientAsync("Aïcha Ngono", FirstClientEmail, "+237670000010", CityConfiguration.DoualaId);

                await db.SaveChangesAsync();
                await transaction.CommitAsync();
            });
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            await seeder.DeleteSavedFilesAsync();
            logger.LogError(ex, "Jeu de démo non chargé (rien n'a été enregistré).");
            return;
        }

        logger.LogInformation(
            "Jeu de démo chargé : {Stores} magasins, {Products} produits, {Photos} photos. Comptes : *{Domain}.",
            Stores.Length, seeder.Products, seeder.Photos, suffix);
        await SeedTestDataAsync(db, seeder, logger);
    }

    /// <summary>Comptes de test manquants (clients, livreurs validés), puis commandes de démo complétées.</summary>
    private static async Task SeedTestDataAsync(AppDbContext db, Run seeder, ILogger logger)
    {
        await SeedTestAccountsAsync(db, seeder, logger);
        try
        {
            var orders = await DemoOrders.TopUpAsync(db, [FirstClientEmail, .. Clients.Select(c => c.Email)]);
            if (orders > 0)
            {
                logger.LogInformation("Commandes de démo ajoutées : {Orders} (à valider par les magasins, ou missions pour les livreurs).", orders);
            }
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            logger.LogError(ex, "Commandes de démo non ajoutées (rien n'a été enregistré).");
        }
    }

    /// <summary>Clients et livreurs de test (livreurs validés et disponibles) : seulement ceux qui n'existent pas encore (tout ou rien).</summary>
    private static async Task SeedTestAccountsAsync(AppDbContext db, Run seeder, ILogger logger)
    {
        var emails = Drivers.Select(d => d.Email).Concat(Clients.Select(c => c.Email)).ToList();
        var existing = await db.Users.Where(u => u.Email != null && emails.Contains(u.Email)).Select(u => u.Email!).ToListAsync();
        var missing = Drivers.Where(d => !existing.Contains(d.Email)).ToList();
        var missingClients = Clients.Where(c => !existing.Contains(c.Email)).ToList();
        if (missing.Count == 0 && missingClients.Count == 0)
        {
            return;
        }

        try
        {
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync();
                foreach (var client in missingClients)
                {
                    await seeder.AddClientAsync(client.FullName, client.Email, client.Phone, client.CityId);
                }

                foreach (var driver in missing)
                {
                    await seeder.AddDriverAsync(driver);
                }

                await db.SaveChangesAsync();
                await transaction.CommitAsync();
            });
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            logger.LogError(ex, "Comptes de test non chargés (rien n'a été enregistré).");
            return;
        }

        logger.LogInformation("Comptes de test ajoutés : {Accounts}.",
            string.Join(", ", missingClients.Select(c => c.Email).Concat(missing.Select(d => d.Email + " (livreur validé)"))));
    }

    private sealed class Run(
        AppDbContext db,
        UserManager<AppUser> userManager,
        IFileStorage storage,
        string password,
        Dictionary<string, Catalog.Category> categories)
    {
        public int Products { get; private set; }
        public int Photos { get; private set; }

        public async Task AddStoreAsync(DemoStore spec)
        {
            var owner = await CreateUserAsync(spec.Owner, spec.Email, spec.Phone, UserRole.Store, cityId: null);
            var now = DateTime.UtcNow;
            var store = new Store
            {
                OwnerId = owner.Id,
                Name = spec.Name,
                PhoneNumber = spec.Phone,
                Address = spec.Address,
                CityId = spec.CityId,
                Latitude = spec.Latitude,
                Longitude = spec.Longitude,
                Status = spec.Status,
                ValidatedAt = spec.Status == StoreStatus.Active ? now.AddDays(-14) : null,
                LogoUrl = await SaveAsync(await LogoAsync(spec.Color), FileFolders.Stores),
                FacadePhotoUrl = await SaveAsync(await FacadeAsync(spec.Wall, spec.Color), FileFolders.Stores),
                OpeningHours = Enum.GetValues<DayOfWeek>().Select(day => spec.Hours(day)).ToList(),
            };

            if (spec.Status == StoreStatus.Pending)
            {
                store.Documents =
                [
                    new StoreDocument { Type = StoreDocumentType.TradeRegister, FileUrl = await SaveAsync(await DocumentAsync(new Rgb24(30, 60, 140)), FileFolders.Private) },
                    new StoreDocument { Type = StoreDocumentType.AlcoholLicense, FileUrl = await SaveAsync(await DocumentAsync(new Rgb24(121, 4, 12)), FileFolders.Private) },
                ];
            }

            db.Stores.Add(store);

            foreach (var (item, index) in spec.Products.Select((p, i) => (p, i)))
            {
                var photoCount = index % 3 + 1;
                var product = new Product
                {
                    StoreId = store.Id,
                    CategoryId = categories[item.Category].Id,
                    Name = item.Name,
                    Description = item.Description,
                    Price = item.Price,
                    PromoPrice = item.PromoPrice,
                    VolumeCl = item.VolumeCl,
                    AlcoholDegree = item.Degree,
                    Vintage = item.Vintage,
                    Country = item.Country,
                    Region = item.Region,
                    Brand = item.Brand,
                    Grapes = item.Grapes,
                    Stock = item.Stock,
                    IsActive = true,
                };

                for (var photo = 0; photo < photoCount; photo++)
                {
                    product.Photos.Add(new ProductPhoto
                    {
                        SortOrder = photo,
                        Url = await SaveAsync(await ProductAsync(item.Look, photo), FileFolders.Products),
                    });
                }

                db.Products.Add(product);
                Products++;
                Photos += photoCount;
            }
        }

        public Task AddClientAsync(string fullName, string email, string phone, Guid cityId) =>
            CreateUserAsync(fullName, email, phone, UserRole.Client, cityId, new DateOnly(1996, 3, 14));

        /// <summary>Livreur validé (mode test : sans documents) et disponible : il reçoit les missions de sa ville.</summary>
        public async Task AddDriverAsync(DemoDriver spec)
        {
            var user = await CreateUserAsync(spec.FullName, spec.Email, spec.Phone, UserRole.Driver, spec.CityId, new DateOnly(1994, 6, 1));
            db.Drivers.Add(new Drivers.Driver
            {
                UserId = user.Id,
                CityId = spec.CityId,
                Vehicle = spec.Vehicle,
                Status = DriverStatus.Active,
                IsAvailable = true,
                ValidatedAt = DateTime.UtcNow,
            });
        }

        private async Task<AppUser> CreateUserAsync(
            string fullName, string email, string phone, UserRole role, Guid? cityId, DateOnly? dateOfBirth = null)
        {
            var user = new AppUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                PhoneNumber = phone,
                PhoneNumberConfirmed = true,
                FullName = fullName,
                DateOfBirth = dateOfBirth,
                CityId = cityId,
            };

            Check(await userManager.CreateAsync(user, password), email);
            Check(await userManager.AddToRoleAsync(user, role.ToString()), email);
            return user;
        }

        private readonly List<string> _savedFiles = [];

        private async Task<string> SaveAsync(MemoryStream content, string folder)
        {
            await using (content)
            {
                var url = await storage.SaveAsync(content, folder, $"{Guid.CreateVersion7()}.jpg");
                _savedFiles.Add(url);
                return url;
            }
        }

        /// <summary>Supprime les fichiers déjà écrits et remet les compteurs à zéro.</summary>
        public async Task DeleteSavedFilesAsync()
        {
            foreach (var url in _savedFiles)
            {
                await storage.DeleteAsync(url);
            }

            _savedFiles.Clear();
            Products = 0;
            Photos = 0;
        }

        private static void Check(IdentityResult result, string email)
        {
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Compte de démo {email} : " + string.Join(" ; ", result.Errors.Select(e => e.Description)));
            }
        }
    }

    // ------------------------------------------------------------------ Données

    private sealed record DemoProduct(
        string Name, string Category, decimal Price, int Stock, ProductLook Look,
        decimal? PromoPrice = null, int? VolumeCl = 75, decimal? Degree = null, int? Vintage = null,
        string? Country = null, string? Description = null,
        string? Region = null, string? Brand = null, string? Grapes = null);

    private const string FirstClientEmail = "client@" + EmailDomain;

    private sealed record DemoClient(string FullName, string Email, string Phone, Guid CityId);

    /// <summary>Clients de test en plus d'Aïcha (les commandes de démo tournent entre eux).</summary>
    private static readonly DemoClient[] Clients =
    [
        new("Serge Ebodé", "client2@" + EmailDomain, "+237670000011", CityConfiguration.DoualaId),
        new("Linda Fotso", "client3@" + EmailDomain, "+237670000012", CityConfiguration.DoualaId),
        new("Kevin Djomo", "client.yaounde@" + EmailDomain, "+237670000013", CityConfiguration.YaoundeId),
    ];

    private sealed record DemoDriver(string FullName, string Email, string Phone, Guid CityId, VehicleType Vehicle);

    /// <summary>Deux livreurs à Douala (pour voir une mission disparaître chez l'autre), un à Yaoundé.</summary>
    private static readonly DemoDriver[] Drivers =
    [
        new("Paul Mbarga", "livreur@" + EmailDomain, "+237670000020", CityConfiguration.DoualaId, VehicleType.Motorbike),
        new("Jean Etoa", "livreur2@" + EmailDomain, "+237670000021", CityConfiguration.DoualaId, VehicleType.Motorbike),
        new("Brice Nana", "livreur.yaounde@" + EmailDomain, "+237670000022", CityConfiguration.YaoundeId, VehicleType.Bicycle),
    ];

    private sealed record DemoStore(
        string Name, string Owner, string Email, string Phone, string Address, Guid CityId,
        double Latitude, double Longitude, StoreStatus Status, Rgb24 Color, Rgb24 Wall,
        Func<DayOfWeek, StoreOpeningHours> Hours, DemoProduct[] Products);

    private static readonly Rgb24 Cream = new(251, 247, 238);
    private static readonly Rgb24 Ink = new(10, 4, 2);
    private static readonly Rgb24 Gold = new(234, 160, 34);
    private static readonly Rgb24 Wine = new(121, 4, 12);

    private static ProductLook Red(Rgb24 band) => new(Shape.WineBottle, new(52, 10, 18), Wine, Cream, band, new(236, 226, 210));
    private static ProductLook White(Rgb24 band) => new(Shape.WineBottle, new(196, 196, 120), Gold, Cream, band, new(222, 232, 226));
    private static ProductLook Rose(Rgb24 band) => new(Shape.WineBottle, new(232, 150, 150), new(240, 230, 220), Cream, band, new(244, 226, 224));
    private static ProductLook Champagne(Rgb24 foil) => new(Shape.ChampagneBottle, new(24, 40, 22), foil, Cream, Ink, new(30, 26, 24));
    private static ProductLook Sparkling(Rgb24 foil) => new(Shape.ChampagneBottle, new(40, 70, 40), foil, Cream, Wine, new(226, 222, 236));
    private static ProductLook Beer(Rgb24 glass, Rgb24 label, Rgb24 band) => new(Shape.BeerBottle, glass, new(200, 200, 205), label, band, new(214, 228, 236));
    private static ProductLook Box(Rgb24 color) => new(Shape.Box, color, new(249, 199, 75), Cream, Gold, new(236, 230, 220));

    private static readonly Rgb24 BrownGlass = new(92, 50, 18);
    private static readonly Rgb24 GreenGlass = new(28, 92, 40);

    private static Func<DayOfWeek, StoreOpeningHours> Daily(TimeOnly opens, TimeOnly closes, TimeOnly? sundayOpens = null, TimeOnly? sundayCloses = null, bool closedOnSunday = false) =>
        day => day == DayOfWeek.Sunday
            ? new StoreOpeningHours { DayOfWeek = day, Opens = sundayOpens ?? opens, Closes = sundayCloses ?? closes, IsClosed = closedOnSunday }
            : new StoreOpeningHours { DayOfWeek = day, Opens = opens, Closes = closes };

    private static readonly DemoStore[] Stores =
    [
        new("Cave du Plateau", "Jean-Paul Ekambi", "plateau@" + EmailDomain, "+237670000001",
            "Rue Joffre, Bonapriso", CityConfiguration.DoualaId, 4.0283, 9.6938, StoreStatus.Active, Wine, new(232, 220, 200),
            Daily(new(9, 0), new(22, 0), new(10, 0), new(20, 0)),
        [
            new("Château Larose Bordeaux", "Vin rouge", 12500, 18, Red(Gold), Degree: 13.5m, Vintage: 2019, Country: "France",
                Description: "Bordeaux AOC, merlot et cabernet. Fruits noirs, tanins souples.",
                Region: "Bordeaux", Brand: "Château Larose", Grapes: "Merlot, Cabernet Sauvignon"),
            new("Côtes du Rhône Les Garrigues", "Vin rouge", 9500, 24, Red(Wine), PromoPrice: 8500, Degree: 14m, Vintage: 2021, Country: "France"),
            new("Merlot Valle Central", "Vin rouge", 7000, 30, Red(new(120, 60, 140)), Degree: 13m, Vintage: 2022, Country: "Chili"),
            new("Cabernet Sauvignon Stellenbosch", "Vin rouge", 8500, 12, Red(Ink), Degree: 14m, Vintage: 2020, Country: "Afrique du Sud"),
            new("Sauvignon Blanc Marlborough", "Vin blanc", 11000, 10, White(new(40, 120, 90)), Degree: 12.5m, Vintage: 2023, Country: "Nouvelle-Zélande"),
            new("Chardonnay Bourgogne", "Vin blanc", 14500, 6, White(Gold), Degree: 13m, Vintage: 2021, Country: "France"),
            new("Rosé de Provence Sainte-Victoire", "Vin rosé", 10500, 20, Rose(new(220, 120, 140)), PromoPrice: 9000, Degree: 12.5m, Vintage: 2023, Country: "France"),
            new("Moët & Chandon Brut Impérial", "Champagne", 38000, 8, Champagne(Gold), Degree: 12m, Country: "France",
                Description: "Champagne brut, notes de pomme verte et de brioche.",
                Region: "Champagne", Brand: "Moët & Chandon", Grapes: "Pinot noir, Chardonnay, Meunier"),
            new("Veuve Clicquot Brut Carte Jaune", "Champagne", 42000, 0, Champagne(new(240, 160, 20)), Degree: 12m, Country: "France"),
            new("Coffret Découverte 3 rouges", "Coffrets", 27000, 5, Box(Wine), VolumeCl: null, Country: "France",
                Description: "Bordeaux, Côtes du Rhône et Merlot du Chili dans un coffret cadeau."),
        ]),

        new("Le Comptoir d'Akwa", "Sandrine Mbappé", "akwa@" + EmailDomain, "+237670000002",
            "Boulevard de la Liberté, Akwa", CityConfiguration.DoualaId, 4.0469, 9.7004, StoreStatus.Active, new(28, 92, 40), new(214, 206, 190),
            Daily(new(10, 0), new(1, 0)), // ouvert tard, jusqu'à 1 h du matin
        [
            new("Heineken 33 cl", "Bière", 900, 240, Beer(GreenGlass, new(30, 110, 50), Wine), VolumeCl: 33, Degree: 5m, Country: "Pays-Bas"),
            new("33 Export 65 cl", "Bière", 700, 300, Beer(BrownGlass, Gold, Ink), VolumeCl: 65, Degree: 5m, Country: "Cameroun"),
            new("Castel Beer 65 cl", "Bière", 650, 280, Beer(BrownGlass, Cream, new(200, 30, 40)), VolumeCl: 65, Degree: 5m, Country: "Cameroun"),
            new("Mützig 65 cl", "Bière", 750, 200, Beer(BrownGlass, Ink, Gold), VolumeCl: 65, Degree: 5.5m, Country: "Cameroun"),
            new("Guinness Foreign Extra 33 cl", "Bière", 1000, 150, Beer(new(20, 14, 10), Cream, Ink), VolumeCl: 33, Degree: 7.5m, Country: "Irlande"),
            new("Beaufort Lager 65 cl", "Bière", 650, 0, Beer(GreenGlass, Cream, new(30, 80, 160)), VolumeCl: 65, Degree: 5m, Country: "Cameroun"),
            new("Desperados 33 cl", "Bière", 1200, 90, Beer(new(240, 240, 235), Ink, Gold), PromoPrice: 1000, VolumeCl: 33, Degree: 5.9m, Country: "France"),
            new("Martini Asti", "Vin pétillant", 9000, 25, Sparkling(new(30, 60, 140)), Degree: 7.5m, Country: "Italie"),
            new("Prosecco Extra Dry", "Vin pétillant", 11500, 14, Sparkling(Gold), Degree: 11m, Country: "Italie"),
            new("Pack fête 12 Heineken", "Coffrets", 10000, 20, Box(new(30, 110, 50)), VolumeCl: null, Country: "Pays-Bas",
                Description: "12 bouteilles Heineken 33 cl."),
        ]),

        new("La Bodega de Bastos", "Pierre Atangana", "bastos@" + EmailDomain, "+237670000003",
            "Rue 1.750, Bastos", CityConfiguration.YaoundeId, 3.8875, 11.5085, StoreStatus.Active, new(122, 74, 6), new(240, 232, 214),
            Daily(new(9, 30), new(21, 30), closedOnSunday: true),
        [
            new("Rioja Crianza", "Vin rouge", 10000, 15, Red(new(200, 30, 40)), Degree: 13.5m, Vintage: 2020, Country: "Espagne"),
            new("Malbec Mendoza", "Vin rouge", 9000, 22, Red(new(60, 30, 90)), PromoPrice: 7900, Degree: 14m, Vintage: 2021, Country: "Argentine"),
            new("Pinotage Western Cape", "Vin rouge", 7500, 18, Red(new(160, 90, 30)), Degree: 13.5m, Vintage: 2022, Country: "Afrique du Sud"),
            new("Muscadet Sèvre et Maine", "Vin blanc", 8000, 12, White(new(40, 80, 160)), Degree: 12m, Vintage: 2023, Country: "France"),
            new("Chenin Blanc Swartland", "Vin blanc", 7500, 9, White(new(160, 120, 40)), Degree: 13m, Vintage: 2022, Country: "Afrique du Sud"),
            new("Rosé d'Anjou", "Vin rosé", 6500, 16, Rose(Gold), Degree: 11m, Vintage: 2023, Country: "France"),
            new("Mumm Cordon Rouge", "Champagne", 36000, 6, Champagne(new(200, 30, 40)), Degree: 12m, Country: "France"),
            new("Crémant de Loire Brut", "Vin pétillant", 13000, 10, Sparkling(new(220, 220, 225)), Degree: 12m, Country: "France"),
            new("Heineken 50 cl", "Bière", 1100, 120, Beer(GreenGlass, new(30, 110, 50), Wine), VolumeCl: 50, Degree: 5m, Country: "Pays-Bas"),
            new("Coffret Champagne et flûtes", "Coffrets", 45000, 3, Box(Ink), VolumeCl: null, Country: "France",
                Description: "Une bouteille de champagne brut et deux flûtes."),
        ]),

        // En attente : documents déposés, aucun produit — c'est lui que l'admin valide pendant la démo.
        new("Cave Bonamoussadi", "Carine Fotso", PendingStoreEmail, "+237670000004",
            "Carrefour Kotto, Bonamoussadi", CityConfiguration.DoualaId, 4.0919, 9.7429, StoreStatus.Pending, new(30, 60, 140), new(226, 228, 232),
            Daily(new(9, 0), new(21, 0), new(11, 0), new(19, 0)),
            []),
    ];
}
