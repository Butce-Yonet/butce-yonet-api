using ButceYonet.Application.Domain.Enums;
using DotBoil.Parameter;

namespace ButceYonet.Application.Infrastructure.Configuration;

/// <summary>
/// ReportConsistencyCheckJob parametreleri (Parameters tablosu, Section = "ReportConsistencyCheckJob").
/// Satır yoksa dokümandaki varsayılan kullanılır. Bkz. docs/report-consistency-check.md › 7.
/// Parametreler DotBoil tarafından önbellekte tutulur; değişiklik önbellek süresi dolunca etkili olur.
/// </summary>
public sealed class ReportConsistencySettings
{
    public const string Section = "ReportConsistencyCheckJob";

    public bool IsActive { get; init; } = true;
    public ReportConsistencyMode Mode { get; init; } = ReportConsistencyMode.ReportOnly;
    public int SliceCount { get; init; } = 30;
    public int MaxRepairBucketsPerUser { get; init; } = 200;
    public IReadOnlyList<int> ForceUserIds { get; init; } = Array.Empty<int>();

    public static async Task<ReportConsistencySettings> LoadAsync(IParameterManager parameters)
    {
        // Eksik parametrede GetParameterValue<bool> false döner; IsActive'in varsayılanı true olduğu için hepsi string okunur.
        async Task<string?> Read(string name) => await parameters.GetParameterValue<string>(Section, name);

        var defaults = new ReportConsistencySettings();

        return new ReportConsistencySettings
        {
            IsActive = bool.TryParse(await Read(nameof(IsActive)), out var isActive) ? isActive : defaults.IsActive,
            Mode = Enum.TryParse<ReportConsistencyMode>(await Read(nameof(Mode)), true, out var mode) && mode != ReportConsistencyMode.UserTriggered
                ? mode
                : defaults.Mode,
            SliceCount = int.TryParse(await Read(nameof(SliceCount)), out var slice) && slice > 0 ? slice : defaults.SliceCount,
            MaxRepairBucketsPerUser = int.TryParse(await Read(nameof(MaxRepairBucketsPerUser)), out var max) && max >= 0 ? max : defaults.MaxRepairBucketsPerUser,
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
