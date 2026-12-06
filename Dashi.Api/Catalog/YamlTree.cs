using System.Diagnostics.CodeAnalysis;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;

namespace Dashi.Api.Catalog;

/// <summary>A node of a parsed YAML document, with its position.</summary>
internal abstract class YNode {
  protected YNode(int line, int column) {
    Line = line;
    Column = column;
  }

  public int Line { get; }

  public int Column { get; }

  /// <summary>What the node is, for messages ("a list", "text").</summary>
  public abstract string Describe();
}

internal sealed class YScalar : YNode {
  public YScalar(string value, bool plain, int line, int column) : base(
    line,
    column
  ) {
    Value = value;
    IsPlain = plain;
  }

  public string Value { get; }

  /// <summary>
  ///   Unquoted and untagged, so <c>true</c>, <c>null</c> and numbers have
  ///   their YAML meaning. Quoted scalars are always text.
  /// </summary>
  public bool IsPlain { get; }

  public bool IsNull =>
    IsPlain && Value is "" or "~" or "null" or "Null" or "NULL";

  public override string Describe() {
    return IsNull ? "nothing" : "text";
  }
}

internal sealed class YSequence : YNode {
  public YSequence(List<YNode> items, int line, int column) : base(
    line,
    column
  ) {
    Items = items;
  }

  public List<YNode> Items { get; }

  public override string Describe() {
    return "a list";
  }
}

internal sealed class YMapping : YNode {
  public YMapping(List<KeyValuePair<YScalar, YNode>> entries,
                  int line,
                  int column) : base(line, column) {
    Entries = entries;
  }

  /// <summary>Entries in file order. Duplicate keys are kept, for reporting.</summary>
  public List<KeyValuePair<YScalar, YNode>> Entries { get; }

  public override string Describe() {
    return "a mapping";
  }
}

/// <summary>
///   Builds a <see cref="YNode" /> tree from YAML text. Unlike YamlDotNet's
///   representation model, it keeps duplicate keys (so they can be reported
///   along with every other problem) and records every node's line.
/// </summary>
internal static class YamlTree {
  private const int C_MAX_DEPTH_ = 64;

  /// <summary>Parses one YAML document; returns null after a syntax error.</summary>
  public static YNode? Parse(string text, ProblemList problems) {
    try {
      Parser parser = new(new StringReader(text));
      parser.Consume<StreamStart>();
      if (parser.Current is StreamEnd) {
        problems.Add("", 1, 1, "the file is empty");
        return null;
      }

      parser.Consume<DocumentStart>();
      Dictionary<string, YNode> anchors = new(StringComparer.Ordinal);
      YNode root = ParseNode(parser, anchors, 0);
      parser.Consume<DocumentEnd>();
      if (parser.Current is DocumentStart next) {
        problems.Add(
          "",
          LineOf(next.Start),
          ColumnOf(next.Start),
          "only one YAML document is allowed (remove the second '---')"
        );
        return null;
      }

      return root;
    } catch (YamlException e) {
      problems.Add(
        "",
        LineOf(e.Start),
        ColumnOf(e.Start),
        $"YAML syntax error: {Describe(e)}"
      );
      return null;
    }
  }

  private static YNode ParseNode(IParser parser,
                                 Dictionary<string, YNode> anchors,
                                 int depth) {
    if (depth > C_MAX_DEPTH_) {
      ParsingEvent current = parser.Current!;
      throw new YamlException(
        current.Start,
        current.End,
        "the document is nested too deeply"
      );
    }

    if (TryTake(parser, out AnchorAlias? alias)) {
      if (anchors.TryGetValue(alias.Value.Value, out YNode? target)) {
        return target;
      }

      throw new YamlException(
        alias.Start,
        alias.End,
        $"unknown alias *{alias.Value.Value}"
      );
    }

    if (TryTake(parser, out Scalar? scalar)) {
      YScalar node = new(
        scalar.Value,
        scalar is { Style: ScalarStyle.Plain, Tag.IsEmpty: true },
        LineOf(scalar.Start),
        ColumnOf(scalar.Start)
      );
      Remember(anchors, scalar.Anchor, node);
      return node;
    }

    if (TryTake(parser, out SequenceStart? sequence_start)) {
      List<YNode> items = [];
      YSequence node = new(
        items,
        LineOf(sequence_start.Start),
        ColumnOf(sequence_start.Start)
      );
      Remember(anchors, sequence_start.Anchor, node);
      while (!TryTake(parser, out SequenceEnd? _)) {
        items.Add(ParseNode(parser, anchors, depth + 1));
      }

      return node;
    }

    if (TryTake(parser, out MappingStart? mapping_start)) {
      List<KeyValuePair<YScalar, YNode>> entries = [];
      YMapping node = new(
        entries,
        LineOf(mapping_start.Start),
        ColumnOf(mapping_start.Start)
      );
      Remember(anchors, mapping_start.Anchor, node);
      while (!TryTake(parser, out MappingEnd? _)) {
        ParsingEvent key_event = parser.Current!;
        YNode key = ParseNode(parser, anchors, depth + 1);
        YNode value = ParseNode(parser, anchors, depth + 1);
        if (key is not YScalar scalar_key) {
          throw new YamlException(
            key_event.Start,
            key_event.End,
            "keys must be plain text"
          );
        }

        entries.Add(new KeyValuePair<YScalar, YNode>(scalar_key, value));
      }

      return node;
    }

    ParsingEvent unexpected = parser.Current!;
    throw new YamlException(
      unexpected.Start,
      unexpected.End,
      $"unexpected {unexpected.GetType().Name}"
    );
  }

  /// <summary>Consumes the current event when it is a <typeparamref name="T" />.</summary>
  private static bool TryTake<T>(IParser parser,
                                 [NotNullWhen(true)] out T? value)
    where T : ParsingEvent {
    if (parser.Current is T current) {
      parser.MoveNext();
      value = current;
      return true;
    }

    value = null;
    return false;
  }

  private static void Remember(Dictionary<string, YNode> anchors,
                               AnchorName anchor,
                               YNode node) {
    if (!anchor.IsEmpty) {
      anchors[anchor.Value] = node;
    }
  }

  private static string Describe(YamlException e) {
    // YamlDotNet prefixes messages with the position, which the problem
    // already carries.
    string message = e.InnerException?.Message ?? e.Message;
    int marker = message.IndexOf("): ", StringComparison.Ordinal);
    if (message.StartsWith("(Line:", StringComparison.Ordinal) &&
        marker > 0) {
      message = message[(marker + 3)..];
    }

    return message.TrimEnd('.');
  }

  private static int LineOf(Mark mark) {
    return (int)Math.Max(1, mark.Line);
  }

  private static int ColumnOf(Mark mark) {
    return (int)Math.Max(1, mark.Column);
  }
}