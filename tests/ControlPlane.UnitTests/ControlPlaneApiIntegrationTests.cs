using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AegisCloud.ControlPlane.Application.Contracts;
using AegisCloud.ControlPlane.Domain.Constants;
using AegisCloud.ControlPlane.UnitTests.TestDoubles;
using Xunit;

namespace AegisCloud.ControlPlane.UnitTests;

public sealed class ControlPlaneApiIntegrationTests : IClassFixture<TestApiFactory>
{
    private readonly TestApiFactory _factory;

    public ControlPlaneApiIntegrationTests(TestApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<string> GetTokenAsync(HttpClient client, string tenantId, string userId, string role)
    {
        var response = await client.PostAsJsonAsync("/api/auth/token", new TokenRequest(tenantId, userId, role));
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<TokenResponse>();
        Assert.NotNull(payload);
        return payload.AccessToken;
    }

    private static MultipartFormDataContent CreateFileContent(string fileName, string body, string contentType = "text/plain")
    {
        var content = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(body));
        fileContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        content.Add(fileContent, "file", fileName);
        return content;
    }

    [Fact]
    public async Task ProtectedEndpoints_Return401_WhenUnauthenticated()
    {
        using var client = _factory.CreateClient();

        var docsResponse = await client.GetAsync("/api/documents");
        var auditResponse = await client.GetAsync("/api/audit-logs");

        Assert.Equal(HttpStatusCode.Unauthorized, docsResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, auditResponse.StatusCode);
    }

    [Fact]
    public async Task MultiTenantIsolation_TenantBCannotSeeOrDeleteTenantADocumentsOrAuditLogs()
    {
        using var clientA = _factory.CreateClient();
        using var clientB = _factory.CreateClient();

        var tokenA = await GetTokenAsync(clientA, "tenant-iso-a", "alice-admin", Roles.Admin);
        var tokenB = await GetTokenAsync(clientB, "tenant-iso-b", "bob-admin", Roles.Admin);

        clientA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenA);
        clientB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenB);

        // Tenant A uploads a document
        using var form = CreateFileContent("kvkk-policy.md", "# Confidential Policy for Tenant A", "text/markdown");
        var uploadResp = await clientA.PostAsync("/api/documents", form);
        Assert.Equal(HttpStatusCode.Accepted, uploadResp.StatusCode);

        var uploadedDoc = await uploadResp.Content.ReadFromJsonAsync<DocumentResponse>();
        Assert.NotNull(uploadedDoc);
        Assert.Equal("tenant-iso-a", uploadedDoc.TenantId);
        Assert.Equal("Pending", uploadedDoc.Status);

        // Tenant A sees its document
        var listA = await clientA.GetFromJsonAsync<List<DocumentResponse>>("/api/documents");
        Assert.NotNull(listA);
        Assert.Contains(listA, d => d.Id == uploadedDoc.Id);

        // Tenant B MUST NOT see Tenant A's document in list, detail, delete, or audit logs
        var listB = await clientB.GetFromJsonAsync<List<DocumentResponse>>("/api/documents");
        Assert.NotNull(listB);
        Assert.DoesNotContain(listB, d => d.Id == uploadedDoc.Id);

        var getByIdB = await clientB.GetAsync($"/api/documents/{uploadedDoc.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getByIdB.StatusCode);

        var deleteB = await clientB.DeleteAsync($"/api/documents/{uploadedDoc.Id}");
        Assert.Equal(HttpStatusCode.NotFound, deleteB.StatusCode);

        var auditLogsB = await clientB.GetFromJsonAsync<List<AuditLogResponse>>("/api/audit-logs");
        Assert.NotNull(auditLogsB);
        Assert.All(auditLogsB, log => Assert.Equal("tenant-iso-b", log.TenantId));
        Assert.DoesNotContain(auditLogsB, log => log.ResourceId == uploadedDoc.Id.ToString("D"));
    }

    [Fact]
    public async Task RbacMatrix_EnforcesAdminAnalystViewerPermissions()
    {
        using var adminClient = _factory.CreateClient();
        using var analystClient = _factory.CreateClient();
        using var viewerClient = _factory.CreateClient();

        const string tenant = "tenant-rbac";
        var adminToken = await GetTokenAsync(adminClient, tenant, "u-admin", Roles.Admin);
        var analystToken = await GetTokenAsync(analystClient, tenant, "u-analyst", Roles.Analyst);
        var viewerToken = await GetTokenAsync(viewerClient, tenant, "u-viewer", Roles.Viewer);

        adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
        analystClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", analystToken);
        viewerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", viewerToken);

        // Viewer cannot upload or read audit logs
        using (var viewerForm = CreateFileContent("viewer.txt", "denied"))
        {
            var viewerUpload = await viewerClient.PostAsync("/api/documents", viewerForm);
            Assert.Equal(HttpStatusCode.Forbidden, viewerUpload.StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await viewerClient.GetAsync("/api/audit-logs")).StatusCode);

        // Analyst can upload, cannot read audit logs, cannot delete
        DocumentResponse? analystDoc;
        using (var analystForm = CreateFileContent("analyst-report.txt", "quarterly cloud sizing"))
        {
            var analystUpload = await analystClient.PostAsync("/api/documents", analystForm);
            Assert.Equal(HttpStatusCode.Accepted, analystUpload.StatusCode);
            analystDoc = await analystUpload.Content.ReadFromJsonAsync<DocumentResponse>();
            Assert.NotNull(analystDoc);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await analystClient.GetAsync("/api/audit-logs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await analystClient.DeleteAsync($"/api/documents/{analystDoc.Id}")).StatusCode);

        // Admin can view audit logs and delete the document
        var adminAuditResp = await adminClient.GetAsync("/api/audit-logs");
        Assert.Equal(HttpStatusCode.OK, adminAuditResp.StatusCode);

        var adminDeleteResp = await adminClient.DeleteAsync($"/api/documents/{analystDoc.Id}");
        Assert.Equal(HttpStatusCode.NoContent, adminDeleteResp.StatusCode);
    }

    [Fact]
    public async Task InvalidUpload_ReturnsRfc7807ProblemDetailsWithCorrelationId()
    {
        using var client = _factory.CreateClient();
        var token = await GetTokenAsync(client, "tenant-err", "admin-err", Roles.Admin);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        client.DefaultRequestHeaders.Add("X-Correlation-Id", "corr-test-999");

        using var form = CreateFileContent("script.sh", "#!/bin/sh\necho hi");
        var response = await client.PostAsync("/api/documents", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("X-Correlation-Id", out var corrHeaders));
        Assert.Equal("corr-test-999", corrHeaders.Single());

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(400, json.GetProperty("status").GetInt32());
        Assert.Equal("Validation Error", json.GetProperty("title").GetString());
        Assert.Equal("corr-test-999", json.GetProperty("correlationId").GetString());
    }

    [Fact]
    public async Task HealthAndMetricsEndpoints_RespondSuccessfully()
    {
        using var client = _factory.CreateClient();

        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);

        var metrics = await client.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.OK, metrics.StatusCode);
        var metricsBody = await metrics.Content.ReadAsStringAsync();
        Assert.Contains("# TYPE", metricsBody);
    }
}
