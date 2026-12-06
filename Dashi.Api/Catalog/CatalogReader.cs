using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Dashi.Api.Catalog;

/// <summary>The outcome of reading a config file.</summary>
public sealed class CatalogReadResult {
  /// <summary>The catalog, or null when there are problems.</summary>
  public PortalCatalog? Catalog { get; init; }

  public required IReadOnlyList<ConfigProblem> Problems { get; init; }

  /// <summary>CA files the config refers to (absolute), for change detection.</summary>
  public required IReadOnlyList<string> ReferencedFiles { get; init; }
}

/// <summary>
///   Turns the YAML text of a config file into a <see cref="PortalCatalog" />,
///   checking everything section 5.3 of the design asks for: unknown keys,
///   missing fields, duplicate IDs, unknown references, conflicting domains,
///   invalid URLs and hosts, unknown icons, missing or invalid CA files and
///   anything that looks like a secret.
/// </summary>
internal sealed partial class CatalogReader {
  public const string C_DEFAULT_TITLE = "Developer services";
  public const string C_DEFAULT_HEALTH_PATH = "/health/ready";
  public const string C_DEFAULT_ECOSYSTEM_CATEGORY = "Other";
  public const string C_DEFAULT_LINK_CATEGORY = "Links";

  /// <summary>Values allowed for a service's <c>protocol</c> (for package lookup).</summary>
  public static readonly string[] S_PROTOCOLS = [
    "npm",
    "nuget",
    "jetbrains",
    "oci"
  ];

  private static readonly string[] S_ROOT_KEYS_ = [
    "title",
    "notice",
    "categories",
    "request",
    "services",
    "ecosystems",
    "links",
    "ca"
  ];

  private static readonly string[] S_NOTICE_KEYS_ = ["level", "text"];

  private static readonly string[] S_SERVICE_KEYS_ = [
    "title",
    "url",
    "health",
    "docs",
    "icon",
    "description",
    "protocol"
  ];

  private static readonly string[] S_ECOSYSTEM_KEYS_ = [
    "title",
    "category",
    "icon",
    "service",
    "description",
    "clients",
    "domains",
    "setup",
    "notes",
    "limitations",
    "request",
    "docs"
  ];

  private static readonly string[] S_DOMAIN_KEYS_ = [
    "host",
    "note",
    "probe",
    "service"
  ];

  private static readonly string[] S_SETUP_KEYS_ = ["label", "code", "note"];

  private static readonly string[] S_LINK_KEYS_ = [
    "id",
    "title",
    "url",
    "category",
    "description",
    "icon",
    "health",
    "featured",
    "keywords"
  ];

  private static readonly string[] S_CA_KEYS_ = [
    "name",
    "title",
    "file",
    "description"
  ];

  private static readonly string[] S_ICON_EXTENSIONS_ = [
    ".svg",
    ".png",
    ".webp",
    ".jpg",
    ".jpeg",
    ".gif",
    ".ico"
  ];

  private readonly List<byte[]> ca_contents_ = [];
  private readonly string config_directory_;
  private readonly string icons_directory_;
  private readonly ProblemList problems_ = new();
  private readonly List<string> referenced_files_ = [];

  private CatalogReader(string config_directory, string icons_directory) {
    config_directory_ = config_directory;
    icons_directory_ = icons_directory;
  }

  /// <summary>Reads and checks a config.</summary>
  /// <param name="text">The YAML text.</param>
  /// <param name="config_path">The config file, for resolving relative CA paths.</param>
  /// <param name="icons_directory">Where icon files are looked up.</param>
  /// <param name="now">The load time recorded in the catalog.</param>
  public static CatalogReadResult Read(string text,
                                       string config_path,
                                       string icons_directory,
                                       DateTimeOffset now) {
    CatalogReader reader = new(
      Path.GetDirectoryName(Path.GetFullPath(config_path)) ?? ".",
      icons_directory
    );
    PortalCatalog? catalog = reader.ReadCatalog(text, now);
    return new CatalogReadResult {
      Catalog = reader.problems_.Count == 0 ? catalog : null,
      Problems = reader.problems_.Sorted(),
      ReferencedFiles = reader.referenced_files_
    };
  }

