# Bütçe Yönet Wrapped: Backend Tasarım Dokümanı

| | |
|---|---|
| **Branch** | `feature/wrapped` (açılacak) |
| **Tarih** | 16.11.2026 |
| **Kapsam** | 2026 yıllık özeti: snapshot üretimi, kart hesaplama, API, paylaşım linki, push + mail bildirimi |
| **Durum** | Uygulandı (backend + web). Mobil entegrasyon bekliyor. Uygulama farkları için [8. bölüm](#8-uygulama-notları) |
| **İlgili doküman** | İstemci entegrasyonu için [`wrapped-frontend-integration.md`](./wrapped-frontend-integration.md) |

---

## İçindekiler

1. [Genel bakış](#1-genel-bakış)
2. [Veri modeli](#2-veri-modeli)
3. [Kart hesaplama](#3-kart-hesaplama)
4. [WrappedGenerationJob](#4-wrappedgenerationjob)
5. [API sözleşmesi](#5-api-sözleşmesi)
6. [Lokalizasyon, konfigürasyon ve izleme](#6-lokalizasyon-konfigürasyon-ve-izleme)
7. [Takvim, açık sorular ve riskler](#7-takvim-açık-sorular-ve-riskler)
8. [Uygulama notları](#8-uygulama-notları)

---

## 1. Genel bakış

Wrapped, her kullanıcı için yıllık özeti 1 Ocak 2027 03:00'te (TR) bir kez üretip `YearInReview` tablosunda dondurur; API sadece bu snapshot'ı okur. Bildirimler mevcut `EngagementSignal` → `EngagementSignalDispatchJob` hattından, 11:00'den itibaren dalgalar halinde gider.

Kapsam: 2026 yılı için tek seferlik üretim, kart bazlı JSON payload, paylaşım linki ve push + mail bildirimi. Kur dönüşümü, sunucu tarafı görsel üretimi ve LLM tabanlı içerik kapsam dışıdır.

Neden snapshot:

- Bir yıllık veriyi tarayan sorgu, herkes aynı gün açtığında DB'ye yük bindirmez.
- Paylaşılan özet sonradan değişmez; kullanıcı Ocak'ta geçmiş bir işlemi silse bile aynı kalır.
- Bildirim için yeni altyapı gerekmez; `EngagementSignalType`'a bir değer eklemek yeterli.

```
 ┌──────────────────┐     ┌──────────────────┐     ┌──────────────────┐     ┌──────────────────┐
 │   Wrapped job    │────▶│   YearInReview   │────▶│   Wrapped API    │────▶│  Mobil uygulama  │
 │   1 Ocak 03:00   │     │    (snapshot)    │     │GET /wrapped/2026 │     │  kartları çizer  │
 └────────┬─────────┘     └──────────────────┘     └──────────────────┘     └────────┬─────────┘
          │  1.500 / saat                                                            │  deep link
          │                                                                          ▲
          │               ┌──────────────────┐     ┌──────────────────┐     ┌────────┴─────────┐
          └──────────────▶│ EngagementSignal │────▶│   Dispatch job   │────▶│   Push + mail    │
                          │YearInReviewReady │     │200 sinyal / 5 dk │     │   11:00–21:00    │
                          └──────────────────┘     └──────────────────┘     └──────────────────┘
```

Üst sıra okuma yolu, alt sıra bildirim yolu; ikisi de aynı snapshot'a dayanır ve işlem tablolarına sadece job dokunur.

---

## 2. Veri modeli

Tek yeni tablo `YearInReview`; `(UserId, Year)` üzerinde unique index idempotency'nin temelidir.

```csharp
public class YearInReview : BaseEntity
{
    public int UserId { get; set; }
    public int Year { get; set; }
    public int CurrencyId { get; set; }        // özetin hesaplandığı ana para birimi
    public bool IsEligible { get; set; }       // eşik altıysa false, PayloadJson boş
    public string PayloadJson { get; set; }    // kart listesi
    public int Version { get; set; }           // hesaplama mantığı değişirse yeniden üretim için
    public DateTime GeneratedAt { get; set; }
    public DateTime? NotifiedAt { get; set; }  // bildirim sinyali üretildi mi
    public DateTime? ViewedAt { get; set; }    // açılma metriği
    public string ShareToken { get; set; }     // public paylaşım linki, null = paylaşılmadı
    public virtual Currency Currency { get; set; }
}
```

| Değişiklik | Detay |
| --- | --- |
| Migration | `YearInReviews` tablosu, unique index `(UserId, Year)`, unique index `ShareToken` (null hariç) |
| `EngagementSignalType` | `YearInReviewReady = 9` (mevcut son değer `BudgetExceeded = 8`) |
| `EngagementSignal` | Yeni FK gerekmez; yıl bilgisi `PayloadJson` içinde (`YearInReviewReadySignalPayload { Year, Persona }`) |
| Dispatch | `BuildArgs` içine yeni case, anahtar `EngagementSignal.YearInReviewReady` |

İşlem verisine dokunulmaz; yeni kolon eklenmez. Uygun olmayan kullanıcılar için de `IsEligible = false` satırı yazılır, böylece job onları her turda yeniden hesaplamaz.

---

## 3. Kart hesaplama

Her kart bağımsız bir calculator'dır; biri hata verirse sadece o kart düşer, özet yine üretilir (`EngagementSignalJob`'daki yaklaşım).

```csharp
public interface IWrappedCardCalculator
{
    WrappedCardType Type { get; }
    int Order { get; }
    // null dönerse kart gösterilmez (örn. hedefi olmayan kullanıcı)
    Task<WrappedCard?> CalculateAsync(WrappedContext ctx, CancellationToken ct);
}

public record WrappedContext(int UserId, int Year, int CurrencyId,
    DateTime RangeStart, DateTime RangeEnd, IReadOnlyList<int> NotebookIds);
```

| # | Kart (`type`) | Kaynak | Not |
| --- | --- | --- | --- |
| 1 | `Summary`: gelir, gider, net, birikim oranı | `CategorizedTransactionReportV2` + `NonCategorizedTransactionReport` | Aylık toplamlar hazır, ucuz |
| 2 | `TopLabel`: en çok harcanan etiket + payı | `CategorizedTransactionReportV2` | |
| 3 | `TopLabels`: ilk 5 etiket | aynı | |
| 4 | `PeakMonth` / `LowestMonth` | rapor tabloları, `Term` | Sadece aktif aylar arasında |
| 5 | `BiggestExpense` | `TransactionV2` (Expense, max `Amount`) | Kullanıcının verdiği isim |
| 6 | `FavoritePlace` | `TransactionV2.Name` gruplaması | trim + lower normalize, en az 3 tekrar |
| 7 | `SpendingHabit`: en çok harcanan haftanın günü | `TransactionDate` | Saat verisi güvenilir değilse sadece gün |
| 8 | `Consistency`: işlem sayısı, en uzun streak | `TransactionV2.CreateTime` | Streak hesabı `EngagementSignalJob`'dan ortak metoda çıkarılır |
| 9 | `Goals`: tamamlanan, toplam biriktirilen | `Goal`, `TransactionV2.GoalId` | Hedef yoksa null |
| 10 | `BudgetDiscipline`: limit içinde kalınan ay | `Budget` + `IBudgetSpendingCalculator` | Yeni özellik; verisi azsa null |
| 11 | `Subscriptions`: yıllık toplam maliyet | `Subscription` | `Frequency` + `Interval` ile yıllığa çevrilir |
| 12 | `Persona` | 1–11'in metrikleri | Paylaşımın ana kartı |

### 3.1 Persona kuralları

İlk eşleşen kazanır; payload'a sadece kod yazılır, metin istemcide lokalize edilir.

| Sıra | Koşul | Kod |
| --- | --- | --- |
| 1 | Birikim oranı ≥ %30 | `SAVER` |
| 2 | Tamamlanan hedef ≥ 2 | `GOAL_HUNTER` |
| 3 | En uzun streak ≥ 60 gün | `DISCIPLINED` |
| 4 | En büyük etiket Yeme-İçme ve payı > %25 | `FOODIE` |
| 5 | En büyük etiket Seyahat | `TRAVELER` |
| 6 | Bütçe içinde kalınan ay oranı ≥ %80 | `BUDGET_KEEPER` |
| 7 | Diğer | `BALANCED` |

Kural 4 ve 5, kullanıcı etiketlerinin `DefaultLabel` eşleşmesine dayanır; serbest isimli etiketlerde çalışmaz.

### 3.2 Uygunluk ve para birimi

- **Eşik:** yılda en az 30 işlem ve en az 3 aktif ay. Altındaysa `IsEligible = false`.
- **Ana para birimi:** kullanıcının yıl içinde en çok işlem yaptığı `CurrencyId`. Tüm kartlar sadece bu para biriminden hesaplanır; kur çevirisi yapılmaz. Diğer para birimlerindeki toplamlar `Summary.otherCurrencies` alanında bilgi olarak döner.

---

## 4. WrappedGenerationJob

Job saatte bir uyanır, sadece 1–31 Ocak penceresinde iş yapar ve iki fazı ayrı yürütür: veri üretimi 03:00'ten itibaren, bildirim dalgaları 11:00–21:00 arasında (TR saati).

Mevcut job'lar (`EngagementSignalJob`, `SubscriptionReminderJob`) `Task.Delay(24 saat)` ile döndüğü için deploy saatine bağlı çalışır. Wrapped belirli bir tarih ve saate ihtiyaç duyduğu için "zamanı geldi mi, eksik kayıt var mı?" kontrolü yapar.

```csharp
private async Task RunAsync(CancellationToken ct)
{
    var nowTr = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Istanbul);
    var year = _options.ForceYear ?? nowTr.Year - 1;

    if (_options.ForceYear is null)
    {
        var windowStart = new DateTime(nowTr.Year, 1, 1, 3, 0, 0);
        var windowEnd   = new DateTime(nowTr.Year, 2, 1);
        if (nowTr < windowStart || nowTr >= windowEnd)
            return;                                  // pencere dışı: hiçbir şey yapma
    }

    await GenerateMissingAsync(year, ct);             // Faz 1

    if (_options.ForceYear is null && nowTr.Hour is >= 11 and < 21)
        await ReleaseNotificationWaveAsync(year, ct); // Faz 2
}
```

### 4.1 Faz 1: veri üretimi

- `YearInReview` satırı olmayan kullanıcılar 500'erlik batch'lerle seçilir; her kullanıcı ayrı `SaveChanges` ile yazılır.
- Unique index sayesinde job çökerse veya yeniden deploy edilirse kaldığı yerden devam eder; aynı satır iki kez yazılamaz.
- Tek kullanıcının hatası loglanır ve atlanır; sonraki turda yeniden denenir.
- `Version` artırılırsa eski versiyondaki satırlar yeniden hesaplanır (`ShareToken` ve `ViewedAt` korunur).

### 4.2 Yıl sınırı ve saat dilimi

"2026" = TR saatine göre `[2026-01-01 00:00, 2027-01-01 00:00)`. Takvim tarihleri artık yerel saatle saklanıyor: API, istemciden UTC (`...Z`) ya da offset'li gelen tarihleri `AppTime` ile Türkiye saatine çeviriyor, offset'siz değerleri (mobilin `toIso8601String` çıktısı) olduğu gibi alıyor. Mevcut veri `ShiftCalendarDatesToLocalTime` migration'ı ile kaydırıldı. Bu yüzden sınırlar doğrudan kullanılır.

Yeni yıl gecesi girilen işlemler için snapshot dondurulur: 1–2 Ocak'ta geçmişe tarihli girilen Aralık işlemleri özete yansımaz.

### 4.3 Faz 2: bildirim dalgaları

`EngagementSignalDispatchJob` 5 dakikada bir 200 sinyal işler (saatte ~2.400) ve 48 saatten eski sinyalleri göndermeden kapatır. Tüm sinyaller tek seferde yazılırsa kuyruğun sonu bildirim alamaz ve streak/bütçe sinyalleri saatlerce gecikir.

- Her turda `IsEligible = true AND NotifiedAt IS NULL` olan en fazla 1.500 kullanıcı için `YearInReviewReady` sinyali yazılır, `NotifiedAt` set edilir.
- Saatte 1.500, dispatch kapasitesinin altında kalır ve diğer sinyallere ~900/saat yer bırakır.
- 21:00–11:00 arası sinyal yazılmaz (dispatch'te sessiz saat kontrolü yok).
- Günde ~15.000 kullanıcıya ulaşılır; daha fazlası ertesi günlere yayılır ya da `BatchSize` artırılır.

| Zaman (TR) | Ne olur |
| --- | --- |
| 1 Ocak 03:00 → | Snapshot'lar üretilir, eksik kalanlar sonraki saatlik turda tamamlanır |
| 1 Ocak 11:00–21:00 | Saatte en fazla 1.500 sinyal → push + mail |
| 2 Ocak 11:00 → | Kalan bildirimler |
| 1 Şubat sonrası | Job uyur, sonraki Ocak'a kadar iş yapmaz |

### 4.4 Test override

```json
"Wrapped": { "ForceYear": 2026, "UserIds": [1, 5] }
```

`ForceYear` doluysa pencere kontrolü atlanır, sadece `UserIds` için üretim yapılır ve bildirim fazı çalışmaz. Prod'da boş kalır. Job, mevcut kural gereği `Jobs` listesinde adı geçen tek host'ta kayıtlıdır (`ButceYonetModule.cs:82`).

---

## 5. API sözleşmesi

Dört endpoint var; ilk üçü mevcut JWT ile, paylaşım görüntüleme anonim. Snapshot durumu HTTP koduyla değil `status` alanıyla döner, böylece istemci tek bir yanıt şeklini işler.

| Metot | Yol | Auth | Açıklama |
| --- | --- | --- | --- |
| GET | `/api/wrapped/{year}` | JWT | Kullanıcının özeti |
| POST | `/api/wrapped/{year}/viewed` | JWT | `ViewedAt` işaretler (ilk çağrı yazar, sonrakiler no-op) |
| POST | `/api/wrapped/{year}/share` | JWT | `ShareToken` üretir veya mevcut olanı döner |
| GET | `/api/wrapped/shared/{token}` | Anonim | Kısıtlı payload |

### 5.1 GET /api/wrapped/{year}

| `status` | Durum | HTTP |
| --- | --- | --- |
| `ready` | Snapshot var, uygun | 200 |
| `notEligible` | Snapshot var, eşik altı | 200 |
| `notReady` | Henüz üretilmedi (örn. 1 Ocak 03:00 öncesi) | 200 |
| — | Geçersiz yıl (< 2026 veya > geçen yıl) | 400 |

```json
{
  "year": 2026,
  "status": "ready",
  "version": 1,
  "currency": { "id": 1, "code": "TRY", "symbol": "₺" },
  "persona": "SAVER",
  "generatedAt": "2027-01-01T00:12:44Z",
  "isShared": false,
  "cards": [
    { "type": "Summary", "data": { "income": 540000, "expense": 380000, "net": 160000, "savingsRate": 0.296, "otherCurrencies": [ { "code": "USD", "expense": 1200 } ] } },
    { "type": "TopLabel", "data": { "labelId": 12, "labelName": "Market", "amount": 121600, "share": 0.32 } },
    { "type": "TopLabels", "data": { "items": [ { "labelName": "Market", "amount": 121600, "share": 0.32 } ] } },
    { "type": "PeakMonth", "data": { "month": 8, "amount": 52000 } },
    { "type": "LowestMonth", "data": { "month": 2, "amount": 21000 } },
    { "type": "BiggestExpense", "data": { "name": "Laptop", "amount": 45000, "date": "2026-03-14" } },
    { "type": "FavoritePlace", "data": { "name": "migros", "count": 84, "amount": 38000 } },
    { "type": "SpendingHabit", "data": { "dayOfWeek": 6, "share": 0.24 } },
    { "type": "Consistency", "data": { "transactionCount": 712, "longestStreak": 41, "activeDays": 233 } },
    { "type": "Goals", "data": { "completed": 2, "total": 3, "saved": 60000 } },
    { "type": "BudgetDiscipline", "data": { "monthsWithin": 4, "monthsTracked": 5 } },
    { "type": "Subscriptions", "data": { "count": 6, "yearlyCost": 14200 } },
    { "type": "Persona", "data": { "code": "SAVER" } }
  ]
}
```

Kurallar:

- Tutarlar `decimal`, ana para biriminde, 2 hane. Oranlar 0–1 arası. `month` 1–12, `dayOfWeek` ISO (1 = Pazartesi, 7 = Pazar).
- `cards` backend'in belirlediği sırada gelir; null dönen kartlar listede yer almaz.
- Yeni kart tipi eklemek geriye uyumludur; istemci bilmediği `type`'ı atlar. Var olan bir kartın `data` alanı kaldırılmaz veya tipi değiştirilmez; gerekiyorsa `Version` artırılır.

### 5.2 Paylaşım ve gizlilik

`POST /share` yanıtı: `{ "token": "k7Qx…", "url": "{Wrapped:PublicBaseUrl}/wrapped/k7Qx…" }`. Token 22 karakterlik rastgele base64url değerdir; tahmin edilemez ve kullanıcı ID'si içermez.

`GET /shared/{token}` sadece şunları döner: `year`, `persona`, oranlar (`savingsRate`, `TopLabels[].share`), sayılar (`transactionCount`, `longestStreak`, `Goals.completed`). Tutarlar, işlem isimleri (`BiggestExpense.name`, `FavoritePlace.name`) ve kullanıcı bilgisi asla dönmez. Geçersiz token → 404. Endpoint IP başına rate limit alır.

---

## 6. Lokalizasyon, konfigürasyon ve izleme

Bildirim metinleri mevcut `scripts/localizations/notification-localizations.sql` script'ine TR ve EN olarak eklenir; kart metinleri istemcide kalır, backend sadece kod ve sayı döner.

| Grup | Anahtar | TR örneği |
| --- | --- | --- |
| `ButceYonet.Notification` | `EngagementSignal.YearInReviewReady.Title` | 2026 özetin hazır |
| `ButceYonet.Notification` | `EngagementSignal.YearInReviewReady.Body` | Paranın nereye gittiğini ve finansal kişiliğini gör. |
| `ButceYonet.Mail` | `EngagementSignal.YearInReviewReady.Subject` | {0} yılını Bütçe Yönet ile kapattın |
| `ButceYonet.Mail` | `EngagementSignal.YearInReviewReady.*` | Mail şablonu gövde metinleri |

Anahtar adları mevcut `BuildKey` kuralını izler (`EngagementSignal.{Type}`); tam son ekler diğer sinyallerdeki kalıpla aynı tutulmalı. Script değişince Redis'teki lokalizasyon cache'i temizlenmeli.

### 6.1 Konfigürasyon

```json
"Wrapped": {
  "ForceYear": null,
  "UserIds": [],
  "MinTransactions": 30,
  "MinActiveMonths": 3,
  "NotificationsPerHour": 1500,
  "PublicBaseUrl": ""
}
```

Job adı (`WrappedGenerationJob`) sadece Api host'unun `Jobs` listesine eklenir.

### 6.2 İzleme

- Her tur sonunda log: üretilen, uygun olmayan, hata alan kullanıcı sayısı ve süre.
- Kart bazlı hata sayısı (hangi calculator'ın patladığı).
- Ocak boyunca günlük: bildirim gönderilen, `ViewedAt` dolu, `ShareToken` dolu kullanıcı oranı.

---

## 7. Takvim, açık sorular ve riskler

### 7.1 Takvim

Backend 12 Aralık'ta iç teste hazır olmalı; 1 Ocak'a kadar iki haftalık tampon kalır.

1. **17–21 Kasım:** `YearInReview` entity + migration, calculator altyapısı, kart 1–4.
2. **24–28 Kasım:** Kart 5–11, persona kuralları, uygunluk eşiği.
3. **1–5 Aralık:** `WrappedGenerationJob`, endpoint'ler, `YearInReviewReady` sinyali, lokalizasyon.
4. **8–12 Aralık:** `ForceYear` ile gerçek veride iç test, mobil entegrasyon.
5. **15–31 Aralık:** Tampon, prod deploy, `Wrapped` konfigürasyonunun boş olduğunun kontrolü.

### 7.2 Açık sorular

- [x] ~~Mobil `TransactionDate`'i yerel saat mi UTC mi gönderiyor?~~ API iki biçimi de yerel saate normalize ediyor (bkz. 4.2).
- [ ] Aktif kullanıcı sayısı kaç? 15.000/gün üzerindeyse dispatch `BatchSize` artırılmalı.
- [ ] Uygunluk eşiği (30 işlem, 3 aktif ay) gerçek dağılıma göre uygun mu?
- [x] ~~Public paylaşım sayfası nerede?~~ Web uygulamasında, oturumsuz `/wrapped/{token}` rotası. `Wrapped:PublicBaseUrl` web uygulamasının kökü olmalı.
- [ ] Yeme-İçme ve Seyahat personaları için `DefaultLabel` eşleşmesi yeterli mi?

### 7.3 Riskler

| Risk | Etki | Önlem |
| --- | --- | --- |
| Üretim job'ı 1 Ocak'ta hata alır | Bildirimler gecikir | Saatlik döngü kendini toparlar; 31 Aralık'ta izleme alarmı kurulur |
| Dispatch kuyruğu dolar | Diğer sinyaller gecikir, bir kısmı 48 saatte düşer | Saatlik kota (`NotificationsPerHour`) |
| Paylaşım linkinden veri sızıntısı | Gizlilik ihlali | Public payload sadece oran ve sayı; tutar ve isim yok |
| Çoklu para birimli kullanıcıda yanıltıcı toplam | Yanlış özet | Ana para birimi + `otherCurrencies` notu |

---

## 8. Uygulama notları

Tasarımdan bilinçli sapmalar ve uygulamada netleşen kararlar:

| Konu | Karar |
| --- | --- |
| Branch | Kod `main` üzerinde geliştirildi |
| `YearInReview` | Tasarıma ek olarak `Persona` kolonu var (bildirim ve paylaşım için payload'ı parse etmemek adına). `CurrencyId` nullable: uygun olmayan kullanıcıda ana para birimi yok. Uygun olmayan satırda `PayloadJson = "[]"` |
| Migration | `20261206203359_AddYearInReview` |
| Kart hesaplama | Veriler kullanıcı başına tek seferde yüklenir (`WrappedGenerator`), calculator'lar bellek üzerinde çalışır. Calculator'lar assembly'den otomatik kaydedilir (`ButceYonetModule`) |
| `Summary`, `TopLabel(s)`, `PeakMonth`, `LowestMonth` | Rapor tablolarından; uygulamadaki raporlarla aynı kural (sadece etiketli işlemler). `TopLabels` en az 2 etiketle, `LowestMonth` en az 2 aktif ayla gösterilir. Oranlar 0–1'e sıkıştırılır |
| `Goals` | Hedeflerin tamamlanma tarihi tutulmadığı için: yıl içinde katkı yapılan ya da oluşturulan hedefler; "tamamlanan" = şu an hedef tutarına ulaşmış olan |
| `BudgetDiscipline` | Ana para birimindeki bütçeler; bir ay, o ay başlayan ve yıl içinde biten dönemi olan tüm bütçeler limit içindeyse "içinde". Bütçe dönem bitmeden oluşturulmuş olmalı |
| `Subscriptions` | `Amount ?? LastPaidAmount`; `XThOfTheMonth`'ta `Interval` ayın günüdür, çarpan değil (ayda bir) |
| `Consistency` | Seri ve aktif gün `CreateTime`'a göre (`EngagementSignalJob` ile aynı). Seri hesabı `StreakCalculator`'a taşındı |
| Persona 4–5 | Etiket adı `Wrapped:FoodLabelNames` / `Wrapped:TravelLabelNames` listeleriyle (TR kültürü, büyük/küçük harf duyarsız) eşleşir. Varsayılan: `Yeme-İçme`, `Yeme İçme` / `Seyahat` |
| Yıl doğrulaması | `2026 ≤ yıl ≤ geçen yıl`; `Wrapped:ForceYear` doluysa o yıl da geçerli (Aralık'ta iç test için) |
| `/share` | Sadece `ready` özet paylaşılabilir; aksi halde 404 |
| `/shared/{token}` | Yanıt: `{ year, persona, savingsRate, topLabelShares[], transactionCount, longestStreak, activeDays, goalsCompleted }`. Alanlar kart JSON'undan tek tek okunur; yeni kart alanı yanlışlıkla public olmaz. Rate limit: IP başına dakikada 30 (proxy arkasında ilk `X-Forwarded-For` değeri) |
| Bildirim | `NotifiedAt` ve sinyaller tek `SaveChanges` ile yazılır. Aynı saat içinde ikinci dalga yazılmaz. FCM data'ya `year` eklenir |
| Konfigürasyon | `appsettings.json` repoda olmadığı için `Wrapped` bölümü ve Api `Jobs` listesine `WrappedGenerationJob` deploy ortamında eklenmeli |

