using ButceYonet.Application.Application.FinancialHealth;
using ButceYonet.Application.Domain.Entities;

namespace ButceYonet.Application.Application.Interfaces;

public interface IFinancialHealthScoreService
{
    /// <summary>Kullanıcının <paramref name="period"/> ayı için skor girdilerini DB'den yükler. Bkz. docs/financial-health-score.md › 7.1.</summary>
    Task<FinancialHealthInput> LoadInputAsync(int userId, DateTime period, CancellationToken cancellationToken = default);

    /// <summary>Girdileri yükler, skoru hesaplar ve <paramref name="score"/>'u doldurur (UserId ve Period dolu olmalı). Kaydetmez.</summary>
    Task ComputeAsync(FinancialHealthScore score, CancellationToken cancellationToken = default);
}
