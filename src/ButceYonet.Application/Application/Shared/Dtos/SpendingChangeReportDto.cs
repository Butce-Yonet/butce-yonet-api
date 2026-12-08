namespace ButceYonet.Application.Application.Shared.Dtos;

/// <summary>Harcama fark analizi. Bkz. docs/spending-change-analysis.md › 7.2.</summary>
public class SpendingChangeReportDto
{
    public CurrencyDto Currency { get; set; }
    /// <summary>previousPeriod, samePeriodLastYear, threeMonthAverage</summary>
    public string CompareTo { get; set; }
    public DateRangeDto Current { get; set; }
    /// <summary>threeMonthAverage'da en eski dönemin başı – en yeninin sonu.</summary>
    public DateRangeDto Comparison { get; set; }
    public bool IsPartial { get; set; }
    public int DaysCompared { get; set; }
    public decimal PreviousTotal { get; set; }
    public decimal CurrentTotal { get; set; }
    public decimal TotalDelta { get; set; }
    public decimal? TotalDeltaPercent { get; set; }
    /// <summary>|delta| azalan, en fazla topN.</summary>
    public List<SpendingChangeItemDto> Items { get; set; } = new();
    public SpendingChangeOtherLabelsDto? OtherLabels { get; set; }
    public decimal MultiLabelAdjustment { get; set; }
    public List<SpendingChangeDriverDto> Drivers { get; set; } = new();
    public AmountChangeDto Income { get; set; }
    public AmountChangeDto Net { get; set; }
    public int UnlabeledExpenseCount { get; set; }
}

public class DateRangeDto
{
    public DateTime StartDate { get; set; }
    /// <summary>Dahil.</summary>
    public DateTime EndDate { get; set; }
}

public class SpendingChangeLabelDto
{
    public int Id { get; set; }
    public string Name { get; set; }
    public string ColorCode { get; set; }
    public bool IsDeleted { get; set; }
}

public class SpendingChangeItemDto
{
    public SpendingChangeLabelDto Label { get; set; }
    public decimal PreviousAmount { get; set; }
    public decimal CurrentAmount { get; set; }
    public decimal Delta { get; set; }
    public decimal? DeltaPercent { get; set; }
    /// <summary>increased, decreased, new, gone, unchanged</summary>
    public string ChangeType { get; set; }
}

public class SpendingChangeOtherLabelsDto
{
    public int Count { get; set; }
    public decimal PreviousAmount { get; set; }
    public decimal CurrentAmount { get; set; }
    public decimal Delta { get; set; }
}

public class SpendingChangeDriverDto
{
    public int LabelId { get; set; }
    public List<SpendingChangeDriverTransactionDto> Transactions { get; set; } = new();
}

public class SpendingChangeDriverTransactionDto
{
    public int Id { get; set; }
    public string Name { get; set; }
    public decimal Amount { get; set; }
    public DateTime TransactionDate { get; set; }
}

public class AmountChangeDto
{
    public decimal PreviousAmount { get; set; }
    public decimal CurrentAmount { get; set; }
    public decimal Delta { get; set; }
}
