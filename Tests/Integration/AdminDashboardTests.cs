using DefaulterDetectionSystem.DataAccess;
using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;

namespace DefaulterDetectionSystem.Tests.Integration;

[TestClass]
public sealed class AdminDashboardTests
{
    private static DashboardService Service => new(new AdminRepository(TestDb.Source));

    [TestMethod]
    public async Task Database_check_reports_current_schema() =>
        Assert.IsTrue((await DatabaseSetup.CheckAsync(TestDb.Source)).SchemaCurrent);

    [TestMethod]
    public async Task Dashboard_counts_new_pending_application_and_lists_every_internal_role()
    {
        var admin = await TestDb.CreateStaffAsync(ProjectRoles.PlatformAdmin);
        var before = await Service.GetOverviewAsync(admin);
        await new BusinessApplicationService(TestDb.Applications, TestDb.Protector, TestDb.Hasher).SubmitAsync(TestDb.Application(), [TestDb.Pdf()]);
        var after = await Service.GetOverviewAsync(admin);

        Assert.AreEqual(before.PendingApplicationReviews + 1, after.PendingApplicationReviews);
        CollectionAssert.AreEqual(
            new[] { ProjectRoles.PlatformAdmin, ProjectRoles.BusinessVerifier, ProjectRoles.CaseVerifier, ProjectRoles.SupportAgent },
            after.StaffByRole.Select(r => r.Role).ToArray());
        Assert.IsTrue(after.StaffByRole.Single(r => r.Role == ProjectRoles.PlatformAdmin).Active >= 1);
    }

    [TestMethod]
    public async Task Non_admin_is_refused_by_service_and_database()
    {
        var verifier = await TestDb.CreateStaffAsync(ProjectRoles.BusinessVerifier);
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => Service.GetOverviewAsync(verifier));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => new AdminRepository(TestDb.Source).GetOverviewAsync(verifier.UserId, default));
    }

    [TestMethod]
    public void Unstaffed_roles_are_flagged()
    {
        var overview = new AdminOverview { StaffByRole = [new() { Role = "SupportAgent", Active = 0 }, new() { Role = "CaseVerifier", Active = 2 }] };
        CollectionAssert.AreEqual(new[] { "SupportAgent" }, overview.UnstaffedRoles.ToArray());
    }
}
