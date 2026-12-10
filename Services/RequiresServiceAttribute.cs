using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using SiteFlow.Data;
using SiteFlow.Models;

namespace SiteFlow.Services;

/// <summary>
/// Sends the client to the Services page when <paramref name="featureKey"/> is locked for them
/// (a catalog service with "LocksFeature" exists and the client has no active subscription to it).
/// Use <see cref="ContentTypeFeature"/> for the News/Events/Documents controller: the feature is taken
/// from the "type" argument, or from the content item when the action only receives an id.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequiresServiceAttribute : Attribute, IAsyncActionFilter
{
    public const string ContentTypeFeature = "@content-type";
    private readonly string _featureKey;
    public RequiresServiceAttribute(string featureKey) { _featureKey = featureKey; }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var services = context.HttpContext.RequestServices;
        var client = await services.GetRequiredService<ICurrentClientService>().GetCurrentClientAsync();
        if (client is null) { await next(); return; }

        var feature = _featureKey;
        if (feature == ContentTypeFeature)
        {
            string? type = context.ActionArguments.TryGetValue("type", out var t) ? t as string : null;
            if (type is null && context.ActionArguments.TryGetValue("id", out var idValue) && idValue is int id && id > 0)
                type = await services.GetRequiredService<ApplicationDbContext>().PortalContentItems.Where(x => x.Id == id).Select(x => x.Type).FirstOrDefaultAsync();
            feature = ServiceFeatures.ForContentType(type) ?? ServiceFeatures.News;
        }

        if (await services.GetRequiredService<IServiceSubscriptionService>().IsFeatureUnlockedAsync(client.Id, feature)) { await next(); return; }

        context.Result = new RedirectToActionResult("Index", "Services", new { area = "Client", feature });
    }
}
