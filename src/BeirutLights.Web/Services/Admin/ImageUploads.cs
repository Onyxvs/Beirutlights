namespace BeirutLights.Web.Services.Admin;

/// <summary>
/// Product image uploads. Files are checked by their content (JPEG, PNG or WebP signature), capped in size, renamed to a
/// random name and stored under App_Data/uploads (outside wwwroot, so redeploys keep them); served at /uploads/.
/// </summary>
public sealed class ImageUploads(IWebHostEnvironment env, IConfiguration config)
{
    public const long MaxBytes = 5 * 1024 * 1024;
    /// <summary>Hero videos. web.config raises IIS's request limit to match (it is about 28 MB by default).</summary>
    public const long MaxVideoBytes = 60 * 1024 * 1024;
    public const string UrlPrefix = "/uploads";

    /// <summary>Storage:UploadsPath (relative to the content root), default App_Data/uploads.</summary>
    public string Root => Path.GetFullPath(Path.Combine(env.ContentRootPath, config["Storage:UploadsPath"] is { Length: > 0 } p ? p : Path.Combine("App_Data", "uploads")));

    /// <summary>Null when the file is an acceptable image; otherwise the reason (Arabic).</summary>
    public async Task<string?> CheckAsync(IFormFile file, CancellationToken ct = default)
    {
        if (file.Length == 0) return "الملف فارغ.";
        if (file.Length > MaxBytes) return "حجم الصورة أكبر من 5 ميغابايت.";
        return await ExtensionAsync(file, Detect, ct) is null ? "الصيغ المسموحة: JPG أو PNG أو WebP." : null;
    }

    /// <summary>Null when the file is an acceptable MP4 or WebM video; otherwise the reason (Arabic).</summary>
    public async Task<string?> CheckVideoAsync(IFormFile file, CancellationToken ct = default)
    {
        if (file.Length == 0) return "الملف فارغ.";
        if (file.Length > MaxVideoBytes) return $"حجم الفيديو أكبر من {MaxVideoBytes / 1024 / 1024} ميغابايت.";
        return await ExtensionAsync(file, DetectVideo, ct) is null ? "الصيغ المسموحة للفيديو: MP4 أو WebM." : null;
    }

    /// <summary>Saves a video that passed <see cref="CheckVideoAsync"/>; returns its site URL.</summary>
    public Task<string> SaveHomeVideoAsync(IFormFile file, CancellationToken ct = default) => SaveAsync(file, "home", DetectVideo, ct);

    /// <summary>Deletes a file this class saved under /uploads/home/ (a replaced or removed hero video).</summary>
    public void DeleteHomeFile(string? url)
    {
        const string prefix = UrlPrefix + "/home/";
        if (url is null || !url.StartsWith(prefix, StringComparison.Ordinal)) return;
        var name = url[prefix.Length..];
        if (name.Length == 0 || name != Path.GetFileName(name)) return; // never leave the folder
        var path = Path.Combine(Root, "home", name);
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Saves an image that passed <see cref="CheckAsync"/> under a random name; returns its site URL.</summary>
    public Task<string> SaveProductImageAsync(IFormFile file, CancellationToken ct = default) => SaveAsync(file, "products", Detect, ct);

    /// <summary>Homepage pictures (hero, banner, private label), kept in their own folder.</summary>
    public Task<string> SaveHomeImageAsync(IFormFile file, CancellationToken ct = default) => SaveAsync(file, "home", Detect, ct);

    private async Task<string> SaveAsync(IFormFile file, string subfolder, Detector detect, CancellationToken ct)
    {
        var extension = await ExtensionAsync(file, detect, ct) ?? throw new InvalidOperationException("Not an allowed file.");
        var folder = Path.Combine(Root, subfolder);
        Directory.CreateDirectory(folder);
        var name = $"{Guid.NewGuid():N}{extension}";
        await using (var target = File.Create(Path.Combine(folder, name)))
        await using (var source = file.OpenReadStream())
            await source.CopyToAsync(target, ct);
        return $"{UrlPrefix}/{subfolder}/{name}";
    }

    private delegate string? Detector(ReadOnlySpan<byte> header);

    private static async Task<string?> ExtensionAsync(IFormFile file, Detector detect, CancellationToken ct)
    {
        var header = new byte[12];
        await using var peek = file.OpenReadStream();
        var read = await peek.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        return read < header.Length ? null : detect(header);
    }

    private static string? DetectVideo(ReadOnlySpan<byte> h)
    {
        if (h[4..8].SequenceEqual("ftyp"u8)) return ".mp4";                                   // ISO media (MP4 / MOV-style box)
        if (h[..4].SequenceEqual(new byte[] { 0x1A, 0x45, 0xDF, 0xA3 })) return ".webm";       // Matroska / WebM
        return null;
    }

    private static string? Detect(ReadOnlySpan<byte> h)
    {
        if (h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return ".jpg";
        if (h[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return ".png";
        if (h[..4].SequenceEqual("RIFF"u8) && h[8..12].SequenceEqual("WEBP"u8)) return ".webp";
        return null;
    }
}
