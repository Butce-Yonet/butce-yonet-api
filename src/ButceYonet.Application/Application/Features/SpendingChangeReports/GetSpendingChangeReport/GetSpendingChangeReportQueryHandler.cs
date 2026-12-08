using System.Net;
using AutoMapper;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Shared;
using ButceYonet.Application.Application.Shared.Dtos;
using ButceYonet.Application.Application.SpendingChange;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Enums;
using ButceYonet.Application.Domain.Exceptions;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.Caching;
using DotBoil.Entities;
using DotBoil.EFCore;
using DotBoil.Localization;
using DotBoil.Parameter;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Application.Features.SpendingChangeReports.GetSpendingChangeReport;

public class GetSpendingChangeReportQueryHandler : BaseHandler<GetSpendingChangeReportQuery, BaseResponse>
{
    private const int DriverTransactionCount = 3;

    private readonly ButceYonetDbContext _context;
    private readonly IBudgetSpendingCalculator _spendingCalculator;
    private readonly IRepository<CategorizedTransactionReportV2, ButceYonetDbContext> _categorizedRepository;
    private readonly IRepository<NonCategorizedTransactionReport, ButceYonetDbContext> _nonCategorizedRepository;

    public GetSpendingChangeReportQueryHandler(
        ICache cache,
        IUser user,
        IMapper mapper,
        ILocalize localize,
        IParameterManager parameter,
        IUserPlanValidator userPlanValidator,
        ButceYonetDbContext context,
        IBudgetSpendingCalculator spendingCalculator,
        IRepository<CategorizedTransactionReportV2, ButceYonetDbContext> categorizedRepository,
        IRepository<NonCategorizedTransactionReport, ButceYonetDbContext> nonCategorizedRepository)
        : base(cache, user, mapper, localize, parameter, userPlanValidator)
    {
        _context = context;
        _spendingCalculator = spendingCalculator;
        _categorizedRepository = categorizedRepository;
        _nonCategorizedRepository = nonCategorizedRepository;
    }

    public override async Task<BaseResponse> ExecuteRequest(GetSpendingChangeReportQuery request, CancellationToken cancellationToken)
    {
        var currency = await _context.Currencies
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CurrencyId && !c.IsDeleted, cancellationToken);

        if (currency is null)
            throw new NotFoundException(typeof(Currency));

        var today = AppTime.Today;
        var key = await ReportCache.KeyAsync(_cache, $"{request}-{today:yyyyMMdd}", _user.Id);
        var dto = await _cache.GetOrSetAsync(key, () => BuildAsync(request, currency, today, cancellationToken), TimeSpan.FromMinutes(15));

