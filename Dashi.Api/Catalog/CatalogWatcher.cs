using System.Threading.Channels;
using Dashi.Api.Configuration;
using Microsoft.Extensions.Options;

namespace Dashi.Api.Catalog;

/// <summary>
///   Loads the config at startup (the host fails to start without a valid
///   one) and reloads it when it changes.
/// </summary>
/// <remarks>
///   Two mechanisms, because neither is enough alone: the config file's
///   <em>directory</em> is watched, which catches editors that write a new
///   file and rename it over the old one, and Kubernetes ConfigMap updates
///   (an atomic swap of the <c>..data</c> symlink); and the files are
///   re-read and hashed every few seconds, which catches changes that
///   produce no event (bind mounts of single files, network file systems).
/// </remarks>
public sealed class CatalogWatcher : BackgroundService {
  private readonly ILogger<CatalogWatcher> logger_;
  private readonly ReloadOptions options_;

  private readonly Channel<bool> signal_ = Channel.CreateBounded<bool>(
    new BoundedChannelOptions(1) {
      FullMode = BoundedChannelFullMode.DropWrite
    }
  );

  private readonly CatalogStore store_;
  private readonly TimeProvider time_;
  private FileSystemWatcher? watcher_;

  public CatalogWatcher(CatalogStore store,
                        IOptions<DashiOptions> options,
                        TimeProvider time,
                        ILogger<CatalogWatcher> logger) {
    store_ = store;
    options_ = options.Value.Reload;
    time_ = time;
    logger_ = logger;
  }

  public override async Task StartAsync(CancellationToken cancellation) {
    // Program loads the config before the host starts; this covers hosts
    // built differently (tests).
    if (!store_.IsLoaded) {
      LoadState state = store_.Reload();
      if (!state.Success) {
        throw new InvalidConfigException(state.ConfigPath, state.Problems);
      }
    }

    // Created here, not in ExecuteAsync: since .NET 10 that runs on a
    // background thread, and a change made before the watcher exists would
    // go unnoticed (without polling). One check right away covers changes
    // between the load above and now.
    watcher_ = options_.Watch ? CreateWatcher() : null;
    Signal();
    await base.StartAsync(cancellation);
  }

  public override void Dispose() {
    watcher_?.Dispose();
    base.Dispose();
  }

  protected override async Task ExecuteAsync(CancellationToken stopping) {
    TimeSpan poll = TimeSpan.FromSeconds(options_.PollSeconds);
    TimeSpan debounce = TimeSpan.FromMilliseconds(
      Math.Max(0, options_.DebounceMilliseconds)
    );
    if (watcher_ == null && poll <= TimeSpan.Zero) {
      logger_.LogInformation("Config reloading is disabled");
      return;
    }

    while (!stopping.IsCancellationRequested) {
      try {
        bool signaled = await WaitAsync(poll, stopping);
        if (signaled) {
          // Let multi-step writes finish, then handle the burst of events
          // as one change.
          await Task.Delay(debounce, time_, stopping);
          signal_.Reader.TryRead(out _);
        }

        if (!store_.HasChanged()) {
          continue;
        }

        // Reload only once the files have stopped changing, so that a file
        // being written in place (truncated, then filled) isn't read half
        // way and reported as broken. A change still in progress is picked
        // up by its next event or poll.
        string before = store_.CurrentFingerprint();
        await Task.Delay(debounce, time_, stopping);
        if (store_.CurrentFingerprint() == before) {
          store_.Reload();
        } else {
          Signal();
        }
      } catch (OperationCanceledException) when (stopping
                                                   .IsCancellationRequested) {
        return;
      } catch (Exception e) {
        // Never let the watcher die; the next poll tries again.
        logger_.LogError(e, "Checking the config for changes failed");
      }
    }
  }

  /// <summary>Waits for a file event or the poll interval; true for an event.</summary>
  private async Task<bool>
    WaitAsync(TimeSpan poll, CancellationToken stopping) {
    using CancellationTokenSource timeout =
      CancellationTokenSource.CreateLinkedTokenSource(stopping);
    if (poll > TimeSpan.Zero) {
      timeout.CancelAfter(poll);
    }

    try {
      return await signal_.Reader.WaitToReadAsync(timeout.Token);
    } catch (OperationCanceledException) when
      (!stopping.IsCancellationRequested) {
      return false;
    }
  }

  private FileSystemWatcher? CreateWatcher() {
    string? directory = Path.GetDirectoryName(store_.Loader.ConfigPath);
    if (directory == null || !Directory.Exists(directory)) {
      return null;
    }

    try {
      FileSystemWatcher watcher = new(directory) {
        IncludeSubdirectories = false,
        NotifyFilter = NotifyFilters.FileName |
                       NotifyFilters.DirectoryName |
                       NotifyFilters.LastWrite |
                       NotifyFilters.Size |
                       NotifyFilters.CreationTime
      };
      watcher.Changed += (_, _) => Signal();
      watcher.Created += (_, _) => Signal();
      watcher.Deleted += (_, _) => Signal();
      watcher.Renamed += (_, _) => Signal();
      watcher.Error += (_, e) => logger_.LogWarning(
        e.GetException(),
        "Watching {Directory} failed; changes are still found by polling",
        directory
      );
      watcher.EnableRaisingEvents = true;
      return watcher;
    } catch (Exception e) when (e is IOException or ArgumentException or
                                  PlatformNotSupportedException) {
      // inotify limits, unusual file systems: polling still works.
      logger_.LogWarning(
        e,
        "Can't watch {Directory}; changes are found by polling only",
        directory
      );
      return null;
    }
  }

  private void Signal() {
    signal_.Writer.TryWrite(true);
  }
}