using DefaulterDetectionSystem.Interfaces;
using DefaulterDetectionSystem.Models;

namespace DefaulterDetectionSystem.Services;

/// <summary>Numbers for the role dashboards. Each method checks the role; the SQL checks it again.</summary>
public sealed class DashboardService(IAdminRepository repository)
{
    public Task<AdminOverview> GetOverviewAsync(Actor actor, CancellationToken cancellationToken = default) =>
        repository.GetOverviewAsync(RoleGuard.Require(actor, ProjectRoles.PlatformAdmin).UserId, cancellationToken);

    public Task<ReviewerSummary> GetReviewerSummaryAsync(Actor actor, CancellationToken cancellationToken = default) =>
        repository.GetReviewerSummaryAsync(RoleGuard.Require(actor, ProjectRoles.BusinessVerifier, ProjectRoles.CaseVerifier).UserId, cancellationToken);

    public Task<SupportSummary> GetSupportSummaryAsync(Actor actor, CancellationToken cancellationToken = default) =>
        repository.GetSupportSummaryAsync(RoleGuard.Require(actor, ProjectRoles.SupportAgent, ProjectRoles.PlatformAdmin).UserId, cancellationToken);
}
