using System.IdentityModel.Tokens.Jwt;
using System.Text;
using AegisCloud.ControlPlane.Application.Abstractions;
using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Application.Exceptions;
using AegisCloud.ControlPlane.Application.Handlers;
using AegisCloud.ControlPlane.Application.Security;
using AegisCloud.ControlPlane.Domain.Constants;
using AegisCloud.ControlPlane.Domain.Entities;
using AegisCloud.ControlPlane.Domain.Enums;
using AegisCloud.ControlPlane.Infrastructure.Options;
using AegisCloud.ControlPlane.Infrastructure.Persistence;
using AegisCloud.ControlPlane.Infrastructure.Security;
using AegisCloud.ControlPlane.UnitTests.TestDoubles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AegisCloud.ControlPlane.UnitTests;

public sealed class DomainAndHandlerUnitTests
{
    private static ControlPlaneDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<ControlPlaneDbContext>()
            .UseInMemoryDatabase($"handler-tests-{Guid.NewGuid():N}")
            .Options;
        return new ControlPlaneDbContext(options);
    }

    private sealed class StubTenantContextAccessor(TenantUserContext context) : ITenantContextAccessor
    {
        public TenantUserContext GetRequiredContext() => context;
        public string GetCorrelationId() => context.CorrelationId;
    }

    [Fact]
    public void Document_CreatePending_BuildsTenantPrefixedStorageKey()
    {
        var docId = Guid.NewGuid();
        var doc = Document.CreatePending(
            id: docId,
            tenantId: "tenant-alpha",
            fileName: "policy.pdf",
            contentType: "application/pdf",
            sizeBytes: 1024,
            uploadedBy: "user-1",
            utcNow: DateTimeOffset.UtcNow);

        Assert.Equal($"tenants/tenant-alpha/{docId:D}/policy.pdf", doc.StorageKey);
        Assert.Equal(DocumentStatus.Pending, doc.Status);
    }

    [Fact]
    public async Task UploadDocumentHandler_SanitizesFileName_AndPublishesTenantScopedEvent()
    {
        await using var db = CreateInMemoryDb();
        var docRepo = new DocumentRepository(db);
        var auditRepo = new AuditLogRepository(db);
        var storage = new FakeObjectStorageService();
        var publisher = new FakeEventPublisher();
        var ctx = new StubTenantContextAccessor(new TenantUserContext("analyst-1", "tenant-a", Roles.Analyst, "corr-123"));

        var handler = new UploadDocumentHandler(
            docRepo,
            auditRepo,
            storage,
            publisher,
            ctx,
            TimeProvider.System,
            NullLogger<UploadDocumentHandler>.Instance);

        var bytes = Encoding.UTF8.GetBytes("# KVKK Policy\nSafe content");
        await using var stream = new MemoryStream(bytes);

        var result = await handler.HandleAsync(new UploadDocumentInput(
            FileName: "../../secret policy (2026)!.md",
            ContentType: "application/octet-stream",
            SizeBytes: bytes.Length,
            Content: stream));

        Assert.Equal("tenant-a", result.TenantId);
        Assert.Equal("Pending", result.Status);
        Assert.Equal("text/markdown", result.ContentType);
        Assert.DoesNotContain("..", result.FileName);
        Assert.EndsWith(".md", result.FileName);
        Assert.StartsWith($"tenants/tenant-a/{result.Id:D}/", result.StorageKey);

        Assert.True(storage.Objects.ContainsKey(result.StorageKey));
        Assert.Single(publisher.PublishedEvents);
        Assert.True(publisher.PublishedEvents.TryDequeue(out var published));
        Assert.Equal(result.Id, published.DocumentId);
        Assert.Equal("tenant-a", published.TenantId);
        Assert.Equal("corr-123", published.CorrelationId);

        var logs = await auditRepo.ListByTenantAsync("tenant-a");
        Assert.Single(logs);
        Assert.Equal(AuditActions.DocumentUploaded, logs[0].Action);
    }

    [Theory]
    [InlineData("malware.exe")]
    [InlineData("archive.zip")]
    [InlineData("noextension")]
    public async Task UploadDocumentHandler_RejectsUnsupportedExtensions(string fileName)
    {
        await using var db = CreateInMemoryDb();
        var handler = new UploadDocumentHandler(
            new DocumentRepository(db),
            new AuditLogRepository(db),
            new FakeObjectStorageService(),
            new FakeEventPublisher(),
            new StubTenantContextAccessor(new TenantUserContext("admin-1", "tenant-a", Roles.Admin, "corr-1")),
            TimeProvider.System,
            NullLogger<UploadDocumentHandler>.Instance);

        await using var stream = new MemoryStream("abc"u8.ToArray());

        await Assert.ThrowsAsync<AppValidationException>(() => handler.HandleAsync(new UploadDocumentInput(
            FileName: fileName,
            ContentType: "application/octet-stream",
            SizeBytes: 3,
            Content: stream)));
    }

    [Fact]
    public async Task UploadDocumentHandler_RejectsFileLargerThan10Mb()
    {
        await using var db = CreateInMemoryDb();
        var handler = new UploadDocumentHandler(
            new DocumentRepository(db),
            new AuditLogRepository(db),
            new FakeObjectStorageService(),
            new FakeEventPublisher(),
            new StubTenantContextAccessor(new TenantUserContext("admin-1", "tenant-a", Roles.Admin, "corr-1")),
            TimeProvider.System,
            NullLogger<UploadDocumentHandler>.Instance);

        await using var stream = new MemoryStream([1, 2, 3]);

        await Assert.ThrowsAsync<AppValidationException>(() => handler.HandleAsync(new UploadDocumentInput(
            FileName: "huge.pdf",
            ContentType: "application/pdf",
            SizeBytes: UploadDocumentHandler.MaxFileSizeBytes + 1,
            Content: stream)));
    }

    [Fact]
    public async Task ListDocumentsHandler_ViewerOnlySeesIndexedDocumentsInOwnTenant()
    {
        await using var db = CreateInMemoryDb();
        var now = DateTimeOffset.UtcNow;

        var pendingDoc = Document.CreatePending(Guid.NewGuid(), "tenant-a", "pending.txt", "text/plain", 10, "u1", now);
        var indexedDoc = Document.CreatePending(Guid.NewGuid(), "tenant-a", "indexed.txt", "text/plain", 10, "u1", now.AddSeconds(1));
        indexedDoc.MarkIndexed(3, "{\"TCKN\":1}", now.AddSeconds(2));

        var otherTenantIndexed = Document.CreatePending(Guid.NewGuid(), "tenant-b", "other.txt", "text/plain", 10, "u2", now.AddSeconds(3));
        otherTenantIndexed.MarkIndexed(2, "{}", now.AddSeconds(4));

        db.Documents.AddRange(pendingDoc, indexedDoc, otherTenantIndexed);
        await db.SaveChangesAsync();

        var viewerHandler = new ListDocumentsHandler(
            new DocumentRepository(db),
            new StubTenantContextAccessor(new TenantUserContext("viewer-1", "tenant-a", Roles.Viewer, "corr-v")));

        var viewerDocs = await viewerHandler.HandleAsync();
        Assert.Single(viewerDocs);
        Assert.Equal(indexedDoc.Id, viewerDocs[0].Id);

        var analystHandler = new ListDocumentsHandler(
            new DocumentRepository(db),
            new StubTenantContextAccessor(new TenantUserContext("analyst-1", "tenant-a", Roles.Analyst, "corr-a")));

        var analystDocs = await analystHandler.HandleAsync();
        Assert.Equal(2, analystDocs.Count);
    }

    [Fact]
    public async Task IssueTokenHandler_GeneratesValidJwtWithExpectedClaims()
    {
        await using var db = CreateInMemoryDb();
        var jwtOptions = Options.Create(new JwtOptions
        {
            Issuer = "AegisCloud.ControlPlane",
            Audience = "AegisCloud.Clients",
            SigningKey = "test_signing_key_must_be_at_least_32_bytes_long_12345",
            ExpirationMinutes = 60
        });

        var generator = new JwtTokenGenerator(jwtOptions, TimeProvider.System);
        var auditRepo = new AuditLogRepository(db);
        var handler = new IssueTokenHandler(
            generator,
            auditRepo,
            new StubTenantContextAccessor(new TenantUserContext("anon", "none", Roles.Viewer, "corr-token")),
            TimeProvider.System);

        var response = await handler.HandleAsync(new TokenRequest("tenant-turkcell", "emir-admin", "admin"));

        Assert.Equal("Bearer", response.TokenType);
        Assert.Equal("Admin", response.Role);

        var parsed = new JwtSecurityTokenHandler().ReadJwtToken(response.AccessToken);
        Assert.Equal("emir-admin", parsed.Subject);
        Assert.Equal("tenant-turkcell", parsed.Claims.First(c => c.Type == ClaimNames.TenantId).Value);
        Assert.Equal("Admin", parsed.Claims.First(c => c.Type == ClaimNames.Role).Value);

        var logs = await auditRepo.ListByTenantAsync("tenant-turkcell");
        Assert.Single(logs);
        Assert.Equal(AuditActions.TokenIssued, logs[0].Action);
    }

    [Theory]
    [InlineData("../evil", "user1", "Admin")]
    [InlineData("tenant-a", "user1", "SuperRoot")]
    public async Task IssueTokenHandler_RejectsInvalidTenantOrRole(string tenantId, string userId, string role)
    {
        await using var db = CreateInMemoryDb();
        var jwtOptions = Options.Create(new JwtOptions
        {
            SigningKey = "test_signing_key_must_be_at_least_32_bytes_long_12345"
        });

        var handler = new IssueTokenHandler(
            new JwtTokenGenerator(jwtOptions, TimeProvider.System),
            new AuditLogRepository(db),
            new StubTenantContextAccessor(new TenantUserContext("anon", "none", Roles.Viewer, "corr-bad")),
            TimeProvider.System);

        await Assert.ThrowsAsync<AppValidationException>(() =>
            handler.HandleAsync(new TokenRequest(tenantId, userId, role)));
    }
}
