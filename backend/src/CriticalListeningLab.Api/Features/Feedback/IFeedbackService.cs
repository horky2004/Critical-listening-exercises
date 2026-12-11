using CriticalListeningLab.Api.Domain;

namespace CriticalListeningLab.Api.Features.Feedback;

public interface IFeedbackService
{
    Task<StudentFeedbackItem> SubmitAsync(Guid userId, CreateFeedbackRequest request, CancellationToken ct);

    Task<MyFeedbackListResponse> ListMineAsync(Guid userId, CancellationToken ct);

    Task<AdminFeedbackListResponse> ListAllForAdminAsync(
        FeedbackCategory? category, string? status, CancellationToken ct);

    Task<AdminFeedbackItem> UpdateStatusAsync(Guid feedbackId, bool isResolved, CancellationToken ct);

    Task DeleteAsync(Guid feedbackId, CancellationToken ct);
}
