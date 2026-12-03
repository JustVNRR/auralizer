using System.Globalization;
using Auralizer.Domain.Entities;
using Auralizer.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Auralizer.Infrastructure.Persistence;

/// <summary>
/// Contexte Entity Framework Core / SQLite assurant le mapping des entités de domaine vers la base locale.
/// </summary>
public sealed class AuralizerDbContext(DbContextOptions<AuralizerDbContext> options) : DbContext(options)
{
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();

    public DbSet<AcousticMaterial> AcousticMaterials => Set<AcousticMaterial>();

    public DbSet<Room> Rooms => Set<Room>();

    public DbSet<AudioSource> AudioSources => Set<AudioSource>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        ValueConverter<AcousticSpectrum, string> spectrumConverter = new(
            spectrum => spectrum.ToSerializedString(),
            serialized => AcousticSpectrum.FromSerializedString(serialized));

        ValueConverter<BoundingBox3D, string> boundsConverter = new(
            bounds => SerializeBounds(bounds),
            serialized => DeserializeBounds(serialized));

        modelBuilder.Entity<UserProfile>(entity =>
        {
            entity.ToTable("user_profiles");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.HrtfFilePath).HasMaxLength(1024).IsRequired();
            entity.Property(e => e.HrtfDisplayName).HasMaxLength(256);
            entity.Property(e => e.HeadphoneEqProfile).HasMaxLength(256);
            entity.HasIndex(e => e.Name).IsUnique();
        });

        modelBuilder.Entity<AcousticMaterial>(entity =>
        {
            entity.ToTable("acoustic_materials");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.ColorHex).HasMaxLength(16);
            entity.Property(e => e.Absorption).HasConversion(spectrumConverter).IsRequired();
            entity.Property(e => e.Scattering).HasConversion(spectrumConverter).IsRequired();
            entity.HasIndex(e => e.CatalogMaterialId).IsUnique();
        });

        modelBuilder.Entity<Room>(entity =>
        {
            entity.ToTable("rooms");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Description).HasMaxLength(2000).IsRequired();
            entity.Property(e => e.VisualModelPath).HasMaxLength(1024).IsRequired();
            entity.Property(e => e.AcousticModelPath).HasMaxLength(1024).IsRequired();
            entity.Property(e => e.MaterialsCatalogPath).HasMaxLength(1024);
            entity.HasIndex(e => e.Name).IsUnique();

            entity.Property(e => e.Bounds)
                .HasColumnName("bounds")
                .HasMaxLength(256)
                .HasConversion(boundsConverter)
                .IsRequired();
        });

        modelBuilder.Entity<AudioSource>(entity =>
        {
            entity.ToTable("audio_sources");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(256).IsRequired();
            entity.Property(e => e.AudioFilePath).HasMaxLength(1024).IsRequired();
            entity.Property(e => e.VisualModelPath).HasMaxLength(1024);
            entity.Property(e => e.Category).HasMaxLength(128).IsRequired();
            entity.Property(e => e.WorkGroup).HasMaxLength(128);
            entity.Property(e => e.InstrumentType).HasMaxLength(128);
            entity.HasIndex(e => e.AudioFilePath).IsUnique();

            entity.ComplexProperty(e => e.Format, format =>
            {
                format.Property(f => f.SampleRate).HasColumnName("sample_rate");
                format.Property(f => f.Channels).HasColumnName("channels");
                format.Property(f => f.BitsPerSample).HasColumnName("bits_per_sample");
                format.Property(f => f.DurationSeconds).HasColumnName("duration_seconds");
            });
        });
    }

    private static string SerializeBounds(BoundingBox3D bounds)
        => string.Format(
            CultureInfo.InvariantCulture,
            "{0:R};{1:R};{2:R};{3:R};{4:R};{5:R}",
            bounds.Min.X,
            bounds.Min.Y,
            bounds.Min.Z,
            bounds.Max.X,
            bounds.Max.Y,
            bounds.Max.Z);

    private static BoundingBox3D DeserializeBounds(string serialized)
    {
        if (string.IsNullOrWhiteSpace(serialized))
        {
            return BoundingBox3D.Empty;
        }

        string[] parts = serialized.Split(';', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 6)
        {
            return BoundingBox3D.Empty;
        }

        float[] values = new float[6];
        for (int i = 0; i < 6; i++)
        {
            float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]);
        }

        return new BoundingBox3D(
            new Vector3D(values[0], values[1], values[2]),
            new Vector3D(values[3], values[4], values[5]));
    }
}
