namespace SiteFlow.Models;

public static class TeamRoles
{
    public const string SuperAdmin = "SuperAdmin";
    public const string WebDesigner = "WebDesigner";
    public const string SysAdmin = "SysAdmin";
    public const string CallCenter = "CallCenter";
    public const string QA = "QA";
    public const string Marketing = "Marketing";

    public static readonly string[] FunctionalRoles =
    {
        SuperAdmin, WebDesigner, SysAdmin, CallCenter, QA, Marketing
    };

    public static readonly string[] JobRoles =
    {
        WebDesigner, SysAdmin, CallCenter, QA, Marketing
    };

    public static string Label(string role) => role switch
    {
        SuperAdmin => "Супер администратор",
        WebDesigner => "Уеб дизайнер",
        SysAdmin => "Системен администратор",
        CallCenter => "Кол център",
        QA => "QA специалист",
        Marketing => "Маркетинг",
        _ => "Член на екипа"
    };

    public static string Description(string role) => role switch
    {
        SuperAdmin => "Пълен контрол, екип, права, архив и одобрения.",
        WebDesigner => "Шаблони, визуален редактор, структура и съдържание.",
        SysAdmin => "Тестови домейни, миграция, DNS, SSL и системни настройки.",
        CallCenter => "Нови заявки, контакт с клиента и събиране на бриф.",
        QA => "Проверки, забележки, връщане за корекция и одобрение.",
        Marketing => "Съдържание, кампании и клиентска комуникация.",
        _ => "Оперативен достъп според възложените задачи."
    };
}

public static class TeamPolicies
{
    public const string Operations = "TeamOperations";
    public const string ManageTeam = "ManageTeam";
    public const string ManageDesign = "ManageDesign";
    public const string ManageInfrastructure = "ManageInfrastructure";
}
