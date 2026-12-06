using System.Runtime.InteropServices;
using Dashi.Api.Catalog;
using Dashi.Api.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Dashi.Tests;

/// <summary>Reloading: what is picked up, how, and what an invalid change does.</summary>
public sealed class ReloadTests : IDisposable {
  private static readonly TimeSpan S_WAIT_ = TimeSpan.FromSeconds(10);

  private readonly TestFiles files_ = new();

  public void Dispose() {
    files_.Dispose();
  }

  private CatalogStore CreateStore(string config_path) {
    return new CatalogStore(
      new CatalogLoader(
        config_path,
        files_.IconsDirectory,
        TimeProvider.System
      ),
      NullLogger<CatalogStore>.Instance
    );
  }

  private static async Task<CatalogWatcher> StartWatcherAsync(
    CatalogStore store,
    bool watch,
    double poll_seconds) {
    DashiOptions options = new() {
      Reload = new ReloadOptions {
        Watch = watch,
        PollSeconds = poll_seconds,
        DebounceMilliseconds = 50
      }
    };
    CatalogWatcher watcher = new(
      store,
      Options.Create(options),
      TimeProvider.System,
      NullLogger<CatalogWatcher>.Instance
    );
    await watcher.StartAsync(CancellationToken.None);
    return watcher;
  }

  private static string Config(string title) {
    return TestFiles.C_MINIMAL_CONFIG.Replace(
      "title: Test portal",
      $"title: {title}"
    );
  }

  private static async Task
    WaitForTitleAsync(CatalogStore store, string title) {
    DateTime deadline = DateTime.UtcNow + S_WAIT_;
    while (store.Current.Title != title) {
      if (DateTime.UtcNow > deadline) {
        Assert.Fail($"Still '{store.Current.Title}', expected '{title}'");
      }

      await Task.Delay(25);
    }
  }

  [Fact]
  public void AnInvalidChangeKeepsTheLastGoodConfig() {
    files_.WithConfig(Config("One"));
    CatalogStore store = CreateStore(files_.ConfigPath);
    Assert.True(store.Reload().Success);
    string revision = store.Current.Revision;

    files_.WithConfig(
      Config("Two").Replace("service: noodle", "service: nope")
    );
    LoadState state = store.Reload();

    Assert.False(state.Success);
    Assert.Contains(
      state.Problems,
      p => p.Message.Contains("unknown service 'nope'")
    );
    Assert.Equal("One", store.Current.Title);
    Assert.Equal(revision, store.Current.Revision);
    Assert.False(store.HasChanged());

    files_.WithConfig(Config("Three"));
    Assert.True(store.HasChanged());
    Assert.True(store.Reload().Success);
    Assert.Equal("Three", store.Current.Title);
    Assert.Empty(store.State!.Problems);
  }

  [Fact]
  public void AMissingFileIsReported() {
    CatalogStore store = CreateStore(Path.Combine(files_.Root, "nope.yaml"));
    LoadState state = store.Reload();
    Assert.False(state.Success);
    Assert.Contains("not found", Assert.Single(state.Problems).Message);
    Assert.False(store.IsLoaded);
  }

  [Fact]
  public void ChangedCaFilesCountAsAChange() {
    files_.WithConfig(
      TestFiles.C_MINIMAL_CONFIG +
      "\nca:\n  - name: test-ca\n    file: ca/test-ca.crt\n"
    );
    CatalogStore store = CreateStore(files_.ConfigPath);
    Assert.True(store.Reload().Success);
    Assert.False(store.HasChanged());
    files_.Write("ca/test-ca.crt", TestCertificates.CreateCaPem("Renewed CA"));
    Assert.True(store.HasChanged());
    store.Reload();
    Assert.Contains("Renewed CA", store.Current.Cas[0].Certificates[0].Subject);
  }

