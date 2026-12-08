using DotBoil.Entities;
using MediatR;

namespace ButceYonet.Application.Application.Features.Wrapped.GetSharedWrapped;

public class GetSharedWrappedQuery : IRequest<BaseResponse>
{
    public string Token { get; set; }

    public GetSharedWrappedQuery()
    {
    }

    public GetSharedWrappedQuery(string token)
    {
        Token = token;
    }
}
