using CriticalListeningLab.Api.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CriticalListeningLab.Api.Features.Feedback;

[ApiController]
[Route("api/feedback")]
[Authorize(AuthPolicies.RequireStudent)]
public class FeedbackController(IFeedbackService feedback, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<StudentFeedbackItem>> Submit(
        CreateFeedbackRequest request, CancellationToken ct)
    {
        var created = await feedback.SubmitAsync(currentUser.Id, request, ct);
        return Created($"/api/feedback/{created.Id}", created);
    }

    [HttpGet("mine")]
    public Task<MyFeedbackListResponse> Mine(CancellationToken ct) =>
        feedback.ListMineAsync(currentUser.Id, ct);
}
