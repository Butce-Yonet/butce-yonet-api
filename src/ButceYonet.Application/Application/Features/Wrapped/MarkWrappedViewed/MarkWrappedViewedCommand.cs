using DotBoil.Entities;
using MediatR;

namespace ButceYonet.Application.Application.Features.Wrapped.MarkWrappedViewed;

public class MarkWrappedViewedCommand : IRequest<BaseResponse>
{
    public int Year { get; set; }

    public MarkWrappedViewedCommand()
    {
    }

    public MarkWrappedViewedCommand(int year)
    {
        Year = year;
    }
}
