using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;
using SiteFlow.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Data Source=siteflow.db";

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(TeamPolicies.Operations, policy => policy.RequireRole(
        "Admin", "Staff", TeamRoles.SuperAdmin, TeamRoles.WebDesigner,
        TeamRoles.SysAdmin, TeamRoles.CallCenter, TeamRoles.QA, TeamRoles.Marketing));
    options.AddPolicy(TeamPolicies.ManageTeam, policy => policy.RequireRole("Admin", TeamRoles.SuperAdmin));
    options.AddPolicy(TeamPolicies.ManageDesign, policy => policy.RequireRole(
        "Admin", TeamRoles.SuperAdmin, TeamRoles.WebDesigner, TeamRoles.SysAdmin));
    options.AddPolicy(TeamPolicies.ManageInfrastructure, policy => policy.RequireRole(
        "Admin", TeamRoles.SuperAdmin, TeamRoles.SysAdmin));
});

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Account/Login";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.Cookie.Name = "SiteFlow.Auth";
    options.SlidingExpiration = true;
});

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient<IWebsiteMonitoringService, WebsiteMonitoringService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("SiteFlow-Monitor/1.0");
});
builder.Services.AddHttpClient<IAiContentService, OpenAiContentService>(client =>
{
    client.BaseAddress = new Uri("https://api.openai.com/v1/");
    client.Timeout = TimeSpan.FromSeconds(75);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("SiteFlow-Bobi/1.0");
});
builder.Services.AddScoped<ICurrentClientService, CurrentClientService>();
builder.Services.AddScoped<IRequestWorkflowService, RequestWorkflowService>();
builder.Services.AddScoped<IWebsiteProvisioningService, WebsiteProvisioningService>();
builder.Services.AddScoped<ICmsOperationsService, CmsOperationsService>();
builder.Services.AddScoped<ManagedSitesImporter>();
builder.Services.AddScoped<IServiceSubscriptionService, ServiceSubscriptionService>();
builder.Services.AddHostedService<ServiceExpirationWorker>();
builder.Services.AddScoped<IContractTerminationService, ContractTerminationService>();
builder.Services.AddScoped<ISitePackageService, SitePackageService>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    await SeedData.InitializeAsync(scope.ServiceProvider);
    var importIndex = Array.FindIndex(args, x => string.Equals(x, "--import-managed-sites", StringComparison.OrdinalIgnoreCase));
    if (importIndex >= 0 && importIndex + 1 < args.Length)
    {
        var result = await scope.ServiceProvider.GetRequiredService<ManagedSitesImporter>().ImportAsync(args[importIndex + 1]);
        Console.WriteLine($"Managed sites import completed. Created: {result.Created}, updated: {result.Updated}.");
        return;
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
