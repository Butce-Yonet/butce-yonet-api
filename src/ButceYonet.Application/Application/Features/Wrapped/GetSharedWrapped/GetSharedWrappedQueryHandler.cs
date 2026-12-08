using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using ButceYonet.Application.Application.Wrapped;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Exceptions;
using ButceYonet.Application.Infrastructure.Data;
using ButceYonet.Application.Infrastructure.Services;
using DotBoil.EFCore;
using DotBoil.Entities;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Application.Features.Wrapped.GetSharedWrapped;

/// <summary>
/// Anonim paylaşım görüntüleme. Kısıtlı payload: persona, oranlar ve sayılar. Kullanıcı bağlamı yok, bu yüzden
/// BaseHandler'dan türemez. Geçersiz token → 404.
/// </summary>
public partial class GetSharedWrappedQueryHandler : IRequestHandler<GetSharedWrappedQuery, BaseResponse>
{
    private readonly IRepository<YearInReview, ButceYonetDbContext> _reviewRepository;

    public GetSharedWrappedQueryHandler(IRepository<YearInReview, ButceYonetDbContext> reviewRepository)
    {
        _reviewRepository = reviewRepository;
    }

    public async Task<BaseResponse> Handle(GetSharedWrappedQuery request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(request.Token) || !TokenPattern().IsMatch(request.Token))
            throw new NotFoundException(typeof(YearInReview));

        var review = await _reviewRepository
            .Get()
            .Where(r => r.ShareToken == request.Token && r.IsEligible)
            .FirstOrDefaultAsync(cancellationToken);

        if (review is null)
            throw new NotFoundException(typeof(YearInReview));

        return BaseResponse.Response(ToSharedDto(review), HttpStatusCode.OK);
    }

    internal static SharedWrappedDto ToSharedDto(YearInReview review)
    {
        var cards = (JsonSerializer.Deserialize<List<WrappedCardDto>>(review.PayloadJson, WrappedGenerator.PayloadJsonOptions) ?? new())
            .GroupBy(c => c.Type)
            .ToDictionary(g => g.Key, g => g.First().Data);

        var dto = new SharedWrappedDto { Year = review.Year, Persona = review.Persona ?? WrappedPersonas.Balanced };

        // Kart JSON'undan sadece izin verilen alanlar tek tek okunur; yeni bir kart alanı yanlışlıkla public olmaz.
        if (cards.TryGetValue(WrappedCardTypes.Summary, out var summary))
            dto.SavingsRate = summary.GetProperty("savingsRate").GetDecimal();

        if (cards.TryGetValue(WrappedCardTypes.TopLabels, out var topLabels))
            dto.TopLabelShares = topLabels.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("share").GetDecimal()).ToList();
        else if (cards.TryGetValue(WrappedCardTypes.TopLabel, out var topLabel))
            dto.TopLabelShares = new List<decimal> { topLabel.GetProperty("share").GetDecimal() };

        if (cards.TryGetValue(WrappedCardTypes.Consistency, out var consistency))
        {
            dto.TransactionCount = consistency.GetProperty("transactionCount").GetInt32();
            dto.LongestStreak = consistency.GetProperty("longestStreak").GetInt32();
            dto.ActiveDays = consistency.GetProperty("activeDays").GetInt32();
        }

        if (cards.TryGetValue(WrappedCardTypes.Goals, out var goals))
            dto.GoalsCompleted = goals.GetProperty("completed").GetInt32();

        return dto;
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{22}$")]
    private static partial Regex TokenPattern();
}
