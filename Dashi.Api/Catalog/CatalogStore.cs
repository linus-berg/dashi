namespace Dashi.Api.Catalog;

/// <summary>What the last load attempt found, for the status page.</summary>
public sealed record LoadState(
  string ConfigPath,
  DateTimeOffset AttemptedAt,
  bool Success,
  IReadOnlyList<ConfigProblem> Problems,
  string Fingerprint,
  IReadOnlyList<string> ReferencedFiles
);

/// <summary>Thrown at startup when there is no valid config to serve.</summary>
public sealed class InvalidConfigException : Exception {
  public InvalidConfigException(string path,
                                IReadOnlyList<ConfigProblem> problems) : base(
    $"Config {path} is invalid ({problems.Count} problem(s))"
  ) {
    ConfigPath = path;
    Problems = problems;
  }

  public string ConfigPath { get; }

  public IReadOnlyList<ConfigProblem> Problems { get; }
}

/// <summary>
///   Holds the live catalog: the last config that loaded without problems.
///   An invalid change is recorded (and shown on the status page) but never
///   replaces it.
/// </summary>
public sealed class CatalogStore {
  private readonly Lock lock_ = new();
  private readonly ILogger<CatalogStore> logger_;
  private PortalCatalog? current_;
  private LoadState? state_;

  public CatalogStore(CatalogLoader loader, ILogger<CatalogStore> logger) {
    Loader = loader;
    logger_ = logger;
  }

  public CatalogLoader Loader { get; }

  /// <summary>The live catalog.</summary>
  public PortalCatalog Current =>
    Volatile.Read(ref current_) ??
    throw new InvalidOperationException("No config has been loaded");

  public bool IsLoaded => Volatile.Read(ref current_) != null;

  /// <summary>The last load attempt, successful or not.</summary>
  public LoadState? State => Volatile.Read(ref state_);

  /// <summary>Raised after a new catalog has been swapped in.</summary>
  public event Action<PortalCatalog>? Changed;

  /// <summary>True when the config or CA files differ from what was last read.</summary>
  public bool HasChanged() {
    LoadState? state = State;
    return state == null || CurrentFingerprint() != state.Fingerprint;
  }

  /// <summary>Hash of the config and CA files as they are on disk now.</summary>
  public string CurrentFingerprint() {
    return Loader.Fingerprint(State?.ReferencedFiles ?? []);
  }

  /// <summary>Loads the config file; swaps it in when it has no problems.</summary>
  public LoadState Reload() {
    PortalCatalog? swapped = null;
    LoadState state;
    lock (lock_) {
      CatalogLoadResult result = Loader.Load();
      state = new LoadState(
        Loader.ConfigPath,
        result.AttemptedAt,
        result.Success,
        result.Problems,
        result.Fingerprint,
        result.ReferencedFiles
      );
      Volatile.Write(ref state_, state);
      PortalCatalog? previous = Volatile.Read(ref current_);
      if (result.Catalog != null) {
        Volatile.Write(ref current_, result.Catalog);
        swapped = result.Catalog;
        LogLoaded(result.Catalog, previous);
      } else {
        LogInvalid(result, previous);
      }
    }

    if (swapped != null) {
      Changed?.Invoke(swapped);
    }

    return state;
  }

  private void LogLoaded(PortalCatalog catalog, PortalCatalog? previous) {
    logger_.LogInformation(
      "Loaded config {Path} (revision {Revision}, previously {Previous}): " +
      "{Summary}",
      Loader.ConfigPath,
      catalog.Revision,
      previous?.Revision ?? "none",
      ValidateCommand.Summary(catalog)
    );
  }

  private void LogInvalid(CatalogLoadResult result, PortalCatalog? previous) {
    string problems = string.Join("; ", result.Problems);
    if (previous == null) {
      logger_.LogError(
        "Config {Path} is invalid: {Problems}",
        Loader.ConfigPath,
        problems
      );
      return;
    }

    logger_.LogWarning(
      "Config {Path} is invalid; still serving revision " +
      "{Revision}: {Problems}",
      Loader.ConfigPath,
      previous.Revision,
      problems
    );
  }
}