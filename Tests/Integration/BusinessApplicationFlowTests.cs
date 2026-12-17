using DefaulterDetectionSystem.Services;

namespace DefaulterDetectionSystem.Tests.Integration;

[TestClass]
public sealed class BusinessApplicationFlowTests
{
    private static BusinessApplicationService Service => new(TestDb.Applications, TestDb.Protector, TestDb.Hasher);

    [TestMethod]
    public async Task Submit_saves_pending_application_with_documents_and_audit()
    {
        var id = await Service.SubmitAsync(TestDb.Application(), [TestDb.Pdf(), TestDb.Pdf("authority.pdf")]);

        Assert.AreEqual("Pending", await TestDb.ScalarAsync<string>("SELECT business_review_status FROM business_applications WHERE id = $1", id));
        Assert.AreEqual(2L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM project_evidence WHERE application_id = $1", id));
        Assert.AreEqual(1L, await TestDb.ScalarAsync<long>("SELECT count(*) FROM project_audit_log WHERE entity_id = $1 AND action_name = 'Submitted'", id));
        var storedCnic = await TestDb.ScalarAsync<string>("SELECT representative_cnic_encrypted FROM business_applications WHERE id = $1", id);
        Assert.DoesNotMatchRegex(new System.Text.RegularExpressions.Regex(@"^\d{13}$"), storedCnic);
    }

    [TestMethod]
    public async Task Submit_without_documents_is_rejected_before_saving() =>
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Service.SubmitAsync(TestDb.Application(), []));

    [TestMethod]
    public async Task Submit_with_renamed_file_is_rejected() =>
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Service.SubmitAsync(TestDb.Application(),
            [new() { FileName = "fake.png", Content = "%PDF-1.7"u8.ToArray() }]));
}
