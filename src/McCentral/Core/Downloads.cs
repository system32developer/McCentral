using System.Security.Cryptography;
using System.Text.Json;

namespace McCentral.Core;

public static class Downloads
{
    public static readonly HttpClient Http = CreateClient();

    static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        // PaperMC rejects generic agents.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("McCentral/0.1 (github.com/system32developer/McCentral)");
        return client;
    }

    public static async Task<JsonElement> Json(string url)
    {
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
        return doc.RootElement.Clone();
    }

    /// <summary>Downloads to a .part file and only renames it once complete and verified.</summary>
    public static async Task File(string url, string path, string? sha256 = null, IProgress<double>? progress = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var part = path + ".part";
        using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;

        await using (var source = await response.Content.ReadAsStreamAsync())
        await using (var target = System.IO.File.Create(part))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read));
                done += read;
                if (total > 0) progress?.Report((double)done / total.Value);
            }
            if (total is not null && done != total) throw new IOException("La descarga quedó incompleta.");
        }

        if (sha256 is not null)
        {
            await using var stream = System.IO.File.OpenRead(part);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream));
            if (!hash.Equals(sha256, StringComparison.OrdinalIgnoreCase))
                throw new IOException("El archivo descargado no coincide con su hash.");
        }
        System.IO.File.Move(part, path, true);
    }
}
