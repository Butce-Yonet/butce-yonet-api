using System.Net;
using System.Text.Json;
using AutoMapper;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Wrapped;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Infrastructure.Data;
using ButceYonet.Application.Infrastructure.Services;
using DotBoil.Caching;
using DotBoil.EFCore;
using DotBoil.Entities;
using DotBoil.Localization;
using DotBoil.Parameter;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Application.Features.Wrapped.GetWrapped;

/// <summary>Dondurulmuş snapshot'ı okur. Durum HTTP koduyla değil status alanıyla döner (her zaman 200).</summary>
public class GetWrappedQueryHandler : BaseHandler<GetWrappedQuery, BaseResponse>
{
    private readonly IRepository<YearInReview, ButceYonetDbContext> _reviewRepository;

    public GetWrappedQueryHandler(
        ICache cache,
        IUser user,
        IMapper mapper,
        ILocalize localize,
        IParameterManager parameter,
        IUserPlanValidator userPlanValidator,
        IRepository<YearInReview, ButceYonetDbContext> reviewRepository)
        : base(cache, user, mapper, localize, parameter, userPlanValidator)
    {
        _reviewRepository = reviewRepository;
    }

    public override async Task<BaseResponse> ExecuteRequest(GetWrappedQuery request, CancellationToken cancellationToken)
    {
        var review = await _reviewRepository
            .Get()
            .Where(r => r.UserId == _user.Id && r.Year == request.Year)
            .Include(r => r.Currency)
            .FirstOrDefaultAsync(cancellationToken);

        return BaseResponse.Response(ToDto(review, request.Year), HttpStatusCode.OK);
    }

    internal static WrappedDto ToDto(YearInReview? review, int year)
    {
        if (review is null)
            return new WrappedDto { Year = year, Status = WrappedStatuses.NotReady };

        var dto = new WrappedDto
        {
            Year = review.Year,
            Status = review.IsEligible ? WrappedStatuses.Ready : WrappedStatuses.NotEligible,
            Version = review.Version,
            Persona = review.IsEligible ? review.Persona : null,
            GeneratedAt = DateTime.SpecifyKind(review.GeneratedAt, DateTimeKind.Utc),
            IsShared = review.ShareToken is not null
        };

        if (!review.IsEligible)
            return dto;

        if (review.Currency is not null)
            dto.Currency = new WrappedCurrencyDto { Id = review.Currency.Id, Code = review.Currency.Code, Symbol = review.Currency.Symbol };

        dto.Cards = JsonSerializer.Deserialize<List<WrappedCardDto>>(review.PayloadJson, WrappedGenerator.PayloadJsonOptions) ?? new();
        return dto;
    }
}
