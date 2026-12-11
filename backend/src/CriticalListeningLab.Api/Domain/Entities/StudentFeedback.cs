namespace CriticalListeningLab.Api.Domain.Entities;

/// <summary>
/// Povratna informacija studenta (prijava greške, prijedlog za poboljšanje ili opći komentar).
/// </summary>
public class StudentFeedback
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public User User { get; set; } = null!;

    public FeedbackCategory Category { get; set; }

    public required string Message { get; set; }

    /// <summary>Relativna putanja stranice s koje je poruka poslana (npr. /modules/eq).</summary>
    public string? PagePath { get; set; }

    public bool IsResolved { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}
