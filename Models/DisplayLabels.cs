namespace SiteFlow.Models;

public static class DisplayLabels
{
    public static string RequestStatusLabel(RequestStatus status) => status switch
    {
        RequestStatus.Waiting => "Чака контакт",
        RequestStatus.InContact => "В контакт",
        RequestStatus.ForDesigner => "За дизайнер",
        RequestStatus.ForAdmin => "За системен админ",
        RequestStatus.NeedsReview => "За QA преглед",
        RequestStatus.QA => "QA проверка",
        RequestStatus.Online => "Онлайн",
        RequestStatus.Denied => "Отказан",
        RequestStatus.Error => "Грешка",
        RequestStatus.NeedsAttention => "Нуждае се от внимание",
        RequestStatus.ReadyToLaunch => "Одобрен за пускане",
        _ => status.ToString()
    };

    public static string RequestStatusDescription(RequestStatus status) => status switch
    {
        RequestStatus.Waiting => "Никой от екипа още не е поел клиента.",
        RequestStatus.InContact => "Клиентът е поет и се уточняват изискванията.",
        RequestStatus.ForDesigner => "Дизайнерът подготвя цветове, структура и съдържание.",
        RequestStatus.ForAdmin => "Нужна е миграция, домейн, хостинг или техническа настройка.",
        RequestStatus.NeedsReview => "Готово е за вътрешен преглед преди финално QA.",
        RequestStatus.QA => "Проверяват се съдържание, форми, мобилна версия и технически детайли.",
        RequestStatus.Online => "Сайтът е публикуван и работи.",
        RequestStatus.Denied => "Заявката е отказана или спряна.",
        RequestStatus.Error => "Има проблем, който трябва да се провери от дизайнер и системен админ.",
        RequestStatus.NeedsAttention => "Екипът трябва отново да се свърже с клиента.",
        RequestStatus.ReadyToLaunch => "Клиентът е потвърдил сайта. Системният администратор трябва да го качи на официалния домейн.",
        _ => ""
    };

    public static string RequestStatusClass(RequestStatus status) => status switch
    {
        RequestStatus.Online => "success",
        RequestStatus.Error or RequestStatus.Denied => "critical",
        RequestStatus.NeedsAttention or RequestStatus.ForAdmin or RequestStatus.ReadyToLaunch => "warning",
        RequestStatus.ForDesigner or RequestStatus.NeedsReview or RequestStatus.QA => "normal",
        _ => ""
    };

    public static string OwnerColorClass(ApplicationUser? user)
    {
        if (user is null) return "owner-unassigned";
        var profile = $"{user.UserName} {user.Email} {user.DisplayName} {user.Department} {user.JobTitle}".ToLowerInvariant();
        if (profile.Contains("venceslava") || profile.Contains("венцеслава")) return "owner-venceslava";
        if (profile.Contains("design") || profile.Contains("дизайн")) return "owner-design";
        if (profile.Contains("infrastructure") || profile.Contains("sys") || profile.Contains("system") || profile.Contains("инфраструктура")) return "owner-sysadmin";
        if (profile.Contains("call")) return "owner-callcenter";
        if (profile.Contains("qa") || profile.Contains("quality")) return "owner-qa";
        if (profile.Contains("marketing") || profile.Contains("маркетинг")) return "owner-marketing";
        return "owner-default";
    }

    public static string WebsiteStatusLabel(WebsiteStatus status) => status switch
    {
        WebsiteStatus.Setup => "Настройка",
        WebsiteStatus.Healthy => "Работи",
        WebsiteStatus.Warning => "Предупреждение",
        WebsiteStatus.Critical => "Критично",
        WebsiteStatus.Maintenance => "Поддръжка",
        WebsiteStatus.ReadyToLaunch => "Готов за пускане",
        _ => status.ToString()
    };

    public static string ContentStatusLabel(ContentStatus status) => status switch
    {
        ContentStatus.Draft => "Чернова",
        ContentStatus.Published => "Публикувана",
        ContentStatus.Archived => "Архивирана",
        _ => status.ToString()
    };

    public static string WorkPriorityLabel(WorkPriority priority) => priority switch
    {
        WorkPriority.Low => "Нисък",
        WorkPriority.Normal => "Нормален",
        WorkPriority.High => "Висок",
        WorkPriority.Critical => "Критичен",
        _ => priority.ToString()
    };

    public static string WorkStatusLabel(WorkStatus status) => status switch
    {
        WorkStatus.Queued => "На опашка",
        WorkStatus.InProgress => "В работа",
        WorkStatus.Blocked => "Блокирано",
        WorkStatus.Done => "Готово",
        _ => status.ToString()
    };

    public static string WorkStatusClass(WorkStatus status) => status switch
    {
        WorkStatus.Queued => "queued",
        WorkStatus.InProgress => "inprogress",
        WorkStatus.Blocked => "blocked",
        WorkStatus.Done => "done",
        _ => ""
    };

    public static string WorkStatusDescription(WorkStatus status) => status switch
    {
        WorkStatus.Queued => "Още не е започната. Някой от екипа трябва да я поеме.",
        WorkStatus.InProgress => "Вече се работи по нея и трябва да се следи срокът.",
        WorkStatus.Blocked => "Има пречка: липсва информация, достъп, решение или потвърждение.",
        WorkStatus.Done => "Затворена задача. Остава само история в системата.",
        _ => ""
    };

    public static string WorkPriorityClass(WorkPriority priority) => priority switch
    {
        WorkPriority.Low => "low",
        WorkPriority.Normal => "normal",
        WorkPriority.High => "high",
        WorkPriority.Critical => "critical",
        _ => ""
    };
}
