using DotBoil.Entities;
using MediatR;

namespace ButceYonet.Application.Application.Features.Wrapped.ShareWrapped;

public class ShareWrappedCommand : IRequest<BaseResponse>
{
    public int Year { get; set; }

    public ShareWrappedCommand()
    {
    }

    public ShareWrappedCommand(int year)
    {
        Year = year;
    }
}
