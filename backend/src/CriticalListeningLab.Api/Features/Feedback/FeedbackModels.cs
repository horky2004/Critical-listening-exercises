using CriticalListeningLab.Api.Domain;

namespace CriticalListeningLab.Api.Features.Feedback;

public sealed record CreateFeedbackRequest(
    FeedbackCategory Category,
    string Message,
    string? PagePath = null);

public sealed record StudentFeedbackItem(
    Guid Id,
    FeedbackCategory Category,
    string Message,
    string? PagePath,
    bool IsResolved,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt);

public sealed record MyFeedbackListResponse(IReadOnlyList<StudentFeedbackItem> Items);

public sealed record AdminFeedbackItem(
    Guid Id,
    Guid UserId,
    string DisplayName,
    string Email,
    string? CohortName,
    FeedbackCategory Category,
    string Message,
    string? PagePath,
    bool IsResolved,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ResolvedAt);

public sealed record AdminFeedbackListResponse(
    int UnresolvedCount,
    IReadOnlyList<AdminFeedbackItem> Items);

public sealed record UpdateFeedbackStatusRequest(bool IsResolved);