  [Fact]
  public async Task TheWatcherSeesAFileReplacedByRename() {
    // How editors (and many deployment tools) save: write a temporary file,
    // then rename it over the old one. The old inode is gone.
    files_.WithConfig(Config("Before"));
    CatalogStore store = CreateStore(files_.ConfigPath);
    using CatalogWatcher watcher = await StartWatcherAsync(store, true, 0);
    Assert.Equal("Before", store.Current.Title);

    string temporary = Path.Combine(files_.Root, ".dashi.yaml.swp");
    await File.WriteAllTextAsync(temporary, Config("After"));
    File.Move(temporary, files_.ConfigPath, true);

    await WaitForTitleAsync(store, "After");
    await watcher.StopAsync(CancellationToken.None);
  }

  [Fact]
  public async Task TheWatcherSeesAConfigMapSymlinkSwap() {
    // Kubernetes mounts ConfigMaps as dashi.yaml -> ..data/dashi.yaml, with
    // ..data -> ..<timestamp>/, and updates them by atomically renaming a
    // new ..data symlink over the old one.
    string mount = Path.Combine(files_.Root, "configmap");
    string first = Path.Combine(mount, "..2026_12_06_10_00_00.1");
    Directory.CreateDirectory(first);
    await File.WriteAllTextAsync(
      Path.Combine(first, "dashi.yaml"),
      Config("First")
    );
    File.CreateSymbolicLink(
      Path.Combine(mount, "..data"),
      Path.GetFileName(first)
    );
    File.CreateSymbolicLink(
      Path.Combine(mount, "dashi.yaml"),
      "..data/dashi.yaml"
    );

    CatalogStore store = CreateStore(Path.Combine(mount, "dashi.yaml"));
    using CatalogWatcher watcher = await StartWatcherAsync(store, true, 0);
    Assert.Equal("First", store.Current.Title);

    string second = Path.Combine(mount, "..2026_12_06_10_05_00.2");
    Directory.CreateDirectory(second);
    await File.WriteAllTextAsync(
      Path.Combine(second, "dashi.yaml"),
      Config("Second")
    );
    string temporary_link = Path.Combine(mount, "..data_tmp");
    File.CreateSymbolicLink(temporary_link, Path.GetFileName(second));
    Assert.Equal(0, Rename(temporary_link, Path.Combine(mount, "..data")));
    Directory.Delete(first, true);

    await WaitForTitleAsync(store, "Second");
    await watcher.StopAsync(CancellationToken.None);
  }

  // rename(2), as the kubelet uses it: atomically replaces the old link.
  [DllImport("libc", EntryPoint = "rename", SetLastError = true)]
  private static extern int Rename(string from, string to);

  [Fact]
  public async Task PollingAloneFindsChanges() {
    // For mounts that deliver no file events at all.
    files_.WithConfig(Config("Before"));
    CatalogStore store = CreateStore(files_.ConfigPath);
    using CatalogWatcher watcher = await StartWatcherAsync(store, false, 0.1);
    await File.WriteAllTextAsync(files_.ConfigPath, Config("Polled"));
    await WaitForTitleAsync(store, "Polled");
    await watcher.StopAsync(CancellationToken.None);
  }

  [Fact]
  public async Task TheWatcherKeepsTheLastGoodConfigOnAnInvalidEdit() {
    files_.WithConfig(Config("Good"));
    CatalogStore store = CreateStore(files_.ConfigPath);
    using CatalogWatcher watcher = await StartWatcherAsync(store, true, 0.1);

    await File.WriteAllTextAsync(files_.ConfigPath, "title: [broken");
    DateTime deadline = DateTime.UtcNow + S_WAIT_;
    while (store.State!.Success ||
           !store.State.Problems[0]
                 .Message.StartsWith(
                   "YAML syntax error",
                   StringComparison.Ordinal
                 )) {
      Assert.True(
        DateTime.UtcNow < deadline,
        $"the invalid edit was not reported: {string.Join("; ", store.State.Problems)}"
      );
      await Task.Delay(25);
    }

    Assert.Equal("Good", store.Current.Title);
    await watcher.StopAsync(CancellationToken.None);
  }

  [Fact]
  public async Task StartingWithAnInvalidConfigFails() {
    files_.WithConfig("services: [x]");
    CatalogStore store = CreateStore(files_.ConfigPath);
    InvalidConfigException e = await Assert.ThrowsAsync<InvalidConfigException>(
                                 () => StartWatcherAsync(store, false, 0)
                               );
    Assert.Single(e.Problems);
  }
}