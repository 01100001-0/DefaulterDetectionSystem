namespace DefaulterDetectionSystem.UI.Pages.Review;

internal static class ReviewMessages
{
    public static readonly IReadOnlyDictionary<string, (bool, string)> All = new Dictionary<string, (bool, string)>
    {
        ["reviewed"] = (true, "Decision saved."),
        ["invitationsent"] = (true, "Approved. The business was created and the representative was emailed an invitation."),
        ["invitationemailfailed"] = (false, "Decision saved and the business was created, but the invitation email failed. Support can resend it after email is configured."),
        ["unchanged"] = (false, "Nothing changed: this application has already been decided."),
        ["invalid"] = (false, "Check the decision. A reason is required when rejecting.")
    };
}
