namespace Dashi.Api.Catalog;

/// <summary>One thing wrong with the config file.</summary>
/// <param name="Path">
///   Where in the document, e.g. <c>ecosystems.npm.domains[1].host</c>;
///   empty for the document as a whole.
/// </param>
/// <param name="Line">1-based line, 0 when the problem has no position.</param>
/// <param name="Column">1-based column, 0 when the problem has no position.</param>
/// <param name="Message">What is wrong, never including a secret's value.</param>
public sealed record ConfigProblem(
  string Path,
  int Line,
  int Column,
  string Message
) {
  /// <summary>Like a compiler message: <c>file:line:column: path: message</c>.</summary>
  public string Format(string file) {
    string position = Line > 0 ? $"{file}:{Line}:{Column}" : file;
    return Path.Length > 0
             ? $"{position}: {Path}: {Message}"
             : $"{position}: {Message}";
  }

  public override string ToString() {
    string position = Line > 0 ? $"line {Line}" : "";
    string where = string.Join(
      " ",
      new[] {
        Path,
        position.Length > 0 ? $"({position})" : ""
      }.Where(part => part.Length > 0)
    );
    return where.Length > 0 ? $"{where}: {Message}" : Message;
  }
}

/// <summary>Collects problems while a config is read and checked.</summary>
internal sealed class ProblemList {
  private readonly List<ConfigProblem> problems_ = [];

  public int Count => problems_.Count;

  public void Add(string path, int line, int column, string message) {
    problems_.Add(new ConfigProblem(path, line, column, message));
  }

  public void Add(string path, YNode? node, string message) {
    Add(path, node?.Line ?? 0, node?.Column ?? 0, message);
  }

  /// <summary>Problems in file order (position-less ones last).</summary>
  public IReadOnlyList<ConfigProblem> Sorted() {
    return problems_.Select((problem, index) => (problem, index))
                    .OrderBy(
                      p => p.problem.Line == 0 ? int.MaxValue : p.problem.Line
                    )
                    .ThenBy(p => p.problem.Column)
                    .ThenBy(p => p.index)
                    .Select(p => p.problem)
                    .ToList();
  }
}