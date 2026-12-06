using Dashi.Api.Catalog;
using Dashi.Api.Configuration;

namespace Dashi.Api;

/// <summary>
///   <c>Dashi.Api --validate FILE [--icons DIR]</c>: checks a config file
///   the way the server would and exits, for CI and deployment tooling.
/// </summary>
public static class ValidateCommand {
  public const int C_OK = 0;
  public const int C_INVALID = 1;
  public const int C_USAGE = 2;

  public static int Run(IReadOnlyList<string> args,
                        TextWriter output,
                        TextWriter errors) {
    string? file = null;
    string? icons = null;
    for (int i = 0; i < args.Count; i++) {
      if (args[i] == "--icons" && i + 1 < args.Count) {
        icons = args[++i];
      } else if (file == null &&
                 !args[i].StartsWith("--", StringComparison.Ordinal)) {
        file = args[i];
      } else {
        return Usage(errors);
      }
    }

    if (file == null) {
      return Usage(errors);
    }

    string config_path = Path.GetFullPath(file);
    CatalogLoader loader = new(
      config_path,
      DashiOptions.ResolveIconsPath(icons, config_path),
      TimeProvider.System
    );
    CatalogLoadResult result = loader.Load();
    if (!result.Success) {
      WriteProblems(errors, file, result.Problems);
      return C_INVALID;
    }

    PortalCatalog catalog = result.Catalog!;
    output.WriteLine($"{file}: OK ({Summary(catalog)})");
    return C_OK;
  }

  public static void WriteProblems(TextWriter errors,
                                   string file,
                                   IReadOnlyList<ConfigProblem> problems) {
    foreach (ConfigProblem problem in problems) {
      errors.WriteLine(problem.Format(file));
    }

    errors.WriteLine(
      $"{file}: {problems.Count} problem{(problems.Count == 1 ? "" : "s")}"
    );
  }

  /// <summary>"7 services, 11 ecosystems, ..." for messages.</summary>
  public static string Summary(PortalCatalog catalog) {
    return string.Join(
      ", ",
      Count(catalog.Services.Count, "service"),
      Count(catalog.Ecosystems.Count, "ecosystem"),
      Count(catalog.Domains.Count, "domain"),
      Count(catalog.Links.Count, "link"),
      Count(catalog.Cas.Count, "CA file")
    );
  }

  private static string Count(int count, string noun) {
    return $"{count} {noun}{(count == 1 ? "" : "s")}";
  }

  private static int Usage(TextWriter errors) {
    errors.WriteLine("Usage: Dashi.Api --validate FILE [--icons DIR]");
    return C_USAGE;
  }
}