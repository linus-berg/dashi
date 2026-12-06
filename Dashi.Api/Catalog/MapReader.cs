namespace Dashi.Api.Catalog;

/// <summary>
///   Reads one YAML mapping of the config: reports unknown, duplicate and
///   missing keys and type mismatches, and hands out typed values. Every
///   problem goes to the shared <see cref="ProblemList" />; reading carries on
///   so that all problems are reported at once.
/// </summary>
internal sealed class MapReader {
  private readonly Dictionary<string, KeyValuePair<YScalar, YNode>> entries_;
  private readonly ProblemList problems_;

  private MapReader(YMapping node,
                    string path,
                    ProblemList problems,
                    Dictionary<string, KeyValuePair<YScalar, YNode>> entries) {
    Node = node;
    Path = path;
    problems_ = problems;
    entries_ = entries;
  }

  public YMapping Node { get; }

  public string Path { get; }

  /// <summary>
  ///   Opens <paramref name="node" /> as a mapping that may only contain
  ///   <paramref name="keys" />. Returns null (after reporting) when it is
  ///   not a mapping.
  /// </summary>
  public static MapReader? Open(YNode? node,
                                string path,
                                ProblemList problems,
                                IReadOnlyList<string> keys) {
    if (node is not YMapping mapping) {
      problems.Add(
        path,
        node,
        $"expected a mapping (key: value lines), found {node?.Describe() ?? "nothing"}"
      );
      return null;
    }

    Dictionary<string, KeyValuePair<YScalar, YNode>> entries =
      new(StringComparer.Ordinal);
    foreach (KeyValuePair<YScalar, YNode> entry in mapping.Entries) {
      string key = entry.Key.Value;
      string key_path = Combine(path, key);
      if (!keys.Contains(key)) {
        problems.Add(key_path, entry.Key, UnknownKeyMessage(key, keys));
        continue;
      }

      if (entries.TryGetValue(key, out KeyValuePair<YScalar, YNode> first)) {
        problems.Add(
          key_path,
          entry.Key,
          $"duplicate key '{key}' (first on line {first.Key.Line})"
        );
        continue;
      }

      entries[key] = entry;
    }

    return new MapReader(mapping, path, problems, entries);
  }

  public static string Combine(string path, string key) {
    return path.Length == 0 ? key : $"{path}.{key}";
  }

  public static string Index(string path, int index) {
    return $"{path}[{index}]";
  }

  public string ChildPath(string key) {
    return Combine(Path, key);
  }

  /// <summary>The value of <paramref name="key" />, or null when absent or YAML null.</summary>
  public YNode? Get(string key) {
    if (!entries_.TryGetValue(key, out KeyValuePair<YScalar, YNode> entry)) {
      return null;
    }

    return entry.Value is YScalar { IsNull: true } ? null : entry.Value;
  }

  /// <summary>The node to point at for problems with <paramref name="key" />.</summary>
  public YNode At(string key) {
    return entries_.TryGetValue(key, out KeyValuePair<YScalar, YNode> entry)
             ? entry.Value
             : Node;
  }

  public bool Has(string key) {
    return Get(key) != null;
  }

  public void Problem(string key, string message) {
    problems_.Add(ChildPath(key), At(key), message);
  }

  public void Missing(string key) {
    problems_.Add(
      ChildPath(key),
      Node,
      $"missing required field '{key}'"
    );
  }

  /// <summary>A text value; reports a problem when required and absent or empty.</summary>
  public string? Text(string key, bool required = false) {
    YNode? node = Get(key);
    if (node == null) {
      if (required) {
        Missing(key);
      }

      return null;
    }

    if (node is not YScalar scalar) {
      Problem(key, $"expected text, found {node.Describe()}");
      return null;
    }

    string value = scalar.Value.Trim();
    if (value.Length == 0) {
      if (required) {
        Problem(key, $"'{key}' must not be empty");
      }

      return null;
    }

    return value;
  }

  /// <summary>Like <see cref="Text" /> but keeps the value's own line breaks and spacing.</summary>
  public string? Block(string key) {
    YNode? node = Get(key);
    if (node == null) {
      return null;
    }

    if (node is not YScalar scalar) {
      Problem(key, $"expected text, found {node.Describe()}");
      return null;
    }

    string value = scalar.Value.TrimEnd();
    return value.Trim().Length == 0 ? null : value;
  }

