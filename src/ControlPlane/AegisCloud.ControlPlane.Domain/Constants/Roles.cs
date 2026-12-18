namespace AegisCloud.ControlPlane.Domain.Constants;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Analyst = "Analyst";
    public const string Viewer = "Viewer";

    private static readonly Dictionary<string, string> NormalizedMap = new(StringComparer.OrdinalIgnoreCase)
    {
        [Admin] = Admin,
        [Analyst] = Analyst,
        [Viewer] = Viewer
    };

    public static bool TryNormalize(string? role, out string normalized)
    {
        if (!string.IsNullOrWhiteSpace(role) && NormalizedMap.TryGetValue(role.Trim(), out var match))
        {
            normalized = match;
            return true;
        }

        normalized = string.Empty;
        return false;
    }
}

public static class AuditActions
{
    public const string TokenIssued = "TOKEN_ISSUED";
    public const string DocumentUploaded = "DOCUMENT_UPLOADED";
    public const string DocumentDeleted = "DOCUMENT_DELETED";
    public const string DocumentIndexed = "DOCUMENT_INDEXED";
    public const string DocumentIndexingFailed = "DOCUMENT_INDEXING_FAILED";
    public const string RagQuery = "RAG_QUERY";
}

public static class ClaimNames
{
    public const string TenantId = "tenant_id";
    public const string Role = "role";
}
