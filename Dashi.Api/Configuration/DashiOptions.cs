namespace Dashi.Api.Configuration;

/// <summary>Server settings (configuration section <c>Dashi</c>).</summary>
public sealed class DashiOptions {
  public const string C_SECTION = "Dashi";
  public const string C_DEFAULT_CONFIG_PATH = "/etc/dashi/dashi.yaml";
  public const string C_CONFIG_VARIABLE = "DASHI_CONFIG";
  public const string C_ICONS_VARIABLE = "DASHI_ICONS";

  /// <summary>
  ///   The YAML file that describes the portal. When empty,
  ///   <c>DASHI_CONFIG</c> and then <c>/etc/dashi/dashi.yaml</c> are used.
  /// </summary>
  public string? ConfigPath { get; set; }

  /// <summary>
  ///   Directory with the icon files the config refers to. When empty,
  ///   <c>DASHI_ICONS</c> and then <c>icons</c> next to the config file are
  ///   used.
  /// </summary>
  public string? IconsPath { get; set; }

  /// <summary>
  ///   Directory with the built web UI. When empty, the application's web
  ///   root (<c>wwwroot</c>) is used.
  /// </summary>
  public string? WebRoot { get; set; }

  public ReloadOptions Reload { get; set; } = new();

  public ProbeOptions Probe { get; set; } = new();

  /// <summary>The config file to load, after defaults.</summary>
  public string GetConfigPath() {
    return ResolveConfigPath(ConfigPath);
  }

  /// <summary>The icons directory to use, after defaults.</summary>
  public string GetIconsPath() {
    return ResolveIconsPath(IconsPath, GetConfigPath());
  }

  public static string ResolveConfigPath(string? configured) {
    string? path = FirstNonEmpty(
      configured,
      Environment.GetEnvironmentVariable(C_CONFIG_VARIABLE)
    );
    return Path.GetFullPath(path ?? C_DEFAULT_CONFIG_PATH);
  }

  public static string ResolveIconsPath(string? configured,
                                        string config_path) {
    string? path = FirstNonEmpty(
      configured,
      Environment.GetEnvironmentVariable(C_ICONS_VARIABLE)
    );
    if (path != null) {
      return Path.GetFullPath(path);
    }

    string directory = Path.GetDirectoryName(config_path) ?? ".";
    return Path.GetFullPath(Path.Combine(directory, "icons"));
  }

  private static string? FirstNonEmpty(params string?[] values) {
    foreach (string? value in values) {
      if (!string.IsNullOrWhiteSpace(value)) {
        return value.Trim();
      }
    }

    return null;
  }
}

/// <summary>How config changes are noticed (section <c>Dashi:Reload</c>).</summary>
public sealed class ReloadOptions {
  /// <summary>
  ///   Watch the config file's directory for changes. Watching the directory,
  ///   not the file, also catches editors that replace the file and
  ///   Kubernetes ConfigMap updates (a symlink swap).
  /// </summary>
  public bool Watch { get; set; } = true;

  /// <summary>
  ///   How often (seconds) the config and CA files are re-read and compared
  ///   by content, which catches what watching misses (bind mounts, network
  ///   file systems). <c>0</c> disables polling.
  /// </summary>
  public double PollSeconds { get; set; } = 5;

  /// <summary>
  ///   How long (milliseconds) to wait after a change event before
  ///   reloading, so that a file written in several steps is complete.
  /// </summary>
  public int DebounceMilliseconds { get; set; } = 250;
}

/// <summary>Health checks (section <c>Dashi:Probe</c>).</summary>
public sealed class ProbeOptions {
  /// <summary>Seconds between two rounds of checks; also the UI's refresh interval.</summary>
  public double IntervalSeconds { get; set; } = 20;

  /// <summary>Seconds a single check may take before it counts as down.</summary>
  public double TimeoutSeconds { get; set; } = 5;

  /// <summary>Checks running at the same time.</summary>
  public int Concurrency { get; set; } = 8;

  /// <summary>
  ///   Also check every spoofed domain from the server (any HTTP response
  ///   counts as reachable).
  /// </summary>
  public bool Domains { get; set; } = true;
}