using System.Net;
using System.Security.Cryptography;
using AutoMapper;
using ButceYonet.Application.Application.Interfaces;
using ButceYonet.Application.Application.Wrapped;
using ButceYonet.Application.Domain.Entities;
using ButceYonet.Application.Domain.Exceptions;
using ButceYonet.Application.Infrastructure.Configuration;
using ButceYonet.Application.Infrastructure.Data;
using DotBoil.Caching;
using DotBoil.EFCore;
using DotBoil.Entities;
using DotBoil.Localization;
using DotBoil.Parameter;
using Microsoft.EntityFrameworkCore;

namespace ButceYonet.Application.Application.Features.Wrapped.ShareWrapped;

/// <summary>Paylaşım token'ı üretir ya da mevcut olanı döner. Sadece uygun (ready) özetler paylaşılabilir.</summary>
public class ShareWrappedCommandHandler : BaseHandler<ShareWrappedCommand, BaseResponse>
{
    private readonly IRepository<YearInReview, ButceYonetDbContext> _reviewRepository;
    private readonly WrappedOptions _options;

    public ShareWrappedCommandHandler(
        ICache cache,
        IUser user,
        IMapper mapper,
        ILocalize localize,
        IParameterManager parameter,
        IUserPlanValidator userPlanValidator,
        IRepository<YearInReview, ButceYonetDbContext> reviewRepository,
        WrappedOptions options)
        : base(cache, user, mapper, localize, parameter, userPlanValidator)
    {
        _reviewRepository = reviewRepository;
        _options = options;
    }

    public override async Task<BaseResponse> ExecuteRequest(ShareWrappedCommand request, CancellationToken cancellationToken)
    {
        var review = await FindAsync(request.Year, cancellationToken);

        if (review is null || !review.IsEligible)
            throw new NotFoundException(typeof(YearInReview));

        if (review.ShareToken is null)
        {
            // Koşullu UPDATE: eşzamanlı iki istekte ilk yazan kazanır, ikincisi aynı token'ı okur.
            await _reviewRepository
                .Get()
                .Where(r => r.Id == review.Id && r.ShareToken == null)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.ShareToken, NewToken()), cancellationToken);

            review = await FindAsync(request.Year, cancellationToken);
        }

        var token = review!.ShareToken;
        return BaseResponse.Response(new WrappedShareDto
        {
            Token = token,
            Url = $"{_options.PublicBaseUrl.TrimEnd('/')}/wrapped/{token}"
        }, HttpStatusCode.OK);
    }

    private Task<YearInReview?> FindAsync(int year, CancellationToken cancellationToken) =>
        _reviewRepository
            .Get()
            .Where(r => r.UserId == _user.Id && r.Year == year)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>128 bit rastgele değer, 22 karakter base64url. Tahmin edilemez, kullanıcı bilgisi içermez.</summary>
    internal static string NewToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
}
