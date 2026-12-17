namespace DefaulterDetectionSystem.UI.Pages.Cases;

internal static class CaseMessages
{
    public static readonly IReadOnlyDictionary<string, (bool, string)> All = new Dictionary<string, (bool, string)>
    {
        ["submitted"] = (true, "Case submitted. It stays private until a CaseVerifier approves it."),
        ["saved"] = (true, "Changes saved."),
        ["approved"] = (true, "Case approved. It now appears in CNIC search."),
        ["rejected"] = (true, "Case rejected. It stays visible only to the reporting business and staff."),
        ["unchanged"] = (false, "Nothing changed: the case was already decided, or it was edited after you opened it. Read it again before deciding."),
        ["invalid"] = (false, "Check the decision. A reason is required when rejecting (up to 500 characters, no HTML)."),
        ["settled"] = (true, "Payment saved. The status was updated and the change is kept in the history."),
        ["settlement-invalid"] = (false, "Check the amount: it must be between 0 and the original amount, with at most two decimals."),
        ["settlement-unchanged"] = (false, "Nothing was saved: the amount is the same as before, or someone else updated this case after you opened it. The page now shows the latest."),
        ["details-saved"] = (true, "Details saved. The change is recorded in the audit history."),
        ["details-unchanged"] = (false, "Nothing was saved: nothing was different, or someone else updated this case after you opened it. The page now shows the latest."),
        ["details-invalid"] = (false, "Check the details: contact attempts and description are required, and the phone must be a valid number.")
    };
}