        return BaseResponse.Response(dto, HttpStatusCode.OK);
    }

    private async Task<SpendingChangeReportDto> BuildAsync(GetSpendingChangeReportQuery request, Currency currency, DateTime today, CancellationToken cancellationToken)
    {
        var userId = _user.Id;
        var currencyId = currency.Id;
        var periods = SpendingChangePeriodResolver.Resolve(
            request.TryGetPeriod(out var month) ? month : null, request.StartDay, request.Comparison, today);

        var current = periods.Current;
        var comparisons = periods.Comparisons;
        var from = periods.ComparisonSpan.Start;
        var to = current.End;

        // Giderler bütçe ekranıyla aynı kaynaktan (bkz. budget-suggestions.md › 6.3).
        var snapshot = await _spendingCalculator.LoadAsync(userId, from, to, cancellationToken);

        decimal Previous(int? labelId)
        {
            var budget = new Budget { UserLabelId = labelId, CurrencyId = currencyId };
            return SpendingChangeBuilder.Average(comparisons.Select(c => snapshot.GetSpent(budget, c.Start, c.End)).ToList());
        }

        decimal Current(int? labelId) =>
            snapshot.GetSpent(new Budget { UserLabelId = labelId, CurrencyId = currencyId }, current.Start, current.End);

        var labelIds = await _categorizedRepository
            .GetAll()
            .Where(r =>
                r.NotebookV2.UserId == userId &&
                r.TransactionType == TransactionTypes.Expense &&
                r.CurrencyId == currencyId &&
                r.Term >= from &&
                r.Term <= to)
            .Select(r => r.UserLabelId)
            .Distinct()
            .ToListAsync(cancellationToken);

        // Silinmiş etiketler de: geçmiş harcamaları rapor tablolarında duruyor, çıkarılırsa köprü kapanmaz.
        var labels = await _context.UserLabels
            .AsNoTracking()
            .Where(l => labelIds.Contains(l.Id))
            .Select(l => new { l.Id, l.Name, l.ColorCode, l.IsDeleted })
            .ToListAsync(cancellationToken);

        var amounts = labels
            .Select(l => new SpendingLabelAmount(l.Id, l.Name, l.ColorCode, l.IsDeleted, Previous(l.Id), Current(l.Id)))
            .ToList();

        var result = SpendingChangeBuilder.Build(Previous(null), Current(null), amounts, request.Top);

        var income = await LoadIncomeAsync(userId, currencyId, from, to, comparisons, current, cancellationToken);
        var drivers = await LoadDriversAsync(userId, currencyId, current, result.DriverLabelIds, cancellationToken);

        var currentEndExclusive = current.End.AddDays(1);
        var unlabeledExpenseCount = await _context.TransactionsV2
            .AsNoTracking()
            .CountAsync(t =>
                !t.IsDeleted &&
                t.NotebookV2.UserId == userId &&
                t.CurrencyId == currencyId &&
                t.TransactionType == TransactionTypes.Expense &&
                !t.IsMatched &&
                t.TransactionDate >= current.Start &&
                t.TransactionDate < currentEndExclusive,
                cancellationToken);

        var span = periods.ComparisonSpan;
        return new SpendingChangeReportDto
        {
            Currency = _mapper.Map<CurrencyDto>(currency),
            CompareTo = request.Comparison,
            Current = new DateRangeDto { StartDate = current.Start, EndDate = current.End },
            Comparison = new DateRangeDto { StartDate = span.Start, EndDate = span.End },
            IsPartial = periods.IsPartial,
            DaysCompared = periods.DaysCompared,
            PreviousTotal = result.PreviousTotal,
            CurrentTotal = result.CurrentTotal,
            TotalDelta = result.TotalDelta,
            TotalDeltaPercent = result.TotalDeltaPercent,
            Items = result.Items.Select(i => new SpendingChangeItemDto
            {
                Label = new SpendingChangeLabelDto { Id = i.LabelId, Name = i.Name, ColorCode = i.ColorCode, IsDeleted = i.IsDeleted },
                PreviousAmount = i.PreviousAmount,
                CurrentAmount = i.CurrentAmount,
                Delta = i.Delta,
                DeltaPercent = i.DeltaPercent,
                ChangeType = i.ChangeType
            }).ToList(),
            OtherLabels = result.OtherLabels is null ? null : new SpendingChangeOtherLabelsDto
            {
                Count = result.OtherLabels.Count,
                PreviousAmount = result.OtherLabels.PreviousAmount,
                CurrentAmount = result.OtherLabels.CurrentAmount,
                Delta = result.OtherLabels.Delta
            },
            MultiLabelAdjustment = result.MultiLabelAdjustment,
            Drivers = drivers,
            Income = income,
            Net = new AmountChangeDto
            {
                PreviousAmount = income.PreviousAmount - result.PreviousTotal,
                CurrentAmount = income.CurrentAmount - result.CurrentTotal,
                Delta = (income.CurrentAmount - result.CurrentTotal) - (income.PreviousAmount - result.PreviousTotal)
            },
            UnlabeledExpenseCount = unlabeledExpenseCount
        };
    }

    private async Task<AmountChangeDto> LoadIncomeAsync(
        int userId, int currencyId, DateTime from, DateTime to,
        IReadOnlyList<DateRange> comparisons, DateRange current, CancellationToken cancellationToken)
    {
        var rows = await _nonCategorizedRepository
            .GetAll()
            .Where(r =>
                r.NotebookV2.UserId == userId &&
                r.TransactionType == TransactionTypes.Income &&
                r.CurrencyId == currencyId &&
                r.Term >= from &&
                r.Term <= to)
            .GroupBy(r => r.Term)
            .Select(g => new { Term = g.Key, Amount = g.Sum(r => r.Amount) })
            .ToListAsync(cancellationToken);

        decimal Sum(DateRange range) => rows.Where(r => r.Term >= range.Start && r.Term <= range.End).Sum(r => r.Amount);

        var previous = SpendingChangeBuilder.Average(comparisons.Select(Sum).ToList());
        var currentAmount = Sum(current);

        return new AmountChangeDto { PreviousAmount = previous, CurrentAmount = currentAmount, Delta = currentAmount - previous };
    }

    /// <summary>En çok artan etiketlerin şimdiki dönemdeki en büyük giderleri; tek sorgu, dağıtım bellekte.</summary>
    private async Task<List<SpendingChangeDriverDto>> LoadDriversAsync(
        int userId, int currencyId, DateRange current, IReadOnlyList<int> labelIds, CancellationToken cancellationToken)
    {
        if (labelIds.Count == 0)
            return new List<SpendingChangeDriverDto>();

        var endExclusive = current.End.AddDays(1);
        var rows = await _context.TransactionLabelsV2
            .AsNoTracking()
            .Where(tl =>
                !tl.IsDeleted &&
                labelIds.Contains(tl.UserLabelId) &&
                !tl.TransactionV2.IsDeleted &&
                tl.TransactionV2.NotebookV2.UserId == userId &&
                tl.TransactionV2.CurrencyId == currencyId &&
                tl.TransactionV2.TransactionType == TransactionTypes.Expense &&
                tl.TransactionV2.TransactionDate >= current.Start &&
                tl.TransactionV2.TransactionDate < endExclusive)
            .Select(tl => new
            {
                tl.UserLabelId,
                tl.TransactionV2.Id,
                tl.TransactionV2.Name,
                tl.TransactionV2.Amount,
                tl.TransactionV2.TransactionDate
            })
            .ToListAsync(cancellationToken);

        return labelIds
            .Select(labelId => new SpendingChangeDriverDto
            {
                LabelId = labelId,
                Transactions = rows
                    .Where(r => r.UserLabelId == labelId)
                    .DistinctBy(r => r.Id)
                    .OrderByDescending(r => r.Amount)
                    .ThenByDescending(r => r.TransactionDate)
                    .Take(DriverTransactionCount)
                    .Select(r => new SpendingChangeDriverTransactionDto
                    {
                        Id = r.Id,
                        Name = r.Name,
                        Amount = r.Amount,
                        TransactionDate = r.TransactionDate
                    })
                    .ToList()
            })
            .ToList();
    }
}
