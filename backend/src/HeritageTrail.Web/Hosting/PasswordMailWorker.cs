using HeritageTrail.Web.Application.Authentication;

namespace HeritageTrail.Web.Hosting;

/// <summary>One SMTP submission at a time. Unclaimed requests survive process restarts.</summary>
public sealed class PasswordMailWorker(PasswordService passwords, ILogger<PasswordMailWorker> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!passwords.MailConfigured) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await passwords.DispatchNextAsync(stoppingToken)) continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                log.LogWarning("Password mail worker paused ({Reason})", ex.GetType().Name);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                continue;
            }
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }
}