  /// <summary><c>true</c> or <c>false</c>; null when absent.</summary>
  public bool? Flag(string key) {
    YNode? node = Get(key);
    if (node == null) {
      return null;
    }

    if (IsBoolean(node, out bool value)) {
      return value;
    }

    Problem(key, "expected true or false");
    return null;
  }

  /// <summary>A list of non-empty texts (a single text counts as a list of one).</summary>
  public List<string> TextList(string key) {
    List<string> values = [];
    YNode? node = Get(key);
    if (node == null) {
      return values;
    }

    if (node is YScalar single) {
      if (single.Value.Trim().Length > 0) {
        values.Add(single.Value.Trim());
      }

      return values;
    }

    if (node is not YSequence sequence) {
      Problem(key, $"expected a list, found {node.Describe()}");
      return values;
    }

    for (int i = 0; i < sequence.Items.Count; i++) {
      YNode item = sequence.Items[i];
      if (item is not YScalar scalar ||
          scalar.IsNull ||
          scalar.Value.Trim().Length == 0) {
        problems_.Add(
          Index(ChildPath(key), i),
          item,
          $"expected text, found {item.Describe()}"
        );
        continue;
      }

      values.Add(scalar.Value.Trim());
    }

    return values;
  }

  /// <summary>An absolute http(s) URL without credentials.</summary>
  public Uri? Url(string key, bool required = false) {
    string? text = Text(key, required);
    if (text == null) {
      return null;
    }

    if (!TryParseUrl(text, out Uri? url, out string error)) {
      Problem(key, error);
      return null;
    }

    return url;
  }

  public static bool IsBoolean(YNode node, out bool value) {
    value = false;
    if (node is not YScalar { IsPlain: true } scalar) {
      return false;
    }

    switch (scalar.Value) {
      case "true" or "True" or "TRUE":
        value = true;
        return true;
      case "false" or "False" or "FALSE":
        return true;
      default:
        return false;
    }
  }

  public static bool TryParseUrl(string text, out Uri? url, out string error) {
    url = null;
    if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? parsed) ||
        parsed.Scheme != Uri.UriSchemeHttp &&
        parsed.Scheme != Uri.UriSchemeHttps ||
        parsed.Host.Length == 0) {
      error = $"not an absolute http(s) URL: '{Shorten(text)}'";
      return false;
    }

    if (parsed.UserInfo.Length > 0) {
      error = "URLs must not contain user names or passwords";
      return false;
    }

    url = parsed;
    error = "";
    return true;
  }

  public static string Shorten(string text) {
    return text.Length <= 80 ? text : $"{text[..77]}...";
  }

  private static string UnknownKeyMessage(string key,
                                          IReadOnlyList<string> keys) {
    if (SecretDetector.KeyLooksLikeSecret(key)) {
      return
        $"'{key}' looks like a credential: the config is public and must not contain secrets";
    }

    string? suggestion = Suggest(key, keys);
    string allowed = string.Join(", ", keys);
    return suggestion != null
             ? $"unknown key '{key}' (did you mean '{suggestion}'?)"
             : $"unknown key '{key}' (allowed: {allowed})";
  }

  /// <summary>The closest of <paramref name="candidates" />, if it is close enough.</summary>
  public static string? Suggest(string value,
                                IEnumerable<string> candidates) {
    string? best = null;
    int best_distance = int.MaxValue;
    foreach (string candidate in candidates) {
      int distance = Distance(
        value.ToLowerInvariant(),
        candidate.ToLowerInvariant()
      );
      if (distance < best_distance) {
        best = candidate;
        best_distance = distance;
      }
    }

    int allowed = Math.Max(1, Math.Min(3, value.Length / 3));
    return best_distance <= allowed ? best : null;
  }

  /// <summary>Edit distance where swapping two neighbours counts as one edit.</summary>
  private static int Distance(string a, string b) {
    int[,] d = new int[a.Length + 1, b.Length + 1];
    for (int i = 0; i <= a.Length; i++) {
      d[i, 0] = i;
    }

    for (int j = 0; j <= b.Length; j++) {
      d[0, j] = j;
    }

    for (int i = 1; i <= a.Length; i++) {
      for (int j = 1; j <= b.Length; j++) {
        int cost = a[i - 1] == b[j - 1] ? 0 : 1;
        d[i, j] = Math.Min(
          Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
          d[i - 1, j - 1] + cost
        );
        if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) {
          d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
        }
      }
    }

    return d[a.Length, b.Length];
  }
}