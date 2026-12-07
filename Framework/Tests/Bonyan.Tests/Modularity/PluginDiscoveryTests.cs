using System.Text.Json;
using Bonyan.Exceptions;
using Bonyan.Modularity.Abstractions;
using Bonyan.Plugins;

namespace Bonyan.Tests.Modularity;

public sealed class PluginDiscoveryTests
{
    [Fact]
    public void ExplicitManifestFailureIsNotSilentlyIgnored()
    {
        using var directory = new TestDirectory();
        var path = Path.Combine(directory.Path, "plugin.json");
        Assert.IsType<FileNotFoundException>(Assert.Throws<BonException>(() => new JsonPluginSource(path)).InnerException);
        File.WriteAllText(path, "{ malformed");
        Assert.IsAssignableFrom<JsonException>(Assert.Throws<BonException>(() => new JsonPluginSource(path)).InnerException);
    }

    [Theory]
    [InlineData("../outside.dll")]
    [InlineData("missing.dll")]
    public void ManifestRejectsEscapingOrMissingAssemblyPaths(string entryPoint)
    {
        using var directory = new TestDirectory();
        var manifest = directory.WriteManifest(entryPoint);
        Assert.Throws<BonException>(() => new JsonPluginSource(manifest));
    }

    [Fact]
    public void MissingAdditionalFileFailsBeforeAnyAssemblyIsLoaded()
    {
        using var directory = new TestDirectory();
        File.WriteAllText(Path.Combine(directory.Path, "entry.dll"), "not a managed assembly");
        var manifest = directory.WriteManifest("entry.dll", ["missing.dll"]);
        var error = Assert.Throws<BonException>(() => new JsonPluginSource(manifest));
        Assert.IsType<FileNotFoundException>(error.InnerException);
    }

    [Fact]
    public void ManifestSnapshotCannotChangeTheSource()
    {
        using var directory = new TestDirectory();
        File.WriteAllText(Path.Combine(directory.Path, "entry.dll"), "not a managed assembly");
        var source = new JsonPluginSource(directory.WriteManifest("entry.dll"));
        var snapshot = Assert.Single(source.Manifests);
        snapshot.EntryPoint = "../other.dll";
        snapshot.DirectoryPath = "changed";
        Assert.Equal("entry.dll", Assert.Single(source.Manifests).EntryPoint);
        Assert.Equal(directory.Path, Assert.Single(source.Manifests).DirectoryPath);
        Assert.Throws<BonException>(() => source.GetModules());
    }

    [Fact]
    public void ExplicitManagedAssemblyDiscoversConcreteModulesOnly()
    {
        var source = new FilePlugInSource(typeof(PluginDiscoveryTests).Assembly.Location);
        var modules = source.GetModules();
        Assert.Contains(typeof(ConcreteModule), modules);
        Assert.DoesNotContain(typeof(OpenGenericModule<>), modules);
    }

    [Fact]
    public void FolderDiscoveryIgnoresNonManagedDllsButRejectsInvalidManifest()
    {
        using var directory = new TestDirectory();
        File.WriteAllText(Path.Combine(directory.Path, "native.dll"), "non-managed file");
        var source = new FolderPlugInSource(directory.Path);
        Assert.Empty(source.GetModules());
        File.WriteAllText(Path.Combine(directory.Path, "plugin.json"), "invalid json");
        Assert.Throws<BonException>(() => source.GetModules());
        Assert.Empty(source.DiscoveredManifests);
    }

    public sealed class ConcreteModule : BonModule;
    public sealed class OpenGenericModule<T> : BonModule;

    private sealed class TestDirectory : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("bonyan-plugin-").FullName;

        public string WriteManifest(string entryPoint, string[]? additionalFiles = null)
        {
            var path = System.IO.Path.Combine(Path, "plugin.json");
            File.WriteAllText(path, JsonSerializer.Serialize(new PluginManifest
            {
                Name = "test", EntryPoint = entryPoint, AdditionalFiles = additionalFiles ?? []
            }));
            return path;
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
