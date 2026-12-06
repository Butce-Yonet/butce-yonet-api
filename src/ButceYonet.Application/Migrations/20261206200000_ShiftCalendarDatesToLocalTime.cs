using ButceYonet.Application.Infrastructure.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ButceYonet.Application.Migrations
{
    /// <summary>
    /// Takvim tarihleri artık Türkiye yerel saatiyle (UTC+3) saklanıyor (bkz. AppTime). Bu migration,
    /// web'in UTC olarak gönderdiği eski kayıtları yerel saate kaydırır:
    ///  1. İşlem, abonelik, tekrarlayan işlem ve hedef tarihleri +3 saat.
    ///  2. Kayma sonucu ay değiştiren işlemler (ör. 30 Kasım 22:00Z = 1 Aralık 01:00) doğru aylık deftere taşınır;
    ///     gerekirse defter oluşturulur.
    ///  3. Günlük rapor tabloları işlemlerden baştan hesaplanır (Term = yerel gün).
    /// Şema değişikliği yoktur; model snapshot'ı değişmez.
    /// </summary>
    [DbContext(typeof(ButceYonetDbContext))]
    [Migration("20261206200000_ShiftCalendarDatesToLocalTime")]
    public partial class ShiftCalendarDatesToLocalTime : Migration
    {
        private const int OffsetHours = 3;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            ShiftDates(migrationBuilder, OffsetHours);
            RealignNotebooks(migrationBuilder);
            RebuildReports(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Up'ta oluşturulan defterler silinmez (boş kalabilirler, zararsızdır).
            ShiftDates(migrationBuilder, -OffsetHours);
            RealignNotebooks(migrationBuilder);
            RebuildReports(migrationBuilder);
        }

        private static void ShiftDates(MigrationBuilder migrationBuilder, int hours)
        {
            migrationBuilder.Sql($@"
                UPDATE TransactionsV2
                SET TransactionDate = DATE_ADD(TransactionDate, INTERVAL {hours} HOUR);");

            migrationBuilder.Sql($@"
                UPDATE Subscriptions
                SET StartDate = DATE_ADD(StartDate, INTERVAL {hours} HOUR),
                    NextOccurrence = DATE_ADD(NextOccurrence, INTERVAL {hours} HOUR),
                    LastPaidDate = DATE_ADD(LastPaidDate, INTERVAL {hours} HOUR);");

            migrationBuilder.Sql($@"
                UPDATE RecurringTransactions
                SET StartDate = DATE_ADD(StartDate, INTERVAL {hours} HOUR),
                    EndDate = DATE_ADD(EndDate, INTERVAL {hours} HOUR),
                    NextOccurrence = DATE_ADD(NextOccurrence, INTERVAL {hours} HOUR);");

            migrationBuilder.Sql($@"
                UPDATE Goals
                SET Deadline = DATE_ADD(Deadline, INTERVAL {hours} HOUR);");
        }

        // İşlemin tarihi defterinin ayına düşmüyorsa, kullanıcının o aya ait defterine taşınır.
        // Defter adı NotebookPeriodResolver ile aynı formattadır ("MMMM yyyy", tr-TR).
        private static void RealignNotebooks(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
                INSERT INTO NotebookV2 (UserId, TermStart, TermEnd, Name, CreateTime, CreateUser, IsDeleted)
                SELECT m.UserId,
                       m.TermStart,
                       DATE_SUB(DATE_ADD(m.TermStart, INTERVAL 1 MONTH), INTERVAL 1 MICROSECOND),
                       CONCAT(ELT(MONTH(m.TermStart), 'Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran',
                                  'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'), ' ', YEAR(m.TermStart)),
                       UTC_TIMESTAMP(6),
                       'system',
                       0
                FROM (
                    SELECT DISTINCT n.UserId,
                           CAST(DATE_FORMAT(t.TransactionDate, '%Y-%m-01') AS DATETIME(6)) AS TermStart
                    FROM TransactionsV2 t
                    JOIN NotebookV2 n ON n.Id = t.NotebookV2Id
                    WHERE CAST(DATE_FORMAT(t.TransactionDate, '%Y-%m-01') AS DATETIME(6)) <> n.TermStart
                ) m
                WHERE NOT EXISTS (
                    SELECT 1 FROM NotebookV2 x WHERE x.UserId = m.UserId AND x.TermStart = m.TermStart
                );");

            migrationBuilder.Sql(@"
                UPDATE TransactionsV2 t
                JOIN NotebookV2 cur ON cur.Id = t.NotebookV2Id
                JOIN NotebookV2 target
                    ON target.UserId = cur.UserId
                   AND target.TermStart = CAST(DATE_FORMAT(t.TransactionDate, '%Y-%m-01') AS DATETIME(6))
                SET t.NotebookV2Id = target.Id
                WHERE target.Id <> cur.Id;");
        }

        // Consumer'larla aynı kural: sadece silinmemiş ve IsMatched işlemler; Term = işlemin günü (00:00).
        private static void RebuildReports(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DELETE FROM NonCategorizedTransactionReport;");
            migrationBuilder.Sql("DELETE FROM CategorizedTransactionReportV2;");

            migrationBuilder.Sql(@"
                INSERT INTO NonCategorizedTransactionReport
                    (NotebookV2Id, TransactionType, CurrencyId, Term, Amount, CreateTime, CreateUser, IsDeleted)
                SELECT t.NotebookV2Id, t.TransactionType, t.CurrencyId,
                       CAST(DATE(t.TransactionDate) AS DATETIME(6)),
                       SUM(t.Amount), UTC_TIMESTAMP(6), 'system', 0
                FROM TransactionsV2 t
                WHERE t.IsDeleted = 0 AND t.IsMatched = 1
                GROUP BY t.NotebookV2Id, t.TransactionType, t.CurrencyId, CAST(DATE(t.TransactionDate) AS DATETIME(6));");

            migrationBuilder.Sql(@"
                INSERT INTO CategorizedTransactionReportV2
                    (NotebookV2Id, UserLabelId, TransactionType, CurrencyId, Term, Amount, CreateTime, CreateUser, IsDeleted)
                SELECT t.NotebookV2Id, tl.UserLabelId, t.TransactionType, t.CurrencyId,
                       CAST(DATE(t.TransactionDate) AS DATETIME(6)),
                       SUM(t.Amount), UTC_TIMESTAMP(6), 'system', 0
                FROM TransactionsV2 t
                JOIN TransactionLabelsV2 tl ON tl.TransactionV2Id = t.Id AND tl.IsDeleted = 0
                WHERE t.IsDeleted = 0 AND t.IsMatched = 1
                GROUP BY t.NotebookV2Id, tl.UserLabelId, t.TransactionType, t.CurrencyId, CAST(DATE(t.TransactionDate) AS DATETIME(6));");
        }
    }
}
