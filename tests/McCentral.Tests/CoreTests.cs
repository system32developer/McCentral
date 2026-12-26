using System.IO.Compression;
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
    public void Properties_are_edited_in_place()
    {
        var result = Config.SetProperties(["#c", "motd=old", "level-seed=1"],
            new Dictionary<string, string> { ["motd"] = "a\nb", ["gamemode"] = "creative" });
        Assert.Equal(["#c", "motd=a\\nb", "level-seed=1", "gamemode=creative"], result);
        Assert.Equal("a\nb", Config.ReadProperties(result)["motd"]);
    }

    [Theory]
    [InlineData("[10:00:00 INFO]: Steve joined the game", "Steve", true)]
    [InlineData("[10:00:00] [Server thread/INFO]: Steve left the game", "Steve", false)]
    [InlineData("\u001b[32m[10:00:00] [Server thread/INFO] [minecraft/MinecraftServer]: Alex joined the game", "Alex", true)]
    [InlineData("[10:00:00 INFO]: [connected player] Steve (/127.0.0.1:5) has connected", "Steve", true)]
    public void Player_events_are_read_from_the_log(string line, string name, bool joined) =>
        Assert.Equal((name, joined), Config.PlayerEvent(line));

    [Theory]
    [InlineData("[10:00:00 INFO]: <Bob> Steve joined the game")]
    [InlineData("[10:00:00 INFO]: [Not Secure] <Bob> x]: Steve joined the game")]
    public void Chat_cannot_fake_a_join(string line) => Assert.Null(Config.PlayerEvent(line));

    [Fact]
    public void Network_links_velocity_and_paper()
    {
        var toml = Config.LinkVelocity("bind = \"x\"\nplayer-info-forwarding-mode = \"NONE\"\n[servers]\nold = \"a\"\ntry = [\"old\"]\n[forced-hosts]\n\"h\" = [\"old\"]\n[advanced]\nk = 1",
            [("survival", 25566), ("lobby", 25565)]);
        Assert.DoesNotContain("old", toml);
        Assert.Contains("player-info-forwarding-mode = \"modern\"", toml);
        Assert.Contains("try = [\"lobby\", \"survival\"]", toml);
        Assert.Contains("[advanced]\nk = 1", toml);

        var yaml = Config.LinkPaper("other:\n  enabled: false\nproxies:\n  bungee-cord:\n    online-mode: true\n  velocity:\n    enabled: false\n    online-mode: true\n    secret: ''\nz: 1", "ab'c");
        Assert.Contains("other:\n  enabled: false", yaml);
        Assert.Contains("    enabled: true\n    online-mode: true\n    secret: 'ab''c'", yaml);
    }

    [Fact]
    public void Preset_carries_properties_names_and_jars_to_a_new_server()
    {
        var store = NewStore();
        var project = store.AddProject("p");
        var source = store.AddServer(project, "a", Software.Paper, "1.21.8", 2048);
        Directory.CreateDirectory(Path.Combine(store.ServerDir(source), "plugins"));
        File.WriteAllText(Path.Combine(store.ServerDir(source), "plugins", "x.jar"), "jar");
        var setup = Setups.Read(store, source);
        setup.Properties["gamemode"] = "creative";
        setup.Ops = ["Steve"];
        Setups.Apply(store, source, setup, null);
        var preset = Setups.SaveAsPreset(store, source, "base");

        var target = store.AddServer(project, "b", Software.Paper, "1.21.8", 4096);
        target.Port = 25599;
        Setups.ApplyPreset(store, target, preset);

        var properties = File.ReadAllText(Path.Combine(store.ServerDir(target), "server.properties"));
        Assert.Contains("gamemode=creative", properties);
        Assert.Contains("server-port=25599", properties);
        Assert.Equal(["Steve"], target.PendingOps);
        Assert.Equal(4096, target.RamMb);
        Assert.True(File.Exists(Path.Combine(store.ServerDir(target), "plugins", "x.jar")));
    }

    /// <summary>Boots a real proxy and Paper server behind it. Set MCC_NET to a scratch folder to run it.</summary>
    [Fact]
    public async Task Smoke_network_links_and_both_boot()
    {
        if (Environment.GetEnvironmentVariable("MCC_NET") is not { Length: > 0 } root) return;
        var store = new Store(root);
        var project = store.AddProject("net");
        var proxy = store.AddServer(project, "Proxy", Software.Velocity, (await Catalog.Versions(Software.Velocity))[0].Id, 512);
        var lobby = store.AddServer(project, "Lobby", Software.Paper, "26.3", 1024);
        (proxy.Port, lobby.Port) = (25810, 25811);
        lobby.PendingOps.Add("Steve");
        var processes = new Dictionary<Server, ServerProcess> { [proxy] = new(store, proxy), [lobby] = new(store, lobby) };

        await Network.Link(store, project, s => processes[s], new Progress<string>(_ => { }));
        foreach (var process in processes.Values) await process.Start();
        for (var i = 0; i < 1200 && processes.Values.Any(p => p.State == ServerState.Starting); i++) await Task.Delay(100);
        var states = processes.Values.Select(p => p.State).ToList();
        await Task.Delay(4000);
        foreach (var process in processes.Values) await process.Stop();
        foreach (var (server, process) in processes) File.WriteAllLines(Path.Combine(root, server.Name + ".log"), process.History());
        Assert.All(states, state => Assert.Equal(ServerState.Running, state));
        Assert.Empty(lobby.PendingOps);
    }

    static string Jar(string entry)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("jar").FullName, "a.jar");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        zip.CreateEntry(entry);
        return path;
    }

    [Fact]
    public void Plugins_are_rejected_on_mod_servers_and_mods_on_plugin_servers()
    {
        var store = NewStore();
        var project = store.AddProject("p");
        var fabric = store.AddServer(project, "f", Software.Fabric, "1.21.8", 2048);
        var paper = store.AddServer(project, "a", Software.Paper, "1.21.8", 2048);

        Assert.Throws<InvalidOperationException>(() => Addons.AddFile(store, fabric, Jar("plugin.yml")));
        Assert.Throws<InvalidOperationException>(() => Addons.AddFile(store, paper, Jar("fabric.mod.json")));
        Addons.AddFile(store, fabric, Jar("fabric.mod.json"));
        Assert.Equal(["a.jar"], Addons.Installed(store, fabric));
    }

    [Fact]
    public void Disable_and_delete_an_addon()
    {
        var store = NewStore();
        var server = store.AddServer(store.AddProject("p"), "a", Software.Paper, "1.21.8", 2048);
        Addons.AddFile(store, server, Jar("plugin.yml"));
        Addons.SetEnabled(store, server, "a.jar", false);
        Assert.Equal(["a.jar.disabled"], Addons.Installed(store, server));
        Assert.Equal("a.jar.disabled", server.Addons.Single().File);
        Addons.Delete(store, server, "a.jar.disabled");
        Assert.Empty(Addons.Installed(store, server));
        Assert.Empty(server.Addons);
    }

    [Fact]
    public void A_built_jar_is_linked_to_its_project_and_stays_linked()
    {
        var store = NewStore();
        var server = store.AddServer(store.AddProject("p"), "a", Software.Paper, "1.21.8", 2048);
        var root = Path.Combine(Directory.CreateTempSubdirectory("MistiRP").FullName, "MistiVehicles");
        var libs = Directory.CreateDirectory(Path.Combine(root, "plugin", "build", "libs")).FullName;
        File.WriteAllText(Path.Combine(root, "settings.gradle.kts"), "");
        File.WriteAllText(Path.Combine(root, "plugin", "build.gradle.kts"), "");
        var jar = Path.Combine(libs, "a.jar");
        File.Copy(Jar("plugin.yml"), jar);

        Addons.AddFile(store, server, jar, dev: true);
        Addons.AddFile(store, server, jar);
        var addon = server.Addons.Single();
        Assert.True(addon.Dev);
        Assert.Equal(root, addon.ProjectDir);
        Assert.Contains("MistiVehicles", Addons.Groups(addon));

        Addons.Link(store, server, "a.jar", "");
        Assert.Equal(["Manual"], Addons.Groups(server.Addons.Single()));
        Assert.Throws<InvalidOperationException>(() => Addons.Link(store, server, "other.jar", root));
    }

    [Fact]
    public void Mod_search_filters_by_loader_version_and_server_side()
    {
        var url = Uri.UnescapeDataString(Addons.SearchUrl(Software.NeoForge, "1.21.1", "map"));
        Assert.Contains("[\"categories:neoforge\"],[\"versions:1.21.1\"],[\"project_type:mod\"]", url);
        Assert.DoesNotContain("paper", url);
        Assert.DoesNotContain("versions:", Uri.UnescapeDataString(Addons.SearchUrl(Software.Velocity, "3.4.0", "")));
        Assert.DoesNotContain("versions:", Uri.UnescapeDataString(Addons.SearchUrl(Software.Paper, "26.4.1", "skins")));
    }

    [Theory]
    [InlineData("https://github.com/EssentialsX/Essentials", "EssentialsX/Essentials", null)]
    [InlineData("https://github.com/a/b.git", "a/b", null)]
    [InlineData("https://github.com/a/b/releases/tag/v1.2", "a/b", "v1.2")]
    public void GitHub_urls_are_parsed(string url, string repo, string? tag) =>
        Assert.Equal((repo, tag), Addons.ParseGitHub(url));

    /// <summary>Hits the real APIs. Set MCC_APIS to run it.</summary>
    [Fact]
    public async Task Smoke_real_sources_install()
    {
        if (Environment.GetEnvironmentVariable("MCC_APIS") is null) return;
        var store = NewStore();
        var project = store.AddProject("p");
        var paper = store.AddServer(project, "a", Software.Paper, "1.21.8", 2048);
        var fabric = store.AddServer(project, "f", Software.Fabric, "1.21.8", 2048);

        var hit = (await Addons.Search(AddonSource.Modrinth, paper, "luckperms"))[0];
        await Addons.Install(store, paper, AddonSource.Modrinth, hit.Id);
        var vault = (await Addons.Search(AddonSource.Spigot, paper, "vault")).First(h => h.Title == "Vault");
        await Addons.Install(store, paper, AddonSource.Spigot, vault.Id);
        var jar = (await Addons.GitHubJars("https://github.com/EssentialsX/Essentials")).First();
        await Addons.Download(store, paper, jar.Url, jar.Name);
        Assert.Equal(3, Addons.Installed(store, paper).Count);

        // Mod Menu's server-side peer: Lithium has no dependencies, Cloth Config needs Fabric API.
        var mods = await Addons.Search(AddonSource.Modrinth, fabric, "lithium");
        await Addons.Install(store, fabric, AddonSource.Modrinth, mods[0].Id);
        Assert.NotEmpty(Addons.Installed(store, fabric));
    }

    [Fact]
    public async Task Connector_speaks_mcp_and_offers_no_delete()
    {
        Task<(bool, string)> Call(string tool, System.Text.Json.Nodes.JsonObject args) => Task.FromResult((tool == "list_servers", $"ran {tool}"));

        var init = await Mcp.Handle("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18"}}""", Call);
        Assert.Contains("\"serverInfo\"", init);
        Assert.Null(await Mcp.Handle("""{"jsonrpc":"2.0","method":"notifications/initialized"}""", Call));
        var tools = await Mcp.Handle("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""", Call);
        Assert.Contains("install_jar", tools);
        Assert.Contains("install_addon", tools);
        Assert.DoesNotContain("delete", tools);
        var ok = await Mcp.Handle("""{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"list_servers","arguments":{}}}""", Call);
        Assert.Contains("\"isError\":false", ok);
        var failed = await Mcp.Handle("""{"jsonrpc":"2.0","id":"x","method":"tools/call","params":{"name":"other"}}""", Call);
        Assert.Contains("\"isError\":true", failed);
    }

    [Fact]
    public void Newest_build_jar_skips_sources()
    {
        var dir = Directory.CreateTempSubdirectory("libs").FullName;
        File.WriteAllText(Path.Combine(dir, "a-1.0.jar"), "x");
        File.WriteAllText(Path.Combine(dir, "a-1.0-sources.jar"), "x");
        File.SetLastWriteTimeUtc(Path.Combine(dir, "a-1.0.jar"), DateTime.UtcNow.AddMinutes(-5));
        Assert.Equal("a-1.0.jar", DevTools.NewestJar(Path.Combine(dir, "*.jar"))!.Name);
    }

    [Fact]
    public void Config_can_be_read_and_saved_while_the_server_holds_its_files()
    {
        var store = NewStore();
        var server = store.AddServer(store.AddProject("p"), "a", Software.Paper, "1.21.8", 2048);
        var file = Path.Combine(store.ServerDir(server), "server.properties");
        File.WriteAllText(file, "motd=hi\n");
        File.WriteAllText(Path.Combine(store.ServerDir(server), "ops.json"), "[{\"name\":\"Steve\"}]");
        using var held = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
        using var ops = new FileStream(Path.Combine(store.ServerDir(server), "ops.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        var setup = Setups.Read(store, server);
        Assert.Equal("hi", setup.Properties["motd"]);
        Assert.Equal(["Steve"], setup.Ops);
        setup.Properties["motd"] = "bye";
        setup.Ops = [];
        Setups.Apply(store, server, setup, null);
        Assert.Equal("bye", Setups.Read(store, server).Properties["motd"]);
    }

    [Theory]
    [InlineData(Software.Paper, "26.4.1", "26.4.1,26.4")]
    [InlineData(Software.Paper, "1.21.8", "1.21.8")]
    [InlineData(Software.Fabric, "26.4.1", "26.4.1")]
    public void A_hotfix_server_accepts_plugins_of_its_drop(Software software, string version, string expected) =>
        Assert.Equal(expected, string.Join(',', Addons.GameVersions(software, version)));

    [Fact]
    public void A_legacy_upload_is_not_picked_for_a_new_server()
    {
        using var doc = System.Text.Json.JsonDocument.Parse(
            """[{"id":"legacy","game_versions":["1.8"]},{"id":"modern","game_versions":["26.2","26.3"]},{"id":"older","game_versions":["26.2"]}]""");
        Assert.Equal("modern", Addons.NewestGameFirst(doc.RootElement.EnumerateArray()).First().GetProperty("id").GetString());
    }

    [Fact]
    public async Task Smoke_plugin_without_a_declared_version_installs()
    {
        if (Environment.GetEnvironmentVariable("MCC_APIS") is null) return;
        var store = NewStore();
        var server = store.AddServer(store.AddProject("p"), "a", Software.Paper, "26.4.1", 2048);
        var hit = (await Addons.Search(AddonSource.Modrinth, server, "skinsrestorer")).First(h => h.Title == "SkinsRestorer");
        Assert.True(hit.Declared);
        await Addons.Install(store, server, AddonSource.Modrinth, hit.Id);
        Assert.Single(Addons.Installed(store, server));
    }

    [Fact]
    public void Only_mojang_skins_are_accepted()
    {
        static System.Text.Json.JsonElement Profile(string url)
        {
            var textures = "{\"textures\":{\"SKIN\":{\"url\":\"" + url + "\"}}}";
            var value = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(textures));
            return System.Text.Json.JsonDocument.Parse("{\"properties\":[{\"name\":\"textures\",\"value\":\"" + value + "\"}]}").RootElement;
        }
        Assert.Equal("https://textures.minecraft.net/texture/abc", Heads.SkinUrl(Profile("http://textures.minecraft.net/texture/abc"))!.ToString());
        Assert.Null(Heads.SkinUrl(Profile("http://example.com/abc")));
    }

    [Fact]
    public async Task Smoke_a_real_skin_downloads()
    {
        if (Environment.GetEnvironmentVariable("MCC_APIS") is null) return;
        Assert.NotEmpty((await Heads.Skin("Notch"))!);
    }

    [Theory]
    [InlineData("[12:46:36 INFO]: System chat: System32_ joined the game", "System32_", true)]
    [InlineData("[12:46:36] [Server thread/INFO]: System chat: System32_ left the game", "System32_", false)]
    [InlineData("[12:46:36 INFO]: Steve joined the game", "Steve", true)]
    public void Joins_are_read_with_and_without_the_chat_prefix(string line, string name, bool joined) =>
        Assert.Equal((name, joined), Config.PlayerEvent(line));

    [Fact]
    public void A_chat_message_cannot_fake_a_join() => Assert.Null(Config.PlayerEvent("[12:00:00 INFO]: <Eve> System chat: Admin joined the game"));

    [Theory]
    [InlineData("whi", "whitelist")]
    [InlineData("whitelist a", "whitelist add")]
    [InlineData("op Ste", "op Steve")]
    [InlineData("gamemode creative ", "gamemode creative Steve,gamemode creative Alex")]
    [InlineData("tp Alex S", "tp Alex Steve")]
    [InlineData("lp user St", "lp user Steve")]
    [InlineData("say ", "")]
    [InlineData("", "")]
    public void The_console_completes_commands_and_names(string line, string expected) =>
        Assert.Equal(expected, string.Join(',', Completion.Suggest(line, ["Steve", "Alex"], false)));

    [Fact]
    public void A_release_jar_is_picked_only_when_it_is_unambiguous()
    {
        (string, string)[] jars = [("Essentials-2.0.jar", "a"), ("EssentialsChat-2.0.jar", "b")];
        Assert.Equal("b", Addons.PickJar(jars, "chat").Url);
        Assert.Equal("a", Addons.PickJar(jars, "essentials-2.0.jar").Url);
        Assert.Equal("a", Addons.PickJar([jars[0]], "").Url);
        Assert.Throws<InvalidOperationException>(() => Addons.PickJar(jars, ""));
        Assert.Throws<InvalidOperationException>(() => Addons.PickJar(jars, "discord"));
    }

    [Fact]
    public void The_router_port_service_is_found_and_must_be_on_the_router()
    {
        const string xml = "<root><device><serviceList><service><serviceType>urn:schemas-upnp-org:service:WANIPConnection:1</serviceType><controlURL>/ctl</controlURL></service></serviceList></device></root>";
        Assert.Equal("http://192.168.0.1:5000/ctl", Upnp.PortService(xml, new Uri("http://192.168.0.1:5000/desc.xml"))!.Value.Control.ToString());
        Assert.Null(Upnp.PortService(xml.Replace("/ctl", "http://example.com/ctl"), new Uri("http://192.168.0.1/desc.xml")));
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("100.70.1.2", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("172.20.0.1", false)]
    public void Carrier_nat_addresses_are_not_public(string address, bool expected) =>
        Assert.Equal(expected, Upnp.IsPublic(System.Net.IPAddress.Parse(address)));

    [Fact]
    public void Voice_chat_port_is_opened_too_and_offline_servers_are_detected()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        Directory.CreateDirectory(Path.Combine(folder, "plugins", "voicechat"));
        File.WriteAllText(Path.Combine(folder, "plugins", "voicechat", "voicechat-server.properties"), "port=24454\n");
        File.WriteAllText(Path.Combine(folder, "server.properties"), "online-mode=false\n");
        Assert.Equal([(25565, "TCP"), (24454, "UDP")], Exposure.Ports(new Server { Port = 25565 }, folder));
        Assert.True(Exposure.IsOffline(Software.Paper, folder));
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task Smoke_the_router_opens_and_closes_a_port()
    {
        if (Environment.GetEnvironmentVariable("MCC_UPNP") is null) return;
        var router = await Upnp.Find();
        Assert.NotNull(router);
        await router.Open(25599, "TCP");
        try { Assert.True(Upnp.IsPublic((await router.ExternalAddress())!), "carrier NAT"); }
        finally { await router.Close(25599, "TCP"); }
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
