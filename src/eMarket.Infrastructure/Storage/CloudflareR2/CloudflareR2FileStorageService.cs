
using Amazon.S3;
using Amazon.S3.Model;
using eMarket.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace eMarket.Infrastructure.Storage.CloudflareR2;

public sealed class CloudflareR2FileStorageService : IFileStorageService
{
    private readonly IAmazonS3 _s3Client;
    private readonly CloudflareR2Options _options;

    private static readonly Dictionary<string, string> AllowedImages = new()
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif"
    };

    public CloudflareR2FileStorageService(
        IAmazonS3 s3Client,
        IOptions<CloudflareR2Options> options)
    {
        _s3Client = s3Client;
        _options = options.Value;
    }

    public async Task<string> UploadAsync(
        Stream fileStream,
        string fileName,
        string contentType,
        string folder,
        CancellationToken cancellationToken = default)
    {
        if (fileStream is null || !fileStream.CanRead)
            throw new ArgumentException("Invalid file stream.");

        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        if (!AllowedImages.TryGetValue(extension, out var expectedContentType) ||
            !string.Equals(contentType, expectedContentType, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Unsupported image format.");
        }

        if (string.IsNullOrWhiteSpace(folder))
            throw new ArgumentException("Storage folder is required.", nameof(folder));

        var segments = folder.Split(
            '/',
            StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length == 0 ||
            segments.Any(segment =>
                segment is "." or ".." ||
                segment.Any(character =>
                    !char.IsLetterOrDigit(character) &&
                    character != '-' &&
                    character != '_')))
        {
            throw new InvalidOperationException("Invalid storage folder.");
        }

        var safeFolder = string.Join("/", segments);
        var key = $"{safeFolder}/{Guid.NewGuid():N}{extension}";

        await _s3Client.PutObjectAsync(
            new PutObjectRequest
            {
                BucketName = _options.BucketName,
                Key = key,
                InputStream = fileStream,
                ContentType = contentType
            },
            cancellationToken);

        return key;
    }

    public string GetReadUrl(
        string objectKey,
        TimeSpan? expiration = null)
    {
        ValidateObjectKey(objectKey);

        var expiresIn = expiration ?? TimeSpan.FromMinutes(15);

        if (expiresIn <= TimeSpan.Zero ||
            expiresIn > TimeSpan.FromDays(7))
        {
            throw new ArgumentOutOfRangeException(nameof(expiration));
        }

        return _s3Client.GetPreSignedURL(
            new GetPreSignedUrlRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey,
                Verb = HttpVerb.GET,
                Expires = DateTime.UtcNow.Add(expiresIn)
            });
    }

    public async Task DeleteAsync(
        string objectKey,
        CancellationToken cancellationToken = default)
    {
        ValidateObjectKey(objectKey);

        await _s3Client.DeleteObjectAsync(
            new DeleteObjectRequest
            {
                BucketName = _options.BucketName,
                Key = objectKey
            },
            cancellationToken);
    }

    private static void ValidateObjectKey(string objectKey)
    {
        if (string.IsNullOrWhiteSpace(objectKey) ||
            objectKey.StartsWith('/') ||
            objectKey.Contains('\\') ||
            objectKey.Split('/').Any(segment =>
                segment is "." or ".."))
        {
            throw new InvalidOperationException("Invalid storage object key.");
        }
    }
}
