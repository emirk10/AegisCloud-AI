using System.Collections.Concurrent;
using AegisCloud.ControlPlane.Application.Abstractions;
using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace AegisCloud.ControlPlane.UnitTests.TestDoubles;

public sealed class FakeObjectStorageService : IObjectStorageService
{
    public ConcurrentDictionary<string, byte[]> Objects { get; } = new();
    public bool ThrowOnUpload { get; set; }

    public async Task UploadAsync(
        string storageKey,
        Stream content,
        long sizeBytes,
        string contentType,
        CancellationToken ct = default)
    {
        if (ThrowOnUpload)
            throw new IOException("Simulated MinIO upload failure.");

        using var ms = new MemoryStream();
        await content.CopyToAsync(ms, ct);
        Objects[storageKey] = ms.ToArray();
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        Objects.TryRemove(storageKey, out _);
        return Task.CompletedTask;
    }
}

public sealed class FakeEventPublisher : IEventPublisher
{
    public ConcurrentQueue<DocumentUploadedEvent> PublishedEvents { get; } = new();

    public Task PublishDocumentUploadedAsync(DocumentUploadedEvent @event, CancellationToken ct = default)
    {
        PublishedEvents.Enqueue(@event);
        return Task.CompletedTask;
    }
}

public sealed class TestApiFactory : WebApplicationFactory<Program>
{
    private readonly string _databaseName = $"aegis-test-{Guid.NewGuid():N}";

    public FakeObjectStorageService FakeStorage { get; } = new();
    public FakeEventPublisher FakePublisher { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:PostgreSQL"] = "Host=localhost;Port=5434;Database=test;Username=test;Password=test",
                ["ConnectionStrings:Redis"] = "",
                ["Jwt:Issuer"] = "AegisCloud.ControlPlane.Test",
                ["Jwt:Audience"] = "AegisCloud.Clients.Test",
                ["Jwt:SigningKey"] = "unit_test_signing_key_with_more_than_32_characters_12345",
                ["Jwt:ExpirationMinutes"] = "60"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ControlPlaneDbContext>>();
            services.RemoveAll<ControlPlaneDbContext>();
            services.RemoveAll<IConnectionMultiplexer>();
            services.RemoveAll<IObjectStorageService>();
            services.RemoveAll<IEventPublisher>();

            services.AddDbContext<ControlPlaneDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));

            services.AddSingleton<IObjectStorageService>(FakeStorage);
            services.AddSingleton<IEventPublisher>(FakePublisher);
        });
    }
}
