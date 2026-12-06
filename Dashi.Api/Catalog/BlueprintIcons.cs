using System.Reflection;

namespace Dashi.Api.Catalog;

/// <summary>
///   The names of the Blueprint icons the web UI bundles. The list is
///   generated from the installed <c>@blueprintjs/icons</c> package
///   (<c>yarn icons</c> in <c>dashi-web</c>), and a frontend test fails when
///   it is out of date.
/// </summary>
internal static class BlueprintIcons {
  private const string C_RESOURCE_ = "Dashi.BlueprintIcons.txt";

  private static readonly Lazy<HashSet<string>> S_NAMES_ = new(Load);

  public static IReadOnlySet<string> Names => S_NAMES_.Value;

  public static bool Contains(string name) {
    return S_NAMES_.Value.Contains(name);
  }

  private static HashSet<string> Load() {
    using Stream stream =
      Assembly.GetExecutingAssembly().GetManifestResourceStream(C_RESOURCE_) ??
      throw new InvalidOperationException($"Missing resource {C_RESOURCE_}");
    using StreamReader reader = new(stream);
    return reader.ReadToEnd()
                 .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                 .Select(line => line.Trim())
                 .Where(line => line.Length > 0)
                 .ToHashSet(StringComparer.Ordinal);
  }
}