using System.Collections.Concurrent;
using System.Threading.Channels;
using Dashi.Api.Catalog;
using Dashi.Api.Configuration;
using Microsoft.Extensions.Options;
using Polly;

namespace Dashi.Api.Health;

/// <summary>The current health of one target.</summary>
public sealed record TargetHealth(
  TargetKind Kind,
  string Id,
  Uri Url,
  HealthState State,
  double? LatencyMs,
  string? Error,
  int? StatusCode,
  DateTimeOffset CheckedAt,
  DateTimeOffset ChangedAt
);

/// <summary>
///   Checks every service health URL, every link with <c>health</c> and every
///   spoofed domain, round after round. Each instance checks on its own and
///   keeps its results in memory; nothing is shared.
/// </summary>
public sealed class HealthMonitor : BackgroundService {
  public const string C_HTTP_CLIENT = "probe";

  private readonly IHttpClientFactory clients_;
  private readonly ILogger<HealthMonitor> logger_;
  private readonly ProbeOptions options_;
  private readonly ResiliencePipeline pipeline_;
  private readonly ConcurrentDictionary<string, TargetHealth> states_ = new();
  private readonly CatalogStore store_;
  private readonly TimeProvider time_;

  private readonly Channel<bool> wake_ = Channel.CreateBounded<bool>(
    new BoundedChannelOptions(1) {
      FullMode = BoundedChannelFullMode.DropWrite
    }
  );

  private DateTimeOffset? last_round_;

  public HealthMonitor(CatalogStore store,
                       IHttpClientFactory clients,
                       IOptions<DashiOptions> options,
                       TimeProvider time,
                       ILogger<HealthMonitor> logger) {
    store_ = store;
    clients_ = clients;
    options_ = options.Value.Probe;
    time_ = time;
    logger_ = logger;
    pipeline_ = Prober.CreateTimeout(
      TimeSpan.FromSeconds(Math.Max(0.1, options_.TimeoutSeconds))
    );
    // A reload checks new entries right away instead of at the next round.
    store_.Changed += _ => wake_.Writer.TryWrite(true);
  }

  public TimeSpan Interval =>
    TimeSpan.FromSeconds(Math.Max(1, options_.IntervalSeconds));

  /// <summary>When the last round finished.</summary>
  public DateTimeOffset? LastRound => last_round_;

  /// <summary>The current state of every target, by <see cref="ProbeTarget.Key" />.</summary>
  public IReadOnlyDictionary<string, TargetHealth> States => states_;

  /// <summary>What a catalog asks to be checked.</summary>
  public static List<ProbeTarget> Targets(PortalCatalog catalog,
                                          bool domains) {
    List<ProbeTarget> targets = [];
    foreach (ServiceEntry service in catalog.Services) {
      if (service.HealthUrl != null) {
        targets.Add(
          new ProbeTarget(TargetKind.SERVICE, service.Id, service.HealthUrl)
        );
      }
    }

    foreach (LinkEntry link in catalog.Links) {
      if (link.HealthUrl != null) {
        targets.Add(new ProbeTarget(TargetKind.LINK, link.Id, link.HealthUrl));
      }
    }

    if (domains) {
      foreach (DomainEntry domain in catalog.Domains) {
        if (domain.ProbeUrl != null) {
          targets.Add(
            new ProbeTarget(TargetKind.DOMAIN, domain.Id, domain.ProbeUrl)
          );
        }
      }
    }

    return targets;
  }

  protected override async Task ExecuteAsync(CancellationToken stopping) {
    while (!stopping.IsCancellationRequested) {
      try {
        await RunRoundAsync(stopping);
      } catch (OperationCanceledException) when (stopping
                                                   .IsCancellationRequested) {
        return;
      } catch (Exception e) {
        logger_.LogError(e, "A round of health checks failed");
      }

      try {
        using CancellationTokenSource wait =
          CancellationTokenSource.CreateLinkedTokenSource(stopping);
        wait.CancelAfter(Interval);
        await wake_.Reader.WaitToReadAsync(wait.Token);
        wake_.Reader.TryRead(out _);
      } catch (OperationCanceledException) when (!stopping
                                                   .IsCancellationRequested) {
        // The interval passed.
      } catch (OperationCanceledException) {
        return;
      }
    }
  }

  /// <summary>Checks every target of the live catalog once.</summary>
  public async Task RunRoundAsync(CancellationToken cancellation) {
    if (!store_.IsLoaded) {
      return;
    }

    List<ProbeTarget> targets = Targets(store_.Current, options_.Domains);
    HashSet<string> keys = targets.Select(t => t.Key).ToHashSet();
    foreach (string key in states_.Keys) {
      if (!keys.Contains(key)) {
        states_.TryRemove(key, out _);
      }
    }

    HttpClient client = clients_.CreateClient(C_HTTP_CLIENT);
    await Parallel.ForEachAsync(
      targets,
      new ParallelOptions {
        MaxDegreeOfParallelism = Math.Max(1, options_.Concurrency),
        CancellationToken = cancellation
      },
      async (target, token) => {
        ProbeResult result = await Prober.ProbeAsync(
                               client,
                               target,
                               pipeline_,
                               time_,
                               token
                             );
        Record(target, result);
      }
    );
    last_round_ = time_.GetUtcNow();
  }

  private void Record(ProbeTarget target, ProbeResult result) {
    DateTimeOffset now = time_.GetUtcNow();
    states_.TryGetValue(target.Key, out TargetHealth? previous);
    bool changed = previous == null || previous.State != result.State;
    states_[target.Key] = new TargetHealth(
      target.Kind,
      target.Id,
      target.Url,
      result.State,
      Math.Round(result.LatencyMs, 1),
      result.Error,
      result.StatusCode,
      now,
      changed ? now : previous!.ChangedAt
    );
    if (changed) {
      LogChange(target, previous?.State ?? HealthState.UNKNOWN, result);
    }
  }

  private void LogChange(ProbeTarget target,
                         HealthState previous,
                         ProbeResult result) {
    string kind = target.Kind.ToString().ToLowerInvariant();
    if (result.State == HealthState.DOWN) {
      logger_.LogWarning(
        "{Kind} {Id} is down ({Url}): {Error}",
        kind,
        target.Id,
        target.Url,
        result.Error
      );
    } else if (previous == HealthState.DOWN) {
      logger_.LogInformation(
        "{Kind} {Id} is up again ({Url}, {Latency:0} ms)",
        kind,
        target.Id,
        target.Url,
        result.LatencyMs
      );
    } else {
      logger_.LogDebug(
        "{Kind} {Id} is up ({Url}, {Latency:0} ms)",
        kind,
        target.Id,
        target.Url,
        result.LatencyMs
      );
    }
  }
}