  private PortalCatalog? ReadCatalog(string text, DateTimeOffset now) {
    YNode? root = YamlTree.Parse(text, problems_);
    if (root == null) {
      return null;
    }

    FindSecrets(root, "");
    MapReader? map = MapReader.Open(root, "", problems_, S_ROOT_KEYS_);
    if (map == null) {
      return null;
    }

    string title = map.Text("title") ?? C_DEFAULT_TITLE;
    Notice? notice = ReadNotice(map);
    List<string> categories = ReadCategories(map);
    Uri? request = map.Url("request");
    List<ServiceEntry> services = ReadServices(map);
    List<DomainEntry> domains = [];
    List<EcosystemEntry> ecosystems = ReadEcosystems(map, services, domains);
    List<LinkEntry> links = ReadLinks(map);
    List<CaEntry> cas = ReadCas(map);

    return new PortalCatalog {
      Title = title,
      Notice = notice,
      Categories = OrderCategories(categories, ecosystems, links),
      Request = request,
      Services = services,
      Ecosystems = ecosystems,
      Domains = domains,
      Links = links,
      Cas = cas,
      Revision = ComputeRevision(text),
      LoadedAt = now
    };
  }

  private Notice? ReadNotice(MapReader map) {
    YNode? node = map.Get("notice");
    if (node == null) {
      return null;
    }

    // A plain text notice is an info notice.
    if (node is YScalar scalar) {
      string value = scalar.Value.Trim();
      return value.Length == 0 ? null : new Notice(NoticeLevel.INFO, value);
    }

    MapReader? notice = MapReader.Open(
      node,
      map.ChildPath("notice"),
      problems_,
      S_NOTICE_KEYS_
    );
    if (notice == null) {
      return null;
    }

    string? text = notice.Block("text");
    if (text == null) {
      notice.Missing("text");
    }

    string level_text = notice.Text("level") ?? "info";
    NoticeLevel level;
    switch (level_text) {
      case "info":
        level = NoticeLevel.INFO;
        break;
      case "warning":
        level = NoticeLevel.WARNING;
        break;
      case "danger":
        level = NoticeLevel.DANGER;
        break;
      default:
        notice.Problem(
          "level",
          $"unknown level '{level_text}' (use info, warning or danger)"
        );
        level = NoticeLevel.INFO;
        break;
    }

    return text == null ? null : new Notice(level, text);
  }

  private List<string> ReadCategories(MapReader map) {
    List<string> categories = map.TextList("categories");
    List<string> unique = [];
    foreach (string category in categories) {
      if (unique.Contains(category, StringComparer.Ordinal)) {
        map.Problem("categories", $"category '{category}' is listed twice");
        continue;
      }

      unique.Add(category);
    }

    return unique;
  }

  private List<ServiceEntry> ReadServices(MapReader map) {
    List<ServiceEntry> services = [];
    foreach ((YScalar key, YNode node) in Entries(map, "services")) {
      string id = key.Value;
      string path = MapReader.Combine(map.ChildPath("services"), id);
      if (!CheckId(id, path, key, "service")) {
        continue;
      }

      MapReader? service = MapReader.Open(
        node,
        path,
        problems_,
        S_SERVICE_KEYS_
      );
      if (service == null) {
        continue;
      }

      string? title = service.Text("title", true);
      Uri? url = service.Url("url", true);
      Uri? health = url == null ? null : ReadHealth(service, url, true);
      Uri? docs = service.Url("docs");
      IconRef? icon = ReadIcon(service);
      string? description = service.Text("description");
      string? protocol = service.Text("protocol");
      if (protocol != null && !S_PROTOCOLS.Contains(protocol)) {
        service.Problem(
          "protocol",
          $"unknown protocol '{protocol}' (use {string.Join(", ", S_PROTOCOLS)})"
        );
      }

      if (title == null || url == null) {
        continue;
      }

      services.Add(
        new ServiceEntry {
          Id = id,
          Title = title,
          Url = url,
          HealthUrl = health,
          Docs = docs,
          Icon = icon,
          Description = description,
          Protocol = protocol
        }
      );
    }

    return services;
  }

  /// <summary>
  ///   <c>health</c> of a service or link: <c>true</c> (the default URL),
  ///   <c>false</c>, a path on the entry's host, or an absolute URL.
  /// </summary>
  private Uri? ReadHealth(MapReader map, Uri url, bool default_enabled) {
    YNode? node = map.Get("health");
    Uri default_url = default_enabled
                        ? new Uri(url, C_DEFAULT_HEALTH_PATH)
                        : url;
    if (node == null) {
      return default_enabled ? default_url : null;
    }

    if (MapReader.IsBoolean(node, out bool enabled)) {
      return enabled ? default_url : null;
    }

    string? text = map.Text("health");
    if (text == null) {
      return null;
    }

    if (text.StartsWith('/')) {
      return new Uri(url, text);
    }

    if (!MapReader.TryParseUrl(text, out Uri? absolute, out string error)) {
      map.Problem("health", $"{error} (or use true, false or a /path)");
      return null;
    }

    return absolute;
  }

  private List<EcosystemEntry> ReadEcosystems(MapReader map,
                                              List<ServiceEntry> services,
                                              List<DomainEntry> domains) {
    HashSet<string> service_ids = services.Select(s => s.Id).ToHashSet();
    HashSet<string> declared_services = DeclaredIds(map, "services");
    Dictionary<string, (string Ecosystem, int Line)> claimed =
      new(StringComparer.Ordinal);
    List<EcosystemEntry> ecosystems = [];
    foreach ((YScalar key, YNode node) in Entries(map, "ecosystems")) {
      string id = key.Value;
      string path = MapReader.Combine(map.ChildPath("ecosystems"), id);
      if (!CheckId(id, path, key, "ecosystem")) {
        continue;
      }

      MapReader? ecosystem = MapReader.Open(
        node,
        path,
        problems_,
        S_ECOSYSTEM_KEYS_
      );
      if (ecosystem == null) {
        continue;
      }

      string? title = ecosystem.Text("title", true);
      string? service = ecosystem.Text("service");
      if (service != null &&
          !CheckServiceReference(
            ecosystem,
            "service",
            service,
            declared_services
          )) {
        service = null;
      }

      ReadDomains(
        ecosystem,
        id,
        service,
        ecosystem.Has("service"),
        declared_services,
        service_ids,
        claimed,
        domains
      );
      EcosystemEntry entry = new() {
        Id = id,
        Title = title ?? id,
        Category = ecosystem.Text("category") ?? C_DEFAULT_ECOSYSTEM_CATEGORY,
        Icon = ReadIcon(ecosystem),
        ServiceId = service,
        Description = ecosystem.Text("description"),
        Clients = ecosystem.TextList("clients"),
        Setup = ReadSetup(ecosystem),
        Notes = ecosystem.Block("notes"),
        Limitations = ecosystem.TextList("limitations"),
        Request = ecosystem.Url("request"),
        Docs = ecosystem.Url("docs")
      };
      if (title != null) {
        ecosystems.Add(entry);
      }
    }

    return ecosystems;
  }

  private bool CheckServiceReference(MapReader map,
                                     string key,
                                     string service,
                                     HashSet<string> declared_services) {
    if (declared_services.Contains(service)) {
      return true;
    }

    string? suggestion = MapReader.Suggest(service, declared_services);
    map.Problem(
      key,
      suggestion != null
        ? $"unknown service '{service}' (did you mean '{suggestion}'?)"
        : $"unknown service '{service}' (services: {string.Join(", ", declared_services.Order())})"
    );
    return false;
  }

  private void ReadDomains(MapReader ecosystem,
                           string ecosystem_id,
                           string? default_service,
                           bool names_service,
                           HashSet<string> declared_services,
                           HashSet<string> service_ids,
                           Dictionary<string, (string Ecosystem, int Line)>
                             claimed,
                           List<DomainEntry> domains) {
    YNode? node = ecosystem.Get("domains");
    if (node == null) {
      return;
    }

    string list_path = ecosystem.ChildPath("domains");
    if (node is not YSequence sequence) {
      ecosystem.Problem("domains", $"expected a list, found {node.Describe()}");
      return;
    }

    for (int i = 0; i < sequence.Items.Count; i++) {
      YNode item = sequence.Items[i];
      string path = MapReader.Index(list_path, i);
      string? host_text;
      string? note = null;
      string? service = default_service;
      YNode host_node = item;
      MapReader? map = null;
      if (item is YScalar scalar) {
        host_text = scalar.Value.Trim();
      } else {
        map = MapReader.Open(item, path, problems_, S_DOMAIN_KEYS_);
        if (map == null) {
          continue;
        }

        host_text = map.Text("host", true);
        host_node = map.At("host");
        note = map.Text("note");
        string? own_service = map.Text("service");
        if (own_service != null) {
          service = CheckServiceReference(
                      map,
                      "service",
                      own_service,
                      declared_services
                    )
                      ? own_service
                      : null;
        }

        path = map.ChildPath("host");
      }

      if (string.IsNullOrEmpty(host_text)) {
        if (map == null) {
          problems_.Add(path, item, "expected a host name");
        }

        continue;
      }

      if (!HostNames.TryParseDomain(
            host_text,
            out string host,
            out string prefix,
            out string error
          )) {
        problems_.Add(
          path,
          host_node,
          $"invalid domain '{MapReader.Shorten(host_text)}': {error}"
        );
        continue;
      }

      string id = host + prefix;
      if (claimed.TryGetValue(id, out (string Ecosystem, int Line) owner)) {
        problems_.Add(
          path,
          host_node,
          owner.Ecosystem == ecosystem_id
            ? $"{id} is listed twice (also on line {owner.Line})"
            : $"{id} is already claimed by ecosystem '{owner.Ecosystem}' (line {owner.Line})"
        );
        continue;
      }

      claimed[id] = (ecosystem_id, host_node.Line);
      Uri? probe = ReadProbe(map, host, prefix);
      if (service == null) {
        // An unknown service has been reported already.
        if (!names_service && (map == null || !map.Has("service"))) {
          problems_.Add(
            path,
            host_node,
            $"no service answers {id}: set 'service' on the ecosystem or the domain"
          );
        }

        continue;
      }

      if (!service_ids.Contains(service)) {
        // The service is declared but has problems of its own.
        continue;
      }

      domains.Add(
        new DomainEntry {
          Id = id,
          Host = host,
          Path = prefix,
          EcosystemId = ecosystem_id,
          ServiceId = service,
          Note = note,
          ProbeUrl = probe
        }
      );
    }
  }

  /// <summary>
  ///   <c>probe</c> of a domain: a path on the domain's host, an absolute
  ///   https URL (the way to check a wildcard), or <c>false</c>. By default
  ///   the domain itself is requested; wildcards aren't checked.
  /// </summary>
  private Uri? ReadProbe(MapReader? map, string host, string prefix) {
    bool wildcard = host.StartsWith("*.", StringComparison.Ordinal);
    Uri? default_probe = wildcard
                           ? null
                           : new Uri(
                             $"https://{host}{(prefix.Length > 0 ? prefix : "/")}"
                           );
    YNode? node = map?.Get("probe");
    if (map == null || node == null) {
      return default_probe;
    }

    if (MapReader.IsBoolean(node, out bool enabled)) {
      if (enabled && wildcard) {
        map.Problem(
          "probe",
          "a wildcard can't be checked as such: give an https URL on one of its hosts"
        );
      }

      return enabled ? default_probe : null;
    }

    string? text = map.Text("probe");
    if (text == null) {
      return default_probe;
    }

    if (text.StartsWith('/')) {
      if (wildcard) {
        map.Problem(
          "probe",
          "a wildcard needs an absolute https URL on one of its hosts, not a path"
        );
        return null;
      }

      if (!Uri.TryCreate(
            $"https://{host}{text}",
            UriKind.Absolute,
            out Uri? url
          )) {
        map.Problem("probe", $"invalid path '{MapReader.Shorten(text)}'");
        return null;
      }

      return url;
    }

    if (!MapReader.TryParseUrl(text, out Uri? absolute, out string error) ||
        absolute!.Scheme != Uri.UriSchemeHttps) {
      map.Problem(
        "probe",
        error.Length > 0
          ? $"{error} (or a /path, or false)"
          : "the probe URL must use https, like the clients do"
      );
      return null;
    }

    if (!HostNames.Matches(host, absolute.Host.ToLowerInvariant()) ||
        !absolute.IsDefaultPort) {
      map.Problem(
        "probe",
        $"the probe URL must be on {host} (port 443)"
      );
      return null;
    }

    return absolute;
  }

  private List<SetupSnippet> ReadSetup(MapReader ecosystem) {
    List<SetupSnippet> snippets = [];
    YNode? node = ecosystem.Get("setup");
    if (node == null) {
      return snippets;
    }

    if (node is not YSequence sequence) {
      ecosystem.Problem("setup", $"expected a list, found {node.Describe()}");
      return snippets;
    }

    for (int i = 0; i < sequence.Items.Count; i++) {
      MapReader? snippet = MapReader.Open(
        sequence.Items[i],
        MapReader.Index(ecosystem.ChildPath("setup"), i),
        problems_,
        S_SETUP_KEYS_
      );
      if (snippet == null) {
        continue;
      }

      string? label = snippet.Text("label", true);
      string? code = snippet.Block("code");
      if (code == null) {
        snippet.Missing("code");
      }

      string? note = snippet.Block("note");
      if (label != null && code != null) {
        snippets.Add(new SetupSnippet(label, code, note));
      }
    }

    return snippets;
  }

  private List<LinkEntry> ReadLinks(MapReader map) {
    List<LinkEntry> links = [];
    YNode? node = map.Get("links");
    if (node == null) {
      return links;
    }

    if (node is not YSequence sequence) {
      map.Problem("links", $"expected a list, found {node.Describe()}");
      return links;
    }

    Dictionary<string, int> ids = new(StringComparer.Ordinal);
    for (int i = 0; i < sequence.Items.Count; i++) {
      MapReader? link = MapReader.Open(
        sequence.Items[i],
        MapReader.Index(map.ChildPath("links"), i),
        problems_,
        S_LINK_KEYS_
      );
      if (link == null) {
        continue;
      }

      string? title = link.Text("title", true);
      Uri? url = link.Url("url", true);
      string? explicit_id = link.Text("id");
      string id = explicit_id ?? Slug(title ?? "");
      if (explicit_id != null &&
          !CheckId(explicit_id, link.ChildPath("id"), link.At("id"), "link")) {
        continue;
      }

      if (id.Length > 0) {
        if (ids.TryGetValue(id, out int first_line)) {
          problems_.Add(
            explicit_id != null
              ? link.ChildPath("id")
              : link.ChildPath("title"),
            explicit_id != null ? link.At("id") : link.At("title"),
            $"duplicate link ID '{id}' (first on line {first_line}); give one of them an 'id'"
          );
          continue;
        }

        ids[id] = link.Node.Line;
      } else if (title != null) {
        link.Problem(
          "title",
          "the title has no letters or digits for an ID; add an 'id'"
        );
      }

      Uri? health = url == null ? null : ReadHealth(link, url, false);
      LinkEntry entry = new() {
        Id = id,
        Title = title ?? "",
        Url = url ?? new Uri("about:blank"),
        Category = link.Text("category") ?? C_DEFAULT_LINK_CATEGORY,
        Description = link.Text("description"),
        Icon = ReadIcon(link),
        HealthUrl = health,
        Featured = link.Flag("featured") ?? false,
        Keywords = link.TextList("keywords")
      };
      if (title != null && url != null && id.Length > 0) {
        links.Add(entry);
      }
    }

    return links;
  }

  private List<CaEntry> ReadCas(MapReader map) {
    List<CaEntry> cas = [];
    YNode? node = map.Get("ca");
    if (node == null) {
      return cas;
    }

    if (node is not YSequence sequence) {
      map.Problem("ca", $"expected a list, found {node.Describe()}");
      return cas;
    }

    Dictionary<string, int> names = new(StringComparer.Ordinal);
    for (int i = 0; i < sequence.Items.Count; i++) {
      MapReader? ca = MapReader.Open(
        sequence.Items[i],
        MapReader.Index(map.ChildPath("ca"), i),
        problems_,
        S_CA_KEYS_
      );
      if (ca == null) {
        continue;
      }

      string? name = ca.Text("name", true);
      string? file = ca.Text("file", true);
      if (name != null) {
        if (!CheckId(name, ca.ChildPath("name"), ca.At("name"), "CA")) {
          name = null;
        } else if (names.TryGetValue(name, out int first_line)) {
          ca.Problem(
            "name",
            $"duplicate CA name '{name}' (first on line {first_line})"
          );
          name = null;
        } else {
          names[name] = ca.At("name").Line;
        }
      }

      if (file == null) {
        continue;
      }

      string full_path =
        Path.GetFullPath(Path.Combine(config_directory_, file));
      referenced_files_.Add(full_path);
      byte[]? pem = ReadCaFile(ca, full_path);
      if (pem == null) {
        continue;
      }

      ca_contents_.Add(pem);
      if (!CertificateInspector.TryInspect(
            pem,
            out List<CertificateInfo> certificates,
            out string error
          )) {
        ca.Problem("file", $"{full_path}: {error}");
        continue;
      }

      if (name != null) {
        cas.Add(
          new CaEntry {
            Name = name,
            Title = ca.Text("title") ?? name,
            Description = ca.Text("description"),
            FilePath = full_path,
            Pem = pem,
            Certificates = certificates
          }
        );
      }
    }

    return cas;
  }

  private static byte[]? ReadCaFileBytes(string path, out string error) {
    error = "";
    try {
      FileInfo info = new(path);
      if (!info.Exists) {
        error = Directory.Exists(path)
                  ? "is a directory, not a certificate file"
                  : "file not found";
        return null;
      }

      if (info.Length > CertificateInspector.C_MAX_FILE_BYTES) {
        error = "the file is larger than 1 MiB; is it really a CA certificate?";
        return null;
      }

      return File.ReadAllBytes(path);
    } catch (Exception e) when
      (e is IOException or UnauthorizedAccessException) {
      error = $"can't be read: {e.Message}";
      return null;
    }
  }

  private byte[]? ReadCaFile(MapReader ca, string path) {
    byte[]? bytes = ReadCaFileBytes(path, out string error);
    if (bytes == null) {
      ca.Problem("file", $"{path}: {error}");
    }

    return bytes;
  }

  /// <summary>
  ///   <c>icon</c>: a Blueprint icon name such as <c>box</c>, or a file name
  ///   with an extension, looked up in the icons directory.
  /// </summary>
  private IconRef? ReadIcon(MapReader map) {
    string? icon = map.Text("icon");
    if (icon == null) {
      return null;
    }

    string extension = Path.GetExtension(icon).ToLowerInvariant();
    if (extension.Length == 0) {
      if (BlueprintIcons.Contains(icon)) {
        return new IconRef(icon, null);
      }

      string? suggestion = MapReader.Suggest(icon, BlueprintIcons.Names);
      map.Problem(
        "icon",
        suggestion != null
          ? $"unknown Blueprint icon '{icon}' (did you mean '{suggestion}'?)"
          : $"unknown Blueprint icon '{icon}' (see https://blueprintjs.com/docs/#icons, or give a file name)"
      );
      return null;
    }

    if (!IconFileName().IsMatch(icon) ||
        icon.Contains("..", StringComparison.Ordinal)) {
      map.Problem(
        "icon",
        $"'{MapReader.Shorten(icon)}' is not a plain file name (letters, digits, '.', '-', '_')"
      );
      return null;
    }

    if (!S_ICON_EXTENSIONS_.Contains(extension)) {
      map.Problem(
        "icon",
        $"icon files must be {string.Join(", ", S_ICON_EXTENSIONS_)}"
      );
      return null;
    }

    if (!File.Exists(Path.Combine(icons_directory_, icon))) {
      map.Problem(
        "icon",
        $"icon file '{icon}' not found in {icons_directory_}"
      );
      return null;
    }

    return new IconRef(null, icon);
  }

  /// <summary>Yields the entries of a mapping of IDs, reporting duplicate IDs.</summary>
  private IEnumerable<(YScalar Key, YNode Value)> Entries(MapReader map,
    string key) {
    YNode? node = map.Get(key);
    if (node == null) {
      yield break;
    }

    if (node is not YMapping mapping) {
      map.Problem(
        key,
        $"expected a mapping of IDs to entries, found {node.Describe()}"
      );
      yield break;
    }

    Dictionary<string, int> seen = new(StringComparer.Ordinal);
    foreach (KeyValuePair<YScalar, YNode> entry in mapping.Entries) {
      string id = entry.Key.Value;
      if (seen.TryGetValue(id, out int first_line)) {
        problems_.Add(
          MapReader.Combine(map.ChildPath(key), id),
          entry.Key,
          $"duplicate ID '{id}' (first on line {first_line})"
        );
        continue;
      }

      seen[id] = entry.Key.Line;
      yield return (entry.Key, entry.Value);
    }
  }

  /// <summary>IDs declared in a mapping of IDs, valid or not, so references to them aren't reported twice.</summary>
  private static HashSet<string> DeclaredIds(MapReader map, string key) {
    return map.Get(key) is YMapping mapping
             ? mapping.Entries.Select(e => e.Key.Value)
                      .ToHashSet(StringComparer.Ordinal)
             : [];
  }

  private bool CheckId(string id, string path, YNode node, string what) {
    if (IdPattern().IsMatch(id)) {
      return true;
    }

    problems_.Add(
      path,
      node,
      $"invalid {what} ID '{MapReader.Shorten(id)}': use lower-case letters, digits, '-' and '_' (up to 64)"
    );
    return false;
  }

  /// <summary>Reports values anywhere in the document that look like credentials.</summary>
  private void FindSecrets(YNode node, string path) {
    HashSet<YNode> visited = new(ReferenceEqualityComparer.Instance);
    FindSecrets(node, path, visited);
  }

  private void FindSecrets(YNode node, string path, HashSet<YNode> visited) {
    if (!visited.Add(node)) {
      return;
    }

    switch (node) {
      case YScalar scalar:
        string? what = SecretDetector.ValueLooksLikeSecret(scalar.Value);
        if (what != null) {
          problems_.Add(
            path,
            scalar,
            $"this looks like {what}: the config is public and must not contain secrets"
          );
        }

        break;
      case YSequence sequence:
        for (int i = 0; i < sequence.Items.Count; i++) {
          FindSecrets(sequence.Items[i], MapReader.Index(path, i), visited);
        }

        break;
      case YMapping mapping:
        foreach (KeyValuePair<YScalar, YNode> entry in mapping.Entries) {
          FindSecrets(
            entry.Value,
            MapReader.Combine(path, entry.Key.Value),
            visited
          );
        }

        break;
    }
  }

  private static List<string> OrderCategories(List<string> declared,
                                              List<EcosystemEntry> ecosystems,
                                              List<LinkEntry> links) {
    List<string> ordered = [.. declared];
    foreach (string category in ecosystems.Select(e => e.Category)
                                          .Concat(
                                            links.Select(l => l.Category)
                                          )) {
      if (!ordered.Contains(category, StringComparer.Ordinal)) {
        ordered.Add(category);
      }
    }

    return ordered;
  }

  private string ComputeRevision(string text) {
    using IncrementalHash hash = IncrementalHash.CreateHash(
      HashAlgorithmName.SHA256
    );
    hash.AppendData(Encoding.UTF8.GetBytes(text));
    foreach (byte[] content in ca_contents_) {
      hash.AppendData(content);
    }

    return Convert.ToHexStringLower(hash.GetHashAndReset())[..16];
  }

  public static string Slug(string text) {
    string slug = NonSlug().Replace(text.ToLowerInvariant(), "-").Trim('-');
    return slug.Length > 64 ? slug[..64].TrimEnd('-') : slug;
  }

  [GeneratedRegex("^[a-z0-9](?:[a-z0-9_-]{0,62}[a-z0-9])?$")]
  private static partial Regex IdPattern();

  [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]*$")]
  private static partial Regex IconFileName();

  [GeneratedRegex("[^a-z0-9]+")]
  private static partial Regex NonSlug();
}