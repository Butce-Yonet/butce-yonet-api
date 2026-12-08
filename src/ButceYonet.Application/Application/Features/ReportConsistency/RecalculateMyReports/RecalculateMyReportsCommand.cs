using DotBoil.Entities;
using MediatR;

namespace ButceYonet.Application.Application.Features.ReportConsistency.RecalculateMyReports;

/// <summary>Giriş yapan kullanıcının raporlarını işlemlerinden kontrol eder ve farkları onarır. Gövde yok.</summary>
public class RecalculateMyReportsCommand : IRequest<BaseResponse>
{
}
