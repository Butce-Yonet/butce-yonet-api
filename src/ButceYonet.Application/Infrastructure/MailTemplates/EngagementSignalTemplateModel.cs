namespace ButceYonet.Application.Infrastructure.MailTemplates;

// Tüm EngagementSignal tipleri için ortak mail modeli. Metinler ButceYonet.Mail grubundaki
// "{Key}.Title" / "{Key}.Body" anahtarlarından gelir; Args push ile aynı sırada {0}, {1}... olarak verilir.
public class EngagementSignalTemplateModel : LocalizedMailTemplateModel
{
    public string UserName { get; set; }

    /// <summary>Örn. "EngagementSignal.GoalCompleted" ya da "EngagementSignal.BudgetExceededGeneral"</summary>
    public string Key { get; set; }

    public object[] Args { get; set; } = Array.Empty<object>();
}
