using System.Threading.Channels;
using DefaulterDetectionSystem.Services;

namespace DefaulterDetectionSystem.UI.Services;

/// <summary>
/// Sends password-reset emails in the background. The page answers at once and equally fast for every email address,
/// so response time cannot reveal which addresses have an account.
/// </summary>
public sealed class PasswordResetQueue(IServiceScopeFactory scopes, ILogger<PasswordResetQueue> logger) : BackgroundService
{
    // Bounded: under a flood the newest requests are dropped instead of filling the memory.
    private readonly Channel<string> _emails = Channel.CreateBounded<string>(new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropWrite });

    public void Add(string? email)
    {
        if (!string.IsNullOrWhiteSpace(email) && email.Length <= DefaulterDetectionSystem.Models.EmailRules.MaximumLength) _emails.Writer.TryWrite(email);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var email in _emails.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<PasswordResetService>().RequestAsync(email, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "A password reset request failed."); }
        }
    }
}
