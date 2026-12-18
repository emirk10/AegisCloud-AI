using AegisCloud.ControlPlane.Application.Abstractions;
using AegisCloud.ControlPlane.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;

namespace AegisCloud.ControlPlane.Infrastructure.Storage;

public sealed class MinioObjectStorageService(
    IMinioClient minioClient,
    IOptions<MinioOptions> options,
    ILogger<MinioObjectStorageService> logger) : IObjectStorageService
{
    private readonly MinioOptions _options = options.Value;
    private readonly SemaphoreSlim _bucketLock = new(1, 1);
    private volatile bool _bucketVerified;

    public async Task UploadAsync(
        string storageKey,
        Stream content,
        long sizeBytes,
        string contentType,
        CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);

        if (content.CanSeek)
            content.Position = 0;

        var putArgs = new PutObjectArgs()
            .WithBucket(_options.BucketName)
            .WithObject(storageKey)
            .WithStreamData(content)
            .WithObjectSize(sizeBytes)
            .WithContentType(contentType);

        await minioClient.PutObjectAsync(putArgs, ct);
    }

    public async Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        await EnsureBucketExistsAsync(ct);

        var removeArgs = new RemoveObjectArgs()
            .WithBucket(_options.BucketName)
            .WithObject(storageKey);

        await minioClient.RemoveObjectAsync(removeArgs, ct);
    }

    private async Task EnsureBucketExistsAsync(CancellationToken ct)
    {
        if (_bucketVerified)
            return;

        await _bucketLock.WaitAsync(ct);
        try
        {
            if (_bucketVerified)
                return;

            var exists = await minioClient.BucketExistsAsync(
                new BucketExistsArgs().WithBucket(_options.BucketName),
                ct);

            if (!exists)
            {
                await minioClient.MakeBucketAsync(
                    new MakeBucketArgs().WithBucket(_options.BucketName),
                    ct);
                logger.LogInformation("Created MinIO bucket {BucketName}", _options.BucketName);
            }

            _bucketVerified = true;
        }
        finally
        {
            _bucketLock.Release();
        }
    }
}
