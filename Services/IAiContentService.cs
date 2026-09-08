namespace SiteFlow.Services;

public interface IAiContentService
{
    bool IsConfigured { get; }
    string ModelName { get; }
    Task<IReadOnlyList<AiContentVariant>> GenerateVariantsAsync(AiContentRequest request, CancellationToken cancellationToken = default);
}

public sealed record AiContentRequest(
    string ContentType,
    string Topic,
    string Audience,
    string Tone,
    string InstitutionName,
    string InstitutionType);

public sealed record AiContentVariant(
    string Label,
    string Title,
    string Summary,
    string BodyHtml);
