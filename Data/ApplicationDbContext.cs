using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Models;

namespace SiteFlow.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<ClientAccount> ClientAccounts => Set<ClientAccount>();
    public DbSet<ClientMembership> ClientMemberships => Set<ClientMembership>();
    public DbSet<WebsiteTemplate> WebsiteTemplates => Set<WebsiteTemplate>();
    public DbSet<Website> Websites => Set<Website>();
    public DbSet<WebsiteRequest> WebsiteRequests => Set<WebsiteRequest>();
    public DbSet<TeamOrder> TeamOrders => Set<TeamOrder>();
    public DbSet<MonitoringIncident> MonitoringIncidents => Set<MonitoringIncident>();
    public DbSet<CmsPage> CmsPages => Set<CmsPage>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<FormSubmission> FormSubmissions => Set<FormSubmission>();
    public DbSet<BackupSnapshot> BackupSnapshots => Set<BackupSnapshot>();
    public DbSet<CmsPageRevision> CmsPageRevisions => Set<CmsPageRevision>();
    public DbSet<CmsAuditEntry> CmsAuditEntries => Set<CmsAuditEntry>();
    public DbSet<WebsiteMigrationPlan> WebsiteMigrationPlans => Set<WebsiteMigrationPlan>();
    public DbSet<MigrationRedirect> MigrationRedirects => Set<MigrationRedirect>();
    public DbSet<LaunchChecklistItem> LaunchChecklistItems => Set<LaunchChecklistItem>();
    public DbSet<PortalContentItem> PortalContentItems => Set<PortalContentItem>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<ClientAccount>().HasIndex(x => x.Slug).IsUnique();
        builder.Entity<WebsiteTemplate>().HasIndex(x => x.Slug).IsUnique();
        builder.Entity<ClientMembership>().HasIndex(x => new { x.ClientAccountId, x.UserId }).IsUnique();
        builder.Entity<CmsPage>().HasIndex(x => new { x.WebsiteId, x.Slug }).IsUnique();
        builder.Entity<CmsPageRevision>().HasIndex(x => new { x.CmsPageId, x.CreatedAtUtc });
        builder.Entity<CmsAuditEntry>().HasIndex(x => new { x.WebsiteId, x.CreatedAtUtc });
        builder.Entity<WebsiteMigrationPlan>().HasIndex(x => x.WebsiteId).IsUnique();
        builder.Entity<MigrationRedirect>().HasIndex(x => new { x.WebsiteId, x.SourcePath }).IsUnique();
        builder.Entity<LaunchChecklistItem>().HasIndex(x => new { x.WebsiteId, x.Key }).IsUnique();
        builder.Entity<PortalContentItem>().HasIndex(x => new { x.WebsiteId, x.Type, x.Slug }).IsUnique();
        builder.Entity<Website>().Property(x => x.UptimePercent).HasPrecision(5, 2);
    }
}
