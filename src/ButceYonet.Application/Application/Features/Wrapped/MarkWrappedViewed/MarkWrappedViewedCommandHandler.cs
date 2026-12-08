using System.Net;
using AutoMapper;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Exceptions;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.Caching;
using DotBoil.EFCore;
using DotBoil.Entities;
using DotBoil.Localization;
using DotBoil.Parameter;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Application.Features.Wrapped.MarkWrappedViewed;

/// <summary>ViewedAt'i ilk çağrıda yazar; sonraki çağrılar no-op (ViewedAt IS NULL koşullu tek UPDATE).</summary>
public class MarkWrappedViewedCommandHandler : BaseHandler<MarkWrappedViewedCommand, BaseResponse>
{
    private readonly IRepository<YearInReview, ButceYonetDbContext> _reviewRepository;

    public MarkWrappedViewedCommandHandler(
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

    public override async Task<BaseResponse> ExecuteRequest(MarkWrappedViewedCommand request, CancellationToken cancellationToken)
    {
        var exists = await _reviewRepository
            .Get()
            .AnyAsync(r => r.UserId == _user.Id && r.Year == request.Year, cancellationToken);

        if (!exists)
            throw new NotFoundException(typeof(YearInReview));

        var now = DateTime.UtcNow;
        await _reviewRepository
            .Get()
            .Where(r => r.UserId == _user.Id && r.Year == request.Year && r.ViewedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.ViewedAt, now), cancellationToken);

        return BaseResponse.Response(new { }, HttpStatusCode.OK);
    }
}
