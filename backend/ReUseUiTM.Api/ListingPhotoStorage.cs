using System.Buffers.Binary;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Core;
using ReUseUiTM.Infrastructure;
using SkiaSharp;

public sealed class ListingPhotoStorage(
    IWebHostEnvironment environment, IConfiguration configuration, IServiceScopeFactory scopes,
    ILogger<ListingPhotoStorage> logger)
{
    public const int MaximumBytes = 5 * 1024 * 1024;
    private const long StorageLimit = 512L * 1024 * 1024;
    private readonly SemaphoreSlim writes = new(1);
    private bool UseDatabase => configuration.GetValue<bool>("ListingPhotos:UseDatabase");
    private string DirectoryPath => Path.Combine(environment.ContentRootPath, "listing-photos");
    private string PathFor(Guid id) => Path.Combine(DirectoryPath, id.ToString("N"));

    public async Task<Guid?> Store(IFormFile photo, CancellationToken ct)
    {
        if (photo.Length is < 12 or > MaximumBytes) return null;
        await using var input = photo.OpenReadStream();
        var header = new byte[12];
        await input.ReadExactlyAsync(header, ct);
        var type = ImageType(header);
        if (type is null || (type == "image/webp" &&
            BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4, 4)) + 8L != photo.Length)) return null;
        await writes.WaitAsync(ct);
        try
        {
            return await ValidateAndSave(input, type, photo.Length, ct);
        }
        finally { writes.Release(); }
    }

    private async Task<Guid?> ValidateAndSave(Stream input, string type, long length, CancellationToken ct)
    {
        input.Position = 0;
        var data = new byte[(int)length];
        await input.ReadExactlyAsync(data, ct);
        using var encoded = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(encoded);
        if (codec is null || (long)codec.Info.Width * codec.Info.Height > 16_000_000 ||
            (codec.EncodedFormat, type) is not (
                (SKEncodedImageFormat.Jpeg, "image/jpeg") or
                (SKEncodedImageFormat.Png, "image/png") or
                (SKEncodedImageFormat.Webp, "image/webp"))) return null;
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        if (codec.GetPixels(info, bitmap.GetPixels()) != SKCodecResult.Success) return null;

        var id = Guid.NewGuid();
        if (UseDatabase)
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReUseDbContext>();
            var limit = Math.Clamp(configuration.GetValue("ListingPhotos:DatabaseLimitBytes", StorageLimit), 0, StorageLimit);
            if (await db.StoredListingPhotos.SumAsync(photo => (long)photo.ByteLength, ct) + length > limit)
                return null;
            db.StoredListingPhotos.Add(new StoredListingPhoto { Id = id, Content = data, ByteLength = data.Length });
            await db.SaveChangesAsync(ct);
            return id;
        }
        Directory.CreateDirectory(DirectoryPath);
        if (new DirectoryInfo(DirectoryPath).EnumerateFiles().Sum(file => file.Length) + length > StorageLimit)
            return null;
        var path = PathFor(id);
        try
        {
            await using var output = File.Create(path);
            await output.WriteAsync(data, ct);
        }
        catch
        {
            File.Delete(path);
            throw;
        }
        return id;
    }

    public async Task<byte[]?> Read(Guid id, CancellationToken ct)
    {
        if (UseDatabase)
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ReUseDbContext>();
            var content = await db.StoredListingPhotos.Where(photo => photo.Id == id)
                .Select(photo => photo.Content).SingleOrDefaultAsync(ct);
            if (content is not null) return content;
        }
        try { return await File.ReadAllBytesAsync(PathFor(id), ct); }
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    public async Task Remove(string url)
    {
        const string prefix = "/api/listing-photos/";
        var token = url.StartsWith(prefix, StringComparison.Ordinal)
            ? url[prefix.Length..] : url.StartsWith("/api/items/", StringComparison.Ordinal)
                ? url.Split("?file=", StringSplitOptions.None).Last() : "";
        if (!Guid.TryParseExact(token, "N", out var id)) return;
        try
        {
            if (UseDatabase)
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ReUseDbContext>();
                var photo = await db.StoredListingPhotos.FindAsync(id);
                if (photo is not null)
                {
                    db.StoredListingPhotos.Remove(photo);
                    await db.SaveChangesAsync();
                }
            }
            File.Delete(PathFor(id));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or DbUpdateException)
        {
            logger.LogWarning(error, "Could not remove unused listing photo {PhotoId}", id);
        }
    }

    public static string? ImageType(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 8 && header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "image/png";
        if (header.Length >= 3 && header[0] == 255 && header[1] == 216 && header[2] == 255) return "image/jpeg";
        if (header.Length >= 12 && header[..4].SequenceEqual("RIFF"u8) && header[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }
}
