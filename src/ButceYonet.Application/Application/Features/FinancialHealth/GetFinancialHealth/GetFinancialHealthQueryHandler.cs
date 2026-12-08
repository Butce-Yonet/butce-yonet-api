using System.Net;
using System.Text.Json;
using AutoMapper;
using ButceYonet.Application.Application.FinancialHealth;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Shared.Dtos;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Infrastructure.Data;
using ButceYonet.Application.Infrastructure.Services;
using DotBoil.Caching;
using DotBoil.Entities;
using DotBoil.Localization;
using DotBoil.Parameter;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Application.Features.FinancialHealth.GetFinancialHealth;

/// <summary>Son (ya da istenen ayın) skorunu, önceki ayla farkı ve 12 aylık geçmişi döner. Her zaman 200; durum Status alanında.</summary>
public class GetFinancialHealthQueryHandler : BaseHandler<GetFinancialHealthQuery, BaseResponse>
{
    public const int HistoryMonths = 12;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(15);

    private readonly ButceYonetDbContext _context;

    public GetFinancialHealthQueryHandler(
        ICache cache,
        IUser user,
        IMapper mapper,
        ILocalize localize,
        IParameterManager parameter,
        IUserPlanValidator userPlanValidator,
        ButceYonetDbContext context)
        : base(cache, user, mapper, localize, parameter, userPlanValidator)
    {
        _context = context;
    }

    public static string CacheKey(string? period, int userId) =>
        $"DotBoil:ButceYonet:Report:FinancialHealth:{(string.IsNullOrEmpty(period) ? "latest" : period)}:{userId}";

    public override async Task<BaseResponse> ExecuteRequest(GetFinancialHealthQuery request, CancellationToken cancellationToken)
    {
        var dto = await _cache.GetOrSetAsync(
            CacheKey(request.Period, _user.Id),
            () => BuildAsync(request, cancellationToken),
            CacheDuration);

        return BaseResponse.Response(dto, HttpStatusCode.OK);
    }

    private async Task<FinancialHealthDto> BuildAsync(GetFinancialHealthQuery request, CancellationToken cancellationToken)
    {
        var scores = _context.FinancialHealthScores
            .AsNoTracking()
            .Where(s => !s.IsDeleted && s.UserId == _user.Id);

        var targetQuery = request.TryGetPeriod(out var period)
            ? scores.Where(s => s.Period == period)
            : scores.OrderByDescending(s => s.Period);

        var target = await targetQuery
            .Include(s => s.Currency)
            .FirstOrDefaultAsync(cancellationToken);

        if (target is null)
            return new FinancialHealthDto { Status = FinancialHealthStatuses.NotAvailable };

        var historyStart = target.Period.AddMonths(-(HistoryMonths - 1));
        var history = await scores
            .Where(s => s.Period >= historyStart && s.Period <= target.Period)
            .OrderBy(s => s.Period)
            .Select(s => new { s.Period, s.Status, s.Score })
            .ToListAsync(cancellationToken);

        var components = Deserialize<List<FinancialHealthComponentDto>>(target.ComponentsJson);
        var dto = new FinancialHealthDto
        {
            Status = ToStatus(target.Status),
            Period = target.Period,
            Currency = target.Currency is null ? null : _mapper.Map<CurrencyDto>(target.Currency),
            Score = target.Score,
            Band = target.Band,
            Components = components,
            Actions = Deserialize<List<FinancialHealthActionDto>>(target.ActionsJson),
            History = history.Select(h => new FinancialHealthHistoryItemDto
            {
                Period = h.Period,
                Status = ToStatus(h.Status),
                Score = h.Score
            }).ToList(),
            CalculationVersion = target.CalculationVersion,
            CalculatedAt = DateTime.SpecifyKind(target.CalculatedAt, DateTimeKind.Utc)
        };

        if (target.Status == FinancialHealthStatus.Scored)
        {
            var previousPeriod = target.Period.AddMonths(-1);
            var previous = await scores
                .Where(s => s.Period == previousPeriod && s.Status == FinancialHealthStatus.Scored)
                .FirstOrDefaultAsync(cancellationToken);

            if (previous is not null)
            {
                dto.PreviousScore = previous.Score;
                dto.ScoreChange = target.Score - previous.Score;
                dto.TopMover = FinancialHealthTrend.TopMover(components, Deserialize<List<FinancialHealthComponentDto>>(previous.ComponentsJson));
            }
        }

        return dto;
    }

    private static string ToStatus(FinancialHealthStatus status) =>
        status == FinancialHealthStatus.Scored ? FinancialHealthStatuses.Scored : FinancialHealthStatuses.InsufficientData;

    private static T Deserialize<T>(string json) where T : new() =>
        string.IsNullOrEmpty(json) ? new T() : JsonSerializer.Deserialize<T>(json, FinancialHealthScoreService.JsonOptions) ?? new T();
}
