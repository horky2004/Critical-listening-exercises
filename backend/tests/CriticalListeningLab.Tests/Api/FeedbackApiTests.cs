using System.Net;
using System.Net.Http.Json;
using CriticalListeningLab.Api.Auth;
using CriticalListeningLab.Api.Domain;
using CriticalListeningLab.Api.Features.Feedback;

namespace CriticalListeningLab.Tests.Api;

public class FeedbackApiTests
{
    [Fact]
    public async Task Student_can_submit_and_list_own_feedback_and_admin_can_manage_it()
    {
        using var factory = new ApiFactory();
        using var studentClient = factory.CreateClient();
        using var adminClient = factory.CreateClient();
        adminClient.DefaultRequestHeaders.Add(DevAuthenticationHandler.RoleOverrideHeader, nameof(UserRole.Admin));

        var bugResponse = await studentClient.PostAsJsonAsync(
            "/api/feedback",
            new CreateFeedbackRequest(FeedbackCategory.Bug, "Zvuk se ne pokreće nakon pauze u EQ vježbi.", "/modules/eq/sources/rock"));
        bugResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var bug = await bugResponse.Content.ReadFromJsonAsync<StudentFeedbackItem>(ApiJson.Options);
        bug.ShouldNotBeNull();
        bug.Category.ShouldBe(FeedbackCategory.Bug);
        bug.PagePath.ShouldBe("/modules/eq/sources/rock");
        bug.IsResolved.ShouldBeFalse();
        bug.ResolvedAt.ShouldBeNull();

        var suggestionResponse = await studentClient.PostAsJsonAsync(
            "/api/feedback",
            new CreateFeedbackRequest(FeedbackCategory.Suggestion, "Bilo bi super imati i kratice na tipkovnici.", "https://evil.example/not-relative"));
        suggestionResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var suggestion = await suggestionResponse.Content.ReadFromJsonAsync<StudentFeedbackItem>(ApiJson.Options);
        suggestion.ShouldNotBeNull();
        suggestion.Category.ShouldBe(FeedbackCategory.Suggestion);
        suggestion.PagePath.ShouldBeNull();

        var mineResponse = await studentClient.GetAsync("/api/feedback/mine");
        mineResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var mine = await mineResponse.Content.ReadFromJsonAsync<MyFeedbackListResponse>(ApiJson.Options);
        mine.ShouldNotBeNull();
        mine.Items.Count.ShouldBe(2);
        mine.Items.ShouldContain(x => x.Id == bug.Id);
        mine.Items.ShouldContain(x => x.Id == suggestion.Id);

        var adminAll = await (await adminClient.GetAsync("/api/admin/feedback")).Content
            .ReadFromJsonAsync<AdminFeedbackListResponse>(ApiJson.Options);
        adminAll.ShouldNotBeNull();
        adminAll.UnresolvedCount.ShouldBe(2);
        adminAll.Items.Count.ShouldBe(2);
        adminAll.Items[0].DisplayName.ShouldBe("Dev Student");

        var adminBugs = await (await adminClient.GetAsync("/api/admin/feedback?category=Bug&status=open")).Content
            .ReadFromJsonAsync<AdminFeedbackListResponse>(ApiJson.Options);
        adminBugs.ShouldNotBeNull();
        adminBugs.UnresolvedCount.ShouldBe(2);
        adminBugs.Items.Count.ShouldBe(1);
        adminBugs.Items[0].Id.ShouldBe(bug.Id);

        var resolvedResponse = await adminClient.PutAsJsonAsync(
            $"/api/admin/feedback/{bug.Id}",
            new UpdateFeedbackStatusRequest(true));
        resolvedResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var resolved = await resolvedResponse.Content.ReadFromJsonAsync<AdminFeedbackItem>(ApiJson.Options);
        resolved.ShouldNotBeNull();
        resolved.IsResolved.ShouldBeTrue();
        resolved.ResolvedAt.ShouldNotBeNull();

        var openAfterResolve = await (await adminClient.GetAsync("/api/admin/feedback?status=open")).Content
            .ReadFromJsonAsync<AdminFeedbackListResponse>(ApiJson.Options);
        openAfterResolve.ShouldNotBeNull();
        openAfterResolve.UnresolvedCount.ShouldBe(1);
        openAfterResolve.Items.Count.ShouldBe(1);
        openAfterResolve.Items[0].Id.ShouldBe(suggestion.Id);

        var resolvedOnly = await (await adminClient.GetAsync("/api/admin/feedback?status=resolved")).Content
            .ReadFromJsonAsync<AdminFeedbackListResponse>(ApiJson.Options);
        resolvedOnly.ShouldNotBeNull();
        resolvedOnly.Items.Count.ShouldBe(1);
        resolvedOnly.Items[0].Id.ShouldBe(bug.Id);

        var reopenedResponse = await adminClient.PutAsJsonAsync(
            $"/api/admin/feedback/{bug.Id}",
            new UpdateFeedbackStatusRequest(false));
        reopenedResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var reopened = await reopenedResponse.Content.ReadFromJsonAsync<AdminFeedbackItem>(ApiJson.Options);
        reopened.ShouldNotBeNull();
        reopened.IsResolved.ShouldBeFalse();
        reopened.ResolvedAt.ShouldBeNull();

        var deleted = await adminClient.DeleteAsync($"/api/admin/feedback/{suggestion.Id}");
        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var remaining = await (await adminClient.GetAsync("/api/admin/feedback")).Content
            .ReadFromJsonAsync<AdminFeedbackListResponse>(ApiJson.Options);
        remaining.ShouldNotBeNull();
        remaining.UnresolvedCount.ShouldBe(1);
        remaining.Items.Count.ShouldBe(1);
        remaining.Items[0].Id.ShouldBe(bug.Id);
    }

    [Fact]
    public async Task Feedback_validation_and_authorization_are_enforced()
    {
        using var factory = new ApiFactory();
        using var studentClient = factory.CreateClient();

        var tooShort = await studentClient.PostAsJsonAsync(
            "/api/feedback",
            new CreateFeedbackRequest(FeedbackCategory.General, "ok", "/"));
        tooShort.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var blank = await studentClient.PostAsJsonAsync(
            "/api/feedback",
            new CreateFeedbackRequest(FeedbackCategory.General, "     ", "/"));
        blank.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var adminListAsStudent = await studentClient.GetAsync("/api/admin/feedback");
        adminListAsStudent.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var adminUpdateAsStudent = await studentClient.PutAsJsonAsync(
            $"/api/admin/feedback/{Guid.NewGuid()}",
            new UpdateFeedbackStatusRequest(true));
        adminUpdateAsStudent.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var adminDeleteAsStudent = await studentClient.DeleteAsync($"/api/admin/feedback/{Guid.NewGuid()}");
        adminDeleteAsStudent.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
