using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace api.shippingVin.light.Settings;

/// <summary>
/// Paramètres de la plateforme : une seule ligne (<see cref="SingletonId"/>).
/// À lire via ISettingsService (cache), jamais directement.
/// </summary>
public class PlatformSettings : BaseEntity
{
    public static readonly Guid SingletonId = Guid.Parse("0193b6a0-0000-7000-8000-000000000501");

    /// <summary>Commission sur chaque vente (%). Copiée sur chaque commande à sa création.</summary>
    public decimal CommissionPercent { get; set; }

    public int MinimumAge { get; set; }

    public int StoreAcceptanceTimeoutMinutes { get; set; }

    public int DriverSearchTimeoutMinutes { get; set; }

    public bool MtnMobileMoneyEnabled { get; set; }

    public bool OrangeMoneyEnabled { get; set; }

    public bool CashOnDeliveryEnabled { get; set; }

    /// <summary>« Offre de la semaine » (accueil, écran 05) : null = pas de bannière.</summary>
    public string? WeeklyOfferTitle { get; set; }

    public string? WeeklyOfferDetails { get; set; }

    /// <summary>Dernier jour d'affichage de l'offre ; null = jusqu'à ce que l'admin la retire.</summary>
    public DateOnly? WeeklyOfferEndsOn { get; set; }

    /// <summary>Dernier admin ayant modifié les paramètres (« modifié par »). La date est UpdatedAt.</summary>
    public Guid? UpdatedById { get; set; }
    public AppUser? UpdatedBy { get; set; }
}

public class PlatformSettingsConfiguration : IEntityTypeConfiguration<PlatformSettings>
{
    public const string SingletonCheckName = "ck_platform_settings_singleton";

    public void Configure(EntityTypeBuilder<PlatformSettings> builder)
    {
        builder.ToTable("platform_settings", t =>
        {
            t.HasCheckConstraint(SingletonCheckName, $"id = '{PlatformSettings.SingletonId}'");
            t.HasCheckConstraint("ck_platform_settings_commission", "commission_percent BETWEEN 0 AND 100");
        });

        builder.Property(s => s.CommissionPercent).HasPrecision(5, 2);
        builder.Property(s => s.WeeklyOfferTitle).HasMaxLength(shared.shippingVin.light.Contracts.Settings.WeeklyOffer.TitleMaxLength);
        builder.Property(s => s.WeeklyOfferDetails).HasMaxLength(shared.shippingVin.light.Contracts.Settings.WeeklyOffer.DetailsMaxLength);
        builder.HasOne(s => s.UpdatedBy).WithMany().HasForeignKey(s => s.UpdatedById);

        var seededAt = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        builder.HasData(new PlatformSettings
        {
            Id = PlatformSettings.SingletonId,
            CommissionPercent = 10m,
            MinimumAge = 18, // à confirmer (maquette A6)
            StoreAcceptanceTimeoutMinutes = 10,
            DriverSearchTimeoutMinutes = 15,
            MtnMobileMoneyEnabled = true,
            OrangeMoneyEnabled = true,
            CashOnDeliveryEnabled = true,
            CreatedAt = seededAt,
            UpdatedAt = seededAt
        });
    }
}
