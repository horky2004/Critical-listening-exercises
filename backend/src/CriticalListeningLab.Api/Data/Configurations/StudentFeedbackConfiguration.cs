using CriticalListeningLab.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CriticalListeningLab.Api.Data.Configurations;

public class StudentFeedbackConfiguration : IEntityTypeConfiguration<StudentFeedback>
{
    public void Configure(EntityTypeBuilder<StudentFeedback> builder)
    {
        builder.HasKey(f => f.Id);

        builder.Property(f => f.Category).HasConversion<int>();
        builder.Property(f => f.Message).HasMaxLength(2000).IsRequired();
        builder.Property(f => f.PagePath).HasMaxLength(300);

        builder.HasIndex(f => f.CreatedAt);
        builder.HasIndex(f => f.IsResolved);

        builder.HasOne(f => f.User)
            .WithMany()
            .HasForeignKey(f => f.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
