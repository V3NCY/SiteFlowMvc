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
    public DbSet<TeamHandoff> TeamHandoffs => Set<TeamHandoff>();
    public DbSet<SavedAdminSearch> SavedAdminSearches => Set<SavedAdminSearch>();
    public DbSet<ManagedSiteProfile> ManagedSiteProfiles => Set<ManagedSiteProfile>();
    public DbSet<PaymentRecord> PaymentRecords => Set<PaymentRecord>();
    public DbSet<TemplateDesignRevision> TemplateDesignRevisions => Set<TemplateDesignRevision>();
    public DbSet<ServiceOffering> ServiceOfferings => Set<ServiceOffering>();
    public DbSet<ClientServiceSubscription> ClientServiceSubscriptions => Set<ClientServiceSubscription>();
    public DbSet<ServiceSubscriptionEvent> ServiceSubscriptionEvents => Set<ServiceSubscriptionEvent>();
    public DbSet<SiteCredential> SiteCredentials => Set<SiteCredential>();
    public DbSet<ContractTermination> ContractTerminations => Set<ContractTermination>();
    public DbSet<SitePackage> SitePackages => Set<SitePackage>();
    public DbSet<SiteExtraCharge> SiteExtraCharges => Set<SiteExtraCharge>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<ClientAccount>().HasIndex(x => x.Slug).IsUnique();
        builder.Entity<WebsiteTemplate>().HasIndex(x => x.Slug).IsUnique();
        builder.Entity<ClientMembership>().HasIndex(x => new { x.ClientAccountId, x.UserId }).IsUnique();
        builder.Entity<CmsPage>().HasIndex(x => new { x.WebsiteId, x.Slug }).IsUnique();
        builder.Entity<CmsPage>().HasIndex(x => new { x.WebsiteId, x.MigrationSourceKey });
        builder.Entity<CmsPageRevision>().HasIndex(x => new { x.CmsPageId, x.CreatedAtUtc });
        builder.Entity<CmsAuditEntry>().HasIndex(x => new { x.WebsiteId, x.CreatedAtUtc });
        builder.Entity<WebsiteMigrationPlan>().HasIndex(x => x.WebsiteId).IsUnique();
        builder.Entity<MigrationRedirect>().HasIndex(x => new { x.WebsiteId, x.SourcePath }).IsUnique();
        builder.Entity<LaunchChecklistItem>().HasIndex(x => new { x.WebsiteId, x.Key }).IsUnique();
        builder.Entity<PortalContentItem>().HasIndex(x => new { x.WebsiteId, x.Type, x.Slug }).IsUnique();
        builder.Entity<TeamHandoff>().HasIndex(x => new { x.ToUserId, x.Status, x.DueAtUtc });
        builder.Entity<TeamHandoff>().HasIndex(x => new { x.WebsiteRequestId, x.Status });
        builder.Entity<TeamOrder>().HasQueryFilter(x => !x.IsArchived && !x.IsDeleted);
        builder.Entity<SavedAdminSearch>().HasIndex(x => new { x.UserId, x.Name }).IsUnique();
        builder.Entity<ManagedSiteProfile>().HasIndex(x => x.WebsiteId).IsUnique();
        builder.Entity<ManagedSiteProfile>().HasIndex(x => x.SourceNumber).IsUnique();
        builder.Entity<ManagedSiteProfile>()
            .HasOne(x => x.Website)
            .WithOne(x => x.ManagedProfile)
            .HasForeignKey<ManagedSiteProfile>(x => x.WebsiteId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Entity<PaymentRecord>().HasIndex(x => new { x.ManagedSiteProfileId, x.PaidThroughDate });
        builder.Entity<TemplateDesignRevision>().HasIndex(x => new { x.WebsiteTemplateId, x.CreatedAtUtc });
        builder.Entity<PaymentRecord>().Property(x => x.Amount).HasPrecision(12, 2);
        builder.Entity<Website>().Property(x => x.UptimePercent).HasPrecision(5, 2);
        builder.Entity<ServiceOffering>().HasIndex(x => x.Code).IsUnique();
        builder.Entity<ServiceOffering>().Property(x => x.Price).HasPrecision(12, 2);
        builder.Entity<ClientServiceSubscription>().Property(x => x.Price).HasPrecision(12, 2);
        builder.Entity<ClientServiceSubscription>().HasIndex(x => new { x.ClientAccountId, x.Status });
        builder.Entity<ServiceSubscriptionEvent>().Property(x => x.Amount).HasPrecision(12, 2);
        builder.Entity<ServiceSubscriptionEvent>()
            .HasOne(x => x.Subscription).WithMany(x => x.Events)
            .HasForeignKey(x => x.ClientServiceSubscriptionId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<SiteCredential>().HasIndex(x => x.WebsiteId);
        builder.Entity<ContractTermination>().HasIndex(x => new { x.WebsiteId, x.Stage });
        builder.Entity<ContractTermination>().Ignore(x => x.IsOpen).Ignore(x => x.DaysLeft);
        builder.Entity<SitePackage>().HasIndex(x => x.WebsiteId).IsUnique();
        builder.Entity<SitePackage>().HasIndex(x => x.ClientAccountId);
        builder.Entity<SitePackage>().Property(x => x.MonthlyFee).HasPrecision(12, 2);
        builder.Entity<SitePackage>().Property(x => x.ExtraRatePer30Min).HasPrecision(12, 2);
        builder.Entity<SitePackage>().Ignore(x => x.ContractEndDate);
        builder.Entity<SiteExtraCharge>().HasIndex(x => new { x.WebsiteId, x.Status });
        builder.Entity<SiteExtraCharge>().Property(x => x.Amount).HasPrecision(12, 2);
    }
}
