using System.Security.Cryptography;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Boilerplate.BuildingBlocks.Errors;
using Microsoft.Extensions.Options;

namespace Boilerplate.BuildingBlocks.Storage;

/// <summary>Cloudflare R2, or any S3-compatible store.</summary>
public sealed class StorageOptions
{
    public const string Section = "Storage";

    public string? Endpoint { get; init; }
    public string? AccessKeyId { get; init; }
    public string? SecretAccessKey { get; init; }
    public string Bucket { get; init; } = "uploads";
    public string? PublicUrl { get; init; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Endpoint)
        && !string.IsNullOrWhiteSpace(AccessKeyId)
        && !string.IsNullOrWhiteSpace(SecretAccessKey);
}

public interface IFileStorage
{
    Task UploadAsync(string key, Stream content, string contentType, CancellationToken cancellationToken);

    Task DeleteAsync(string key, CancellationToken cancellationToken);

    Task<string> DownloadUrlAsync(string key, TimeSpan lifetime);

    Task<string> UploadUrlAsync(string key, string contentType, TimeSpan lifetime);

    string PublicUrl(string key);

    /// <summary>Null when the URL does not point into this store.</summary>
    string? KeyFromUrl(string url);
}

public static class FileRules
{
    public const long MaxFileBytes = 10 * 1024 * 1024;
    public const long MaxImageBytes = 5 * 1024 * 1024;

    // The stored extension comes from the accepted content type, never from the client's file name.
    public static readonly IReadOnlyDictionary<string, string> Images = new Dictionary<string, string>
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/gif"] = "gif",
        ["image/webp"] = "webp",
    };

    public static readonly IReadOnlyDictionary<string, string> Documents = new Dictionary<string, string>(Images)
    {
        ["application/pdf"] = "pdf",
        ["text/plain"] = "txt",
        ["text/csv"] = "csv",
        ["application/msword"] = "doc",
        ["application/vnd.openxmlformats-officedocument.wordprocessingml.document"] = "docx",
    };

    public static string Extension(string? contentType, IReadOnlyDictionary<string, string> allowed) =>
        contentType is not null && allowed.TryGetValue(contentType, out var extension)
            ? extension
            : throw ApiException.BadRequest("FILE_TYPE_NOT_ALLOWED", "File type not allowed");

    public static void EnsureSize(long length, long max)
    {
        if (length <= 0 || length > max)
        {
            throw ApiException.BadRequest("FILE_SIZE_INVALID", $"File must be between 1 byte and {max / 1024 / 1024}MB");
        }
    }

    /// <summary>Keys are {folder}/{ownerId}/{random}.{extension}; ownership checks rely on that shape.</summary>
    public static string NewKey(string folder, int ownerId, string extension) =>
        $"{folder}/{ownerId}/{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16))}.{extension}";
}

public sealed class S3FileStorage(IOptions<StorageOptions> options) : IFileStorage, IDisposable
{
    private readonly StorageOptions _options = options.Value;
    private AmazonS3Client? _client;

    private AmazonS3Client Client => _options.IsConfigured
        ? _client ??= new AmazonS3Client(
            new BasicAWSCredentials(_options.AccessKeyId, _options.SecretAccessKey),
            new AmazonS3Config
            {
                ServiceURL = _options.Endpoint,
                AuthenticationRegion = "auto",
                ForcePathStyle = true,
                // R2 rejects the SDK's newer default checksums.
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
            })
        : throw ApiException.Unavailable("File storage is not configured");

    public Task UploadAsync(string key, Stream content, string contentType, CancellationToken cancellationToken) =>
        Client.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _options.Bucket,
            Key = key,
            InputStream = content,
            ContentType = contentType,
            DisablePayloadSigning = true,
        }, cancellationToken);

    public Task DeleteAsync(string key, CancellationToken cancellationToken) =>
        Client.DeleteObjectAsync(_options.Bucket, key, cancellationToken);

    public Task<string> DownloadUrlAsync(string key, TimeSpan lifetime) => SignAsync(key, HttpVerb.GET, null, lifetime);

    public Task<string> UploadUrlAsync(string key, string contentType, TimeSpan lifetime) =>
        SignAsync(key, HttpVerb.PUT, contentType, lifetime);

    public string PublicUrl(string key) => $"{Base}/{key}";

    public string? KeyFromUrl(string url) =>
        url.StartsWith(Base + "/", StringComparison.Ordinal) ? url[(Base.Length + 1)..] : null;

    public void Dispose() => _client?.Dispose();

    private string Base => !string.IsNullOrWhiteSpace(_options.PublicUrl)
        ? _options.PublicUrl.TrimEnd('/')
        : $"{_options.Endpoint?.TrimEnd('/')}/{_options.Bucket}";

    private Task<string> SignAsync(string key, HttpVerb verb, string? contentType, TimeSpan lifetime) =>
        Client.GetPreSignedURLAsync(new GetPreSignedUrlRequest
        {
            BucketName = _options.Bucket,
            Key = key,
            Verb = verb,
            ContentType = contentType,
            Expires = DateTime.UtcNow.Add(lifetime),
            Protocol = _options.Endpoint!.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                ? Protocol.HTTP
                : Protocol.HTTPS,
        });
}
