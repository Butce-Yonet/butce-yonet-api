namespace ButceYonet.Application.Application.Shared.Dtos;

/// <summary>GET /api/reports/financial-health yanıtı. Bkz. docs/financial-health-score.md › 9.1.</summary>
public class FinancialHealthDto
{
    /// <summary>scored | insufficientData | notAvailable</summary>
    public string Status { get; set; } = FinancialHealthStatuses.NotAvailable;

    /// <summary>Değerlendirilen ayın ilk günü; notAvailable'da null.</summary>
    public DateTime? Period { get; set; }
    public CurrencyDto? Currency { get; set; }
    public int? Score { get; set; }
    public string? Band { get; set; }
    public int? PreviousScore { get; set; }
    public int? ScoreChange { get; set; }
    public FinancialHealthTopMoverDto? TopMover { get; set; }
    public List<FinancialHealthComponentDto> Components { get; set; } = new();
    public List<FinancialHealthActionDto> Actions { get; set; } = new();

    /// <summary>Eskiden yeniye, en fazla 12 ay; son eleman istenen ay.</summary>
    public List<FinancialHealthHistoryItemDto> History { get; set; } = new();
    public int? CalculationVersion { get; set; }

    /// <summary>UTC an.</summary>
    public DateTime? CalculatedAt { get; set; }
}

public static class FinancialHealthStatuses
{
    public const string Scored = "scored";
    public const string InsufficientData = "insufficientData";
    public const string NotAvailable = "notAvailable";
}

public class FinancialHealthComponentDto
{
    public string Code { get; set; } = "";
    public bool Available { get; set; }
    public decimal? RawValue { get; set; }
    public decimal? Score { get; set; }
    public int Weight { get; set; }
    public Dictionary<string, decimal>? Detail { get; set; }
}

public class FinancialHealthActionDto
{
    public string Code { get; set; } = "";
    public Dictionary<string, decimal> Params { get; set; } = new();
}

public class FinancialHealthHistoryItemDto
{
    public DateTime Period { get; set; }

    /// <summary>scored | insufficientData</summary>
    public string Status { get; set; } = "";
    public int? Score { get; set; }
}

public class FinancialHealthTopMoverDto
{
    public string Code { get; set; } = "";

    /// <summary>Puan değişimi (bileşen puanı, 1 ondalık). Pozitif iyileşme.</summary>
    public decimal Change { get; set; }
}
