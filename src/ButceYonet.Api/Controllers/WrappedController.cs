using ButceYonet.Api.Infrastructure;
using ButceYonet.Application.Application.Features.Wrapped.GetSharedWrapped;
using ButceYonet.Application.Application.Features.Wrapped.GetWrapped;
using ButceYonet.Application.Application.Features.Wrapped.MarkWrappedViewed;
using ButceYonet.Application.Application.Features.Wrapped.ShareWrapped;
using ButceYonet.Application.Application.Wrapped;
using DotBoil.Entities;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace ButceYonet.Api.Controllers;

/// <summary>Yıllık özet (Wrapped). Bkz. docs/wrapped.md › API sözleşmesi.</summary>
[Route("api/wrapped")]
public class WrappedController : BaseController
{
    public WrappedController(IMediator mediator) : base(mediator)
    {
    }

    /// <summary>
    /// Kullanıcının yıllık özetini getirir. Durum her zaman 200 + status alanıyla döner:
    /// ready (kartlar dolu), notEligible (eşik altı), notReady (henüz üretilmedi). Geçersiz yıl 400.
    /// </summary>
    [HttpGet("{year:int}")]
    [ProducesResponseType(typeof(BaseResponse<WrappedDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Get(int year)
    {
        var response = await _mediator.Send(new GetWrappedQuery(year));
        return Response(response);
    }

    /// <summary>Özetin görüntülendiğini işaretler. İlk çağrı yazar, sonrakiler no-op.</summary>
    [HttpPost("{year:int}/viewed")]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkViewed(int year)
    {
        var response = await _mediator.Send(new MarkWrappedViewedCommand(year));
        return Response(response);
    }

    /// <summary>Paylaşım linki üretir ya da mevcut olanı döner. Sadece ready özetler paylaşılabilir.</summary>
    [HttpPost("{year:int}/share")]
    [ProducesResponseType(typeof(BaseResponse<WrappedShareDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Share(int year)
    {
        var response = await _mediator.Send(new ShareWrappedCommand(year));
        return Response(response);
    }

    /// <summary>
    /// Paylaşılan özeti anonim olarak getirir. Sadece persona, oranlar ve sayılar döner; tutar ve isim dönmez.
    /// IP başına rate limit uygulanır. Geçersiz token 404.
    /// </summary>
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.WrappedShared)]
    [HttpGet("shared/{token}")]
    [ProducesResponseType(typeof(BaseResponse<SharedWrappedDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetShared(string token)
    {
        var response = await _mediator.Send(new GetSharedWrappedQuery(token));
        return Response(response);
    }
}
