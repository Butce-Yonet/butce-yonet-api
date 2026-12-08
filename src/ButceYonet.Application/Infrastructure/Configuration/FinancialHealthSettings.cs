using System.Globalization;
using DotBoil.Parameter;

namespace ButceYonet.Application.Infrastructure.Configuration;

/// <summary>
/// FinancialHealthScoreJob parametreleri (Parameters tablosu, Section = "FinancialHealthScoreJob").
/// Satır yoksa varsayılanlar kullanılır. Bkz. docs/financial-health-score.md › 8.
/// </summary>
public sealed class FinancialHealthSettings
{
    public const string Section = "FinancialHealthScoreJob";

    public bool IsActive { get; init; } = true;
    public bool NotificationsEnabled { get; init; } = true;
    public int NotificationsPerHour { get; init; } = 1500;

    /// <summary>YYYY-MM. Sadece ForceUserIds ile birlikte kullanılır; boşsa geçen ay.</summary>
    public DateTime? ForcePeriod { get; init; }
    public IReadOnlyList<int> ForceUserIds { get; init; } = Array.Empty<int>();

    public static async Task<FinancialHealthSettings> LoadAsync(IParameterManager parameters)
    {
        // Eksik parametrede GetParameterValue<bool> false döner; varsayılanı true olanlar için hepsi string okunur.
        async Task<string?> Read(string name) => await parameters.GetParameterValue<string>(Section, name);
        var defaults = new FinancialHealthSettings();

        return new FinancialHealthSettings
        {
            IsActive = bool.TryParse(await Read(nameof(IsActive)), out var isActive) ? isActive : defaults.IsActive,
            NotificationsEnabled = bool.TryParse(await Read(nameof(NotificationsEnabled)), out var notify) ? notify : defaults.NotificationsEnabled,
            NotificationsPerHour = int.TryParse(await Read(nameof(NotificationsPerHour)), out var perHour) && perHour > 0 ? perHour : defaults.NotificationsPerHour,
            ForcePeriod = DateTime.TryParseExact(await Read(nameof(ForcePeriod)), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var period)
                ? period
                : null,
            ForceUserIds = ParseIds(await Read(nameof(ForceUserIds)))
        };
    }

    private static IReadOnlyList<int> ParseIds(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? Array.Empty<int>()
            : value.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(v => int.TryParse(v, out var id) ? id : (int?)null)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();
}
