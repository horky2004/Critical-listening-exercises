using CriticalListeningLab.Api.Data;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Domain.Entities;
using CriticalListeningLab.Api.Features.TestSessions;
using Microsoft.EntityFrameworkCore;

namespace CriticalListeningLab.Api.Features.Feedback;

public class FeedbackService(AppDbContext db, TimeProvider time) : IFeedbackService
{
    public const int MinMessageLength = 5;
    public const int MaxMessageLength = 2000;
    private const int MaxPagePathLength = 300;

    public async Task<StudentFeedbackItem> SubmitAsync(
        Guid userId, CreateFeedbackRequest request, CancellationToken ct)
    {
        if (!Enum.IsDefined(request.Category))
        {
            throw new BadRequestException("Nepoznata kategorija povratne informacije.");
        }

        var message = (request.Message ?? string.Empty).Trim();
        if (message.Length < MinMessageLength)
        {
            throw new BadRequestException($"Poruka mora imati barem {MinMessageLength} znakova.");
        }

        if (message.Length > MaxMessageLength)
        {
            throw new BadRequestException($"Poruka može imati najviše {MaxMessageLength} znakova.");
        }

        var pagePath = NormalizePagePath(request.PagePath);
        var now = time.GetUtcNow();

        var entity = new StudentFeedback
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            Category = request.Category,
            Message = message,
            PagePath = pagePath,
            IsResolved = false,
            CreatedAt = now
        };

        db.StudentFeedbacks.Add(entity);
        await db.SaveChangesAsync(ct);

        return new StudentFeedbackItem(
            entity.Id,
            entity.Category,
            entity.Message,
            entity.PagePath,
            entity.IsResolved,
            entity.CreatedAt,
            entity.ResolvedAt);
    }

    public async Task<MyFeedbackListResponse> ListMineAsync(Guid userId, CancellationToken ct)
    {
        var items = await db.StudentFeedbacks.AsNoTracking()
            .Where(f => f.UserId == userId)
            .OrderByDescending(f => f.CreatedAt)
            .Take(50)
            .Select(f => new StudentFeedbackItem(
                f.Id,
                f.Category,
                f.Message,
                f.PagePath,
                f.IsResolved,
                f.CreatedAt,
                f.ResolvedAt))
            .ToListAsync(ct);

        return new MyFeedbackListResponse(items);
    }

    public async Task<AdminFeedbackListResponse> ListAllForAdminAsync(
        FeedbackCategory? category, string? status, CancellationToken ct)
    {
        var unresolvedCount = await db.StudentFeedbacks.AsNoTracking()
            .CountAsync(f => !f.IsResolved, ct);

        var query = db.StudentFeedbacks.AsNoTracking().AsQueryable();

        if (category is { } cat)
        {
            query = query.Where(f => f.Category == cat);
        }

        var normalizedStatus = status?.Trim().ToLowerInvariant();
        if (normalizedStatus == "open")
        {
            query = query.Where(f => !f.IsResolved);
        }
        else if (normalizedStatus == "resolved")
        {
            query = query.Where(f => f.IsResolved);
        }

        var items = await query
            .OrderBy(f => f.IsResolved)
            .ThenByDescending(f => f.CreatedAt)
            .Take(200)
            .Select(f => new AdminFeedbackItem(
                f.Id,
                f.UserId,
                f.User.DisplayName,
                f.User.Email,
                f.User.Cohort == null ? null : f.User.Cohort.Name,
                f.Category,
                f.Message,
                f.PagePath,
                f.IsResolved,
                f.CreatedAt,
                f.ResolvedAt))
            .ToListAsync(ct);

        return new AdminFeedbackListResponse(unresolvedCount, items);
    }

    public async Task<AdminFeedbackItem> UpdateStatusAsync(
        Guid feedbackId, bool isResolved, CancellationToken ct)
    {
        var entity = await db.StudentFeedbacks
            .Include(f => f.User)
            .ThenInclude(u => u.Cohort)
            .FirstOrDefaultAsync(f => f.Id == feedbackId, ct)
            ?? throw new NotFoundException("Povratna informacija nije pronađena.");

        entity.IsResolved = isResolved;
        entity.ResolvedAt = isResolved ? time.GetUtcNow() : null;
        await db.SaveChangesAsync(ct);

        return new AdminFeedbackItem(
            entity.Id,
            entity.UserId,
            entity.User.DisplayName,
            entity.User.Email,
            entity.User.Cohort?.Name,
            entity.Category,
            entity.Message,
            entity.PagePath,
            entity.IsResolved,
            entity.CreatedAt,
            entity.ResolvedAt);
    }

    public async Task DeleteAsync(Guid feedbackId, CancellationToken ct)
    {
        var entity = await db.StudentFeedbacks.FirstOrDefaultAsync(f => f.Id == feedbackId, ct)
            ?? throw new NotFoundException("Povratna informacija nije pronađena.");

        db.StudentFeedbacks.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private static string? NormalizePagePath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        if (!trimmed.StartsWith('/'))
        {
            return null;
        }

        return trimmed.Length <= MaxPagePathLength
            ? trimmed
            : trimmed[..MaxPagePathLength];
    }
}
