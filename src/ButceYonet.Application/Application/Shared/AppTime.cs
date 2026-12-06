namespace ButceYonet.Application.Application.Shared;

/// <summary>
/// Uygulamanın takvim saati. İşlem, abonelik, tekrarlayan işlem, hedef ve rapor tarihleri
/// Türkiye yerel saatiyle (Europe/Istanbul, "duvar saati") ve DateTimeKind.Unspecified olarak saklanır.
///
/// - İstemciden UTC ("...Z") ya da offset'li gelen tarihler <see cref="ToLocal"/> ile bu saate çevrilir
///   (bkz. API'deki DateTime JSON converter ve model binder).
/// - Offset'siz gelen tarihler (ör. mobil uygulamanın toIso8601String çıktısı) zaten yerel saattir, olduğu gibi kalır.
/// - Sunucuda "bugün" / "şimdi" gereken yerlerde DateTime.Now / UtcNow yerine <see cref="Now"/> ve <see cref="Today"/> kullanılır;
///   böylece sonuç sunucunun saat diliminden bağımsızdır.
///
/// Sistem zaman damgaları (CreateTime, EngagementSignal.OccurredAt/SentAt vb.) bu kapsamda değildir, UTC kalır.
/// </summary>
public static class AppTime
{
    public static readonly TimeZoneInfo Zone = ResolveZone();

    /// <summary>Şu anki yerel duvar saati (Kind = Unspecified).</summary>
    public static DateTime Now => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Zone), DateTimeKind.Unspecified);

    /// <summary>Bugünün yerel tarihi (00:00, Kind = Unspecified).</summary>
    public static DateTime Today => Now.Date;

    /// <summary>
    /// UTC veya sunucu-yerel (Kind = Utc / Local) bir anı uygulama duvar saatine çevirir.
    /// Kind = Unspecified değerler zaten duvar saati kabul edilir ve değiştirilmez.
    /// </summary>
    public static DateTime ToLocal(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(value, Zone), DateTimeKind.Unspecified),
            DateTimeKind.Local => DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(value, Zone), DateTimeKind.Unspecified),
            _ => value
        };
    }

    public static DateTime? ToLocal(DateTime? value) => value.HasValue ? ToLocal(value.Value) : null;

    private static TimeZoneInfo ResolveZone()
    {
        foreach (var id in new[] { "Europe/Istanbul", "Turkey Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        // Türkiye 2016'dan beri sabit UTC+3 (yaz saati yok).
        return TimeZoneInfo.CreateCustomTimeZone("Europe/Istanbul", TimeSpan.FromHours(3), "Europe/Istanbul", "Europe/Istanbul");
    }
}
