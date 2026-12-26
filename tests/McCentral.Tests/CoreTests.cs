using McCentral.Core;

namespace McCentral.Tests;

public class CoreTests
{
    static Store NewStore() => new(Directory.CreateTempSubdirectory("mcc").FullName);

    [Fact]
    public void Folders_are_safe_and_unique()
    {
        var store = NewStore();
        var project = store.AddProject("..\\MistiRP?");
        var a = store.AddServer(project, "Lobby", Software.Paper, "1.21.8", 2048);
        var b = store.AddServer(project, "lobby", Software.Paper, "1.21.8", 2048);
        var c = store.AddServer(project, "CON", Software.Paper, "1.21.8", 2048);

        Assert.StartsWith(store.Root, Path.GetFullPath(store.ServerDir(a)));
        Assert.NotEqual(store.ServerDir(a), store.ServerDir(b), StringComparer.OrdinalIgnoreCase);
        Assert.True(Directory.Exists(store.ServerDir(c)));
    }

    [Fact]
    public void Remove_keeps_files_delete_erases_them_and_both_persist()
    {
        var store = NewStore();
        var project = store.AddProject("MistiRP");
        var server = store.AddServer(project, "Survival", Software.Paper, "1.21.8", 2048);
        var dir = store.ServerDir(server);

        store.SetRemoved(server, true);
        Assert.True(Directory.Exists(dir));
        Assert.True(new Store(store.Root).Data.Projects[0].Servers[0].Removed);

        store.DeletePermanently(project, server);
        Assert.False(Directory.Exists(dir));
        Assert.Empty(new Store(store.Root).Data.Projects[0].Servers);
    }

    [Fact]
    public void Delete_refuses_a_folder_outside_the_data_root()
    {
        var store = NewStore();
        var project = store.AddProject("p");
        var server = store.AddServer(project, "s", Software.Paper, "1.21.8", 2048);
        var outside = Directory.CreateTempSubdirectory("outside").FullName;
        server.Folder = outside;

        Assert.Throws<InvalidOperationException>(() => store.DeletePermanently(project, server));
        Assert.True(Directory.Exists(outside));
    }

    [Theory]
    [InlineData("21.1.77", "1.21.1")]
    [InlineData("21.0.10-beta", "1.21")]
    [InlineData("26.4.1.5-beta", "26.4.1")]
    [InlineData("26.4.0.15-beta", "26.4")]
    public void NeoForge_version_maps_to_minecraft(string neo, string minecraft) =>
        Assert.Equal(minecraft, Catalog.MinecraftOfNeoForge(neo));

    [Fact]
    public void Versions_sort_numerically_newest_first()
    {
        string[] versions = ["1.9", "26.4.1", "1.21.10", "1.21.9", "26.4"];
        Assert.Equal(["26.4.1", "26.4", "1.21.10", "1.21.9", "1.9"],
            versions.OrderByDescending(v => v, Catalog.VersionOrder));
    }

    [Fact]
    public void Game_servers_get_Aikar_flags_and_proxies_do_not()
    {
        var store = NewStore();
        var project = store.AddProject("p");
        var paper = store.AddServer(project, "a", Software.Paper, "1.21.8", 16384);
        var proxy = store.AddServer(project, "b", Software.Velocity, "3.4.0", 512);

        var args = Installer.Arguments(store, paper);
        Assert.Contains("-Xms16384M", args);
        Assert.Contains("-XX:G1HeapRegionSize=16M", args);
        Assert.Contains("-Daikars.new.flags=true", args);
        Assert.DoesNotContain("-Daikars.new.flags=true", Installer.Arguments(store, proxy));
    }

    /// <summary>Downloads and boots a real server. Set MCC_SMOKE to the software name to run it.</summary>
    [Fact]
    public async Task Smoke_real_server_boots_and_stops()
    {
        if (!Enum.TryParse<Software>(Environment.GetEnvironmentVariable("MCC_SMOKE"), out var software)) return;
        var store = new Store(Path.Combine(Environment.GetEnvironmentVariable("MCC_SMOKE_ROOT")!, software.ToString()));
        var versions = await Catalog.Versions(software);
        var version = Environment.GetEnvironmentVariable("MCC_SMOKE_VERSION") ?? versions.First(v => v.Stable || software == Software.Velocity).Id;
        var server = store.AddServer(store.AddProject("smoke"), "s", software, version, 1024);
        server.Port = 25700 + (int)software;

        var process = new ServerProcess(store, server);
        await process.Start();
        for (var i = 0; i < 2400 && process.State is ServerState.Starting; i++) await Task.Delay(100);
        var state = process.State;
        process.Send("help");
        await Task.Delay(1000);
        await process.Stop();
        File.WriteAllLines(Path.Combine(store.Root, "console.log"), process.History());
        Assert.Equal(ServerState.Running, state);
    }

    [Fact]
    public void Ansi_and_section_codes_become_colored_spans()
    {
        var spans = Ansi.Parse("a \u001b[31mred\u001b[0m §agreen§r end \u001b[38;2;1;2;3mrgb");
        Assert.Equal(["a ", "red", " ", "green", " end ", "rgb"], spans.Select(s => s.Text));
        Assert.Null(spans[0].Color);
        Assert.Equal(0xFF55FF55u, spans[3].Color);
        Assert.Equal(0xFF010203u, spans[5].Color);
    }
}
