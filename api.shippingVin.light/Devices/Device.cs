using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Devices;

/// <summary>
/// Appareil (téléphone) où l'utilisateur est connecté : son jeton FCM reçoit les notifications push. Un compte peut en
/// avoir plusieurs (la notification part vers tous) ; un jeton n'appartient qu'à un compte (le dernier connecté).
/// Supprimé à la déconnexion, quand Firebase déclare le jeton invalide, et avec le compte.
/// </summary>
public class Device : BaseEntity
{
    public const int FcmTokenMaxLength = 500;
    public const int AppVersionMaxLength = 20;

    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public string FcmToken { get; set; } = string.Empty;

    public DevicePlatform Platform { get; set; }

    public string? AppVersion { get; set; }

    /// <summary>Dernier enregistrement du jeton (connexion, ouverture de l'app, nouveau jeton).</summary>
    public DateTime LastActiveAt { get; set; }
}

public class DeviceConfiguration : IEntityTypeConfiguration<Device>
{
    public void Configure(EntityTypeBuilder<Device> builder)
    {
        builder.ToTable("devices");
        builder.Property(d => d.FcmToken).HasMaxLength(Device.FcmTokenMaxLength);
        builder.Property(d => d.AppVersion).HasMaxLength(Device.AppVersionMaxLength);
        builder.HasIndex(d => d.FcmToken).IsUnique();
        builder.HasIndex(d => d.UserId);
        builder.HasOne(d => d.User).WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
