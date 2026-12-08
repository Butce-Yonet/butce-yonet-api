using DotBoil.Entities;
using MediatR;

namespace ButceYonet.Application.Application.Features.Wrapped.GetWrapped;

public class GetWrappedQuery : IRequest<BaseResponse>
{
    public int Year { get; set; }

    public GetWrappedQuery()
    {
    }

    public GetWrappedQuery(int year)
    {
        Year = year;
    }
}
