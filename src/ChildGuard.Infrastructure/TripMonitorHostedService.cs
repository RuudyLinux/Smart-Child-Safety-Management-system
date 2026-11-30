using ChildGuard.Application.Interfaces;
using ChildGuard.Application.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ChildGuard.Infrastructure;

/// <summary>
/// Every ParentTracking:MonitorSeconds, checks open bus trips for interrupted GPS and tells the guardians once per
/// interruption. 0 disables it. A failing round is logged and the next round runs as usual.
/// </summary>
public sealed class TripMonitorHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ParentTrackingOptions _options;
    private readonly ILogger<TripMonitorHostedService> _log;

    public TripMonitorHostedService(IServiceScopeFactory scopes, ParentTrackingOptions options, ILogger<TripMonitorHostedService> log)
    {
        _scopes = scopes;
        _options = options;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_options.MonitorSeconds <= 0) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_options.MonitorSeconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var alerted = await scope.ServiceProvider.GetRequiredService<IParentTrackingService>().CheckGpsAsync(stoppingToken);
                if (alerted > 0) _log.LogWarning("GPS interrupted on {Count} open bus trip(s); guardians notified.", alerted);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            catch (Exception ex)
            {
                _log.LogError(ex, "Trip GPS monitor round failed.");
            }
        }
    }
}
