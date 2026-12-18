using AegisCloud.ControlPlane.Domain.Entities;
using AegisCloud.ControlPlane.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace AegisCloud.ControlPlane.Infrastructure.Persistence;

public sealed class ControlPlaneDbContext(DbContextOptions<ControlPlaneDbContext> options) : DbContext(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Document>(entity =>
        {
            entity.ToTable("documents");
            entity.HasKey(d => d.Id);

            entity.Property(d => d.Id).HasColumnName("id");
            entity.Property(d => d.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(d => d.FileName).HasColumnName("file_name").HasMaxLength(255).IsRequired();
            entity.Property(d => d.ContentType).HasColumnName("content_type").HasMaxLength(100).IsRequired();
            entity.Property(d => d.SizeBytes).HasColumnName("size_bytes").IsRequired();
            entity.Property(d => d.StorageKey).HasColumnName("storage_key").HasMaxLength(512).IsRequired();
            entity.Property(d => d.Status)
                .HasColumnName("status")
                .HasMaxLength(32)
                .HasConversion(
                    v => v.ToString(),
                    v => Enum.Parse<DocumentStatus>(v, true))
                .IsRequired();
            entity.Property(d => d.UploadedBy).HasColumnName("uploaded_by").HasMaxLength(100).IsRequired();
            entity.Property(d => d.ChunkCount).HasColumnName("chunk_count").IsRequired();
            entity.Property(d => d.PiiRedactionSummaryJson)
                .HasColumnName("pii_redaction_summary")
                .HasColumnType("jsonb");
            entity.Property(d => d.ErrorMessage).HasColumnName("error_message");
            entity.Property(d => d.CreatedAt).HasColumnName("created_at").IsRequired();
            entity.Property(d => d.UpdatedAt).HasColumnName("updated_at").IsRequired();

            entity.HasIndex(d => new { d.TenantId, d.CreatedAt });
            entity.HasIndex(d => new { d.TenantId, d.Status });
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("audit_logs");
            entity.HasKey(a => a.Id);

            entity.Property(a => a.Id).HasColumnName("id");
            entity.Property(a => a.TenantId).HasColumnName("tenant_id").HasMaxLength(100).IsRequired();
            entity.Property(a => a.UserId).HasColumnName("user_id").HasMaxLength(100).IsRequired();
            entity.Property(a => a.UserRole).HasColumnName("user_role").HasMaxLength(32).IsRequired();
            entity.Property(a => a.Action).HasColumnName("action").HasMaxLength(64).IsRequired();
            entity.Property(a => a.ResourceType).HasColumnName("resource_type").HasMaxLength(64).IsRequired();
            entity.Property(a => a.ResourceId).HasColumnName("resource_id").HasMaxLength(128);
            entity.Property(a => a.CorrelationId).HasColumnName("correlation_id").HasMaxLength(64).IsRequired();
            entity.Property(a => a.MetadataJson)
                .HasColumnName("metadata")
                .HasColumnType("jsonb")
                .IsRequired();
            entity.Property(a => a.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(a => new { a.TenantId, a.CreatedAt });
        });
    }
}
