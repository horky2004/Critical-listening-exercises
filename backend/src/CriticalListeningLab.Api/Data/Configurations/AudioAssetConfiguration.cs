using CriticalListeningLab.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CriticalListeningLab.Api.Data.Configurations;

public class AudioAssetConfiguration : IEntityTypeConfiguration<AudioAsset>
{
    public void Configure(EntityTypeBuilder<AudioAsset> builder)
    {
        builder.HasKey(a => a.Id);

        builder.Property(a => a.VariantSlug).HasMaxLength(50).IsRequired();
        builder.Property(a => a.StorageKey).HasMaxLength(500).IsRequired();
        builder.Property(a => a.MimeType).HasMaxLength(50).IsRequired();
        builder.Property(a => a.Category).HasConversion<int?>();
        builder.Property(a => a.ChannelCount).HasDefaultValue(2);
        builder.Property(a => a.StemGroupKey).HasMaxLength(100);
        builder.Property(a => a.StemRole).HasMaxLength(30);
        builder.Property(a => a.IsPoolEligible).HasDefaultValue(false);

        builder.HasIndex(a => new { a.AudioSourceId, a.VariantSlug }).IsUnique();

        builder.HasOne(a => a.AudioSource)
            .WithMany(s => s.Assets)
            .HasForeignKey(a => a.AudioSourceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
