using ButceYonet.Application.Application.Features.CategorizedTransactionReports.GetCategorizedTransactionReport;
using ButceYonet.Application.Application.Features.NonCategorizedTransactionReports.GetNonCategorizedTransactionReport;
using ButceYonet.Application.Application.Features.PeriodSummaryReports.GetPeriodSummaryReport;
using ButceYonet.Application.Application.Features.CategorySpendingReports.GetCategorySpendingReport;
using ButceYonet.Application.Application.Features.ReportConsistency.RecalculateMyReports;
using ButceYonet.Application.Application.Features.FinancialHealth.GetFinancialHealth;
using ButceYonet.Application.Application.Features.FinancialHealth.MarkFinancialHealthViewed;
using ButceYonet.Application.Application.Features.SpendingChangeReports.GetSpendingChangeReport;
using ButceYonet.Application.Application.Shared.Dtos;
using DotBoil.Entities;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace ButceYonet.Api.Controllers;

public class ReportsController : BaseController
{
    public ReportsController(IMediator mediator) 
        : base(mediator)
    {
    }

    /// <summary>
    /// Belirli tarihler aralarında kategorize edilmiş şekilde gelir-giderleri rapor olarak almak için kullanılır.
    /// </summary>
    /// <returns></returns>
    [HttpGet("transactions/categorized")]
    [ProducesResponseType(typeof(BaseResponse<List<CategorizedTransactionReportDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<List<CategorizedTransactionReportDto>>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(BaseResponse<List<CategorizedTransactionReportDto>>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(BaseResponse<List<CategorizedTransactionReportDto>>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(BaseResponse<List<CategorizedTransactionReportDto>>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTransactionCategories([FromQuery] GetCategorizedTransactionReportQuery request)
    {
        var response = await _mediator.Send(request);

        return Response(response);
    }

    /// <summary>
    /// Belirli tarihler aralarında kategorize edilmemiş şekilde gelir giderleri rapor olarak almak için kullanılır.
    /// </summary>
    /// <param name="request"></param>
    /// <returns></returns>
    [HttpGet("transactions/noncategorized")]
    [ProducesResponseType(typeof(BaseResponse<List<NonCategorizedTransactionReportDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<List<NonCategorizedTransactionReportDto>>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(BaseResponse<List<NonCategorizedTransactionReportDto>>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(BaseResponse<List<NonCategorizedTransactionReportDto>>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(BaseResponse<List<NonCategorizedTransactionReportDto>>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTransactionCategoriesNoncategorized([FromQuery] GetNonCategorizedTransactionReportQuery request)
    {
        var response = await _mediator.Send(request);
        
        return Response(response);
    }

    /// <summary>
    /// Dönem özeti raporu: seçilen dönem (ay / hafta / özel aralık) için toplam gelir, toplam gider, net bakiye ve önceki dönemle kıyas (% artış/azalış).
    /// </summary>
    /// <param name="request">StartDate, EndDate, isteğe bağlı CurrencyId</param>
    /// <returns>PeriodSummaryReportDto</returns>
    [HttpGet("period-summary")]
    [ProducesResponseType(typeof(BaseResponse<PeriodSummaryReportDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPeriodSummary([FromQuery] GetPeriodSummaryReportQuery request)
    {
        var response = await _mediator.Send(request);
        return Response(response);
    }

    /// <summary>
    /// En çok neye para harcıyorum? Seçilen dönem için kategori bazlı gider dağılımı
    /// (toplam tutar, toplam harcama içindeki yüzdelik pay ve önceki dönem toplamı).
    /// </summary>
    /// <param name="request">StartDate, EndDate, isteğe bağlı CurrencyId</param>
    /// <returns>CategorySpendingReportDto</returns>
    [HttpGet("category-spending")]
    [ProducesResponseType(typeof(BaseResponse<CategorySpendingReportDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCategorySpending([FromQuery] GetCategorySpendingReportQuery request)
    {
        var response = await _mediator.Send(request);
        return Response(response);
    }

    /// <summary>
    /// Harcama fark analizi: seçilen dönemin giderlerini karşılaştırma dönemiyle etiket bazında kıyaslar
    /// ve şelale grafiğine hazır köprüyü döner. Devam eden dönem, karşılaştırmanın aynı gün sayısıyla kıyaslanır.
    /// </summary>
    /// <param name="request">CurrencyId (zorunlu), Period (YYYY-MM), PeriodStartDay (1-28), CompareTo, TopN (1-20)</param>
    /// <returns>SpendingChangeReportDto</returns>
    [HttpGet("spending-change")]
    [ProducesResponseType(typeof(BaseResponse<SpendingChangeReportDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSpendingChange([FromQuery] GetSpendingChangeReportQuery request)
    {
        var response = await _mediator.Send(request);
        return Response(response);
    }

    /// <summary>
    /// Giriş yapan kullanıcının bütçe ve rapor rakamlarını işlemlerinden yeniden hesaplar; farklı çıkan günleri düzeltir.
    /// Kullanıcı başına 24 saatte bir. Son 15 dakikada işlem değiştiyse reddedilir (iş kuralı hatası).
    /// </summary>
    [HttpPost("recalculate")]
    [ProducesResponseType(typeof(BaseResponse<RecalculateReportsResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Recalculate()
    {
        var response = await _mediator.Send(new RecalculateMyReportsCommand());

        return Response(response);
    }

    /// <summary>
    /// Aylık finansal sağlık skoru: son (ya da ?period=YYYY-MM ile istenen) ay, bileşenler, öneriler ve 12 aylık geçmiş.
    /// Durum HTTP koduyla değil Status alanıyla bildirilir (scored / insufficientData / notAvailable).
    /// </summary>
    [HttpGet("financial-health")]
    [ProducesResponseType(typeof(BaseResponse<FinancialHealthDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetFinancialHealth([FromQuery] GetFinancialHealthQuery request)
    {
        var response = await _mediator.Send(request);

        return Response(response);
    }

    /// <summary>Son finansal sağlık skorunu görüldü işaretler. İlk çağrı yazar, sonrakiler no-op.</summary>
    [HttpPost("financial-health/viewed")]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(BaseResponse<object>), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> MarkFinancialHealthViewed()
    {
        var response = await _mediator.Send(new MarkFinancialHealthViewedCommand());

        return Response(response);
    }
}
