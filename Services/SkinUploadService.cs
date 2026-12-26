using System.Net.Http.Headers;

namespace RomchicLauncher.Services;

public sealed class SkinUploadService
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public async Task UploadSkinAsync(string lanBaseUrl, string username, string pngFilePath, CancellationToken ct = default)
    {
        var cleanUser = username.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(cleanUser))
            throw new InvalidOperationException("Enter a username before uploading a skin.");

        var bytes = await File.ReadAllBytesAsync(pngFilePath, ct);
        using var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");

        var url = $"{lanBaseUrl.TrimEnd('/')}/skins/{cleanUser}.png";
        using var response = await _http.PutAsync(url, content, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            throw new InvalidOperationException($"Skin upload failed ({(int)response.StatusCode}): {err}");
        }
    }

    public async Task DeleteCustomSkinAsync(string lanBaseUrl, string username, CancellationToken ct = default)
    {
        var cleanUser = username.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(cleanUser)) return;

        var url = $"{lanBaseUrl.TrimEnd('/')}/skins/{cleanUser}.png";
        using var response = await _http.DeleteAsync(url, ct);
        response.EnsureSuccessStatusCode();
    }
}
