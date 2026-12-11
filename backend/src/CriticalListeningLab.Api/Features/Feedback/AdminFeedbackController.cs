using CriticalListeningLab.Api.Auth;
using CriticalListeningLab.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CriticalListeningLab.Api.Features.Feedback;

[ApiController]
[Route("api/admin/feedback")]
[Authorize(AuthPolicies.RequireAdmin)]
public class AdminFeedbackController(IFeedbackService feedback) : ControllerBase
{
    [HttpGet]
    public Task<AdminFeedbackListResponse> List(
        [FromQuery] FeedbackCategory? category,
        [FromQuery] string? status,
        CancellationToken ct = default) =>
        feedback.ListAllForAdminAsync(category, status, ct);

    [HttpPut("{feedbackId:guid}")]
    public Task<AdminFeedbackItem> UpdateStatus(
        Guid feedbackId, UpdateFeedbackStatusRequest request, CancellationToken ct) =>
        feedback.UpdateStatusAsync(feedbackId, request.IsResolved, ct);

    [HttpDelete("{feedbackId:guid}")]
    public async Task<IActionResult> Delete(Guid feedbackId, CancellationToken ct)
    {
        await feedback.DeleteAsync(feedbackId, ct);
        return NoContent();
    }
}
