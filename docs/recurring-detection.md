# Tekrarlayan İşlem Tespiti: Backend Geliştirme Dokümanı

| | |
|---|---|
| **Branch** | `feature/recurring-detection` (açılacak) |
| **Tarih** | 18.11.2026 |
| **Kapsam** | Elle girilen ve düzenli tekrar eden işlemleri tespit edip abonelik veya tekrarlayan işlem olarak eklemeyi önermek |
| **Durum** | Tasarım. Kod yazılmadı |
| **İlgili doküman** | Web entegrasyonu için [`recurring-detection-web-integration.md`](./recurring-detection-web-integration.md) |

---

## İçindekiler

1. [Özet](#1-özet)
2. [Ürün kararları](#2-ürün-kararları)
3. [Mevcut koddan çıkan kısıtlar](#3-mevcut-koddan-çıkan-kısıtlar)
4. [Mimari](#4-mimari)
5. [Veri modeli](#5-veri-modeli)
6. [Tespit algoritması](#6-tespit-algoritması)
7. [RecurringPatternDetectionJob](#7-recurringpatterndetectionjob)
8. [API](#8-api)
9. [Bildirim](#9-bildirim)
10. [Eklenecek ve değişecek dosyalar](#10-eklenecek-ve-değişecek-dosyalar)
11. [Tasarım kararları ve gerekçeleri](#11-tasarım-kararları-ve-gerekçeleri)
12. [Test planı](#12-test-planı)
13. [Yayına alma adımları](#13-yayına-alma-adımları)
14. [Bilinen sınırlamalar ve açık sorular](#14-bilinen-sınırlamalar-ve-açık-sorular)

---

## 1. Özet

Kullanıcı her ay elle "Netflix 199 ₺" giriyorsa sistem bunu fark edip şunu önerecek: *"Netflix'i her ay ödüyorsun. Abonelik olarak ekleyelim mi?"* Kabul edilirse mevcut abonelik veya tekrarlayan işlem kaydı oluşturulur ve kullanıcı bir daha elle girmek zorunda kalmaz.

- Günlük bir job son ~13 ayın **elle girilmiş** işlemlerini tarar, haftalık, aylık ve yıllık tekrar eden kalıpları bulur.
- Bulunan kalıplar `RecurringSuggestion` tablosuna **öneri** olarak yazılır; kullanıcı kabul eder ya da reddeder.
- Gider kalıpları **abonelik**, gelir kalıpları (maaş, kira geliri) **tekrarlayan işlem** olarak önerilir.
- Yüksek güvenli yeni bir öneri bulunduğunda haftada en fazla bir push bildirimi gider.

---

## 2. Ürün kararları

| Konu | Karar |
|---|---|
| Plan kısıtı | Yok, tüm planlarda açık |
| Tespit edilen sıklıklar | Haftalık, aylık, yıllık (her biri `Interval = 1`) |
| Gider kalıbı | `Subscription` olarak önerilir (hatırlatma + tek dokunuşla öde akışı; işlemi kendiliğinden oluşturmaz) |
| Gelir kalıbı | `RecurringTransaction` olarak önerilir (işlem otomatik oluşur) |
| Kabul | Tek endpoint; kullanıcı ad, tutar, sıklık, başlangıç ve etiketleri değiştirebilir |
| Reddetme | Kalıcı. Aynı kalıp (ad + para birimi + tip) bir daha önerilmez |
| Bildirim | Sadece yüksek güvenli **yeni** öneri için, kullanıcı başına 7 günde en fazla 1 |
| Geçmiş işlemler | Kabul edilen kalıbın geçmiş işlemlerine **dokunulmaz**; seri bir sonraki beklenen tarihten başlar |

---

## 3. Mevcut koddan çıkan kısıtlar

Tasarım bu dört gerçeğe göre şekillendi:

1. **Otomatik üretilen işlemler ayırt edilemiyor.** `RecurringTransactionJob`, `MarkSubscriptionAsPaid` ve `ContributeToGoal` yeni işlemi rastgele bir `ExternalId` (GUID) ile yazıyor; işlemin kaynağına dair bir alan yok. Bunlar ayıklanmazsa sistem, zaten tekrarlayan işlem olarak tanımlı "Kira"yı kullanıcıya tekrar önerir. Çözüm: `TransactionV2.Source` alanı ([5.2](#52-transactionv2source-yeni-kolon)) ve mevcut veri için isim eşleşmesiyle dışlama ([6.2](#62-dışlamalar)).

2. **`RecurringTransactionJob` geçmiş tarihleri telafi ediyor.** `NextOccurrence` bugünden önceyse job, aradaki tüm dönemler için işlem üretiyor (`d62d19b`). Öneri kabul edilirken başlangıç tarihi olarak ilk tespit edilen tarih verilirse, kullanıcının elle girdiği aylar için **ikinci kez** işlem oluşur. Bu yüzden başlangıç her zaman bir sonraki beklenen tarih olur ve geçmiş tarih API'de reddedilir.

3. **`Interval` null ise seri ilerlemiyor.** `RecurringTransactionIntervalsService.CalculateInterval`, `Monthly` için `AddMonths(interval ?? 0)` yapıyor; job bu durumu "non-advancing" diye atlıyor. Öneriden oluşan kayıtlarda `Interval` her zaman `1` gönderilir.

4. **Create handler'ları id döndürmüyor.** `CreateSubscriptionCommandHandler` ve `CreateRecurringTransactionCommandHandler` `data: {}` dönüyor. Kabul akışının oluşan kaydı öneriye bağlayabilmesi için ikisi de `CreateBudget` gibi `{ id }` dönecek şekilde değiştirilir. Mevcut istemciler `data`'yı okumadığı için geriye uyumlu.

---

## 4. Mimari

```mermaid
flowchart TD
    J[RecurringPatternDetectionJob<br/><i>günlük</i>] --> D[RecurringPatternDetector<br/><i>saf: gruplama, aralık, tutar, güven</i>]
    J --> T[(TransactionsV2<br/>Source = Manual)]
    J --> X[(Subscriptions /<br/>RecurringTransactions)]
    J --> S[(RecurringSuggestions)]
    J --> ES[(EngagementSignals)]
    ES --> DJ[EngagementSignalDispatchJob] --> FCM[FCM Push]

    C[RecurringSuggestionsController<br/>/api/recurringsuggestions] --> H[Get / Accept / Dismiss handler'ları]
    H --> S
    H -- kabul --> M[CreateSubscriptionCommand /<br/>CreateRecurringTransactionCommand<br/><i>MediatR, mevcut</i>]
```

Kabul akışı yeni kayıt oluşturma mantığını kopyalamaz; mevcut create komutlarını MediatR üzerinden çağırır. Böylece etiket doğrulaması, `NextOccurrence` hesabı ve gelecekte eklenecek kurallar tek yerde kalır.

---

## 5. Veri modeli

### 5.1 `RecurringSuggestion` (yeni)

`Domain/Entities/RecurringSuggestion.cs`, tablo adı `RecurringSuggestions`

| Alan | Tip | Açıklama |
|---|---|---|
| `Id` | int | PK |
| `UserId` | int | |
| `NormalizedName` | string(128) | Gruplama anahtarı ([6.1](#61-gruplama-ve-isim-normalizasyonu)) |
| `DisplayName` | string(256) | Kalıptaki **en son** işlemin orijinal adı ("Netflix") |
| `CurrencyId` | int | FK |
| `TransactionType` | `TransactionTypes` | Gelir / gider |
| `Frequency` | `RecurringTransactionIntervals` | `Weekly`, `Monthly` veya `Yearly` |
| `AverageAmount` | decimal(18,2) | |
| `LastAmount` | decimal(18,2) | Son işlemin tutarı; öneride varsayılan tutar |
| `IsAmountStable` | bool | Tutar sabit mi (değişim katsayısı ≤ 0,15) |
| `OccurrenceCount` | int | |
| `FirstDate`, `LastDate` | date | Kalıbın ilk ve son işlem tarihi |
| `NextExpectedDate` | date | Bir sonraki beklenen tarih, her zaman bugünden sonra |
| `LabelIdsJson` | string | Kalıptaki işlemlerde en sık görülen etiket kümesi |
| `TransactionIdsJson` | string | Kanıt olarak son en fazla 12 işlemin id'si |
| `SuggestedKind` | `RecurringSuggestionKind` | `Subscription = 1`, `RecurringTransaction = 2` |
| `Confidence` | `SuggestionConfidence` | Bütçe önerisindeki enum yeniden kullanılır; sadece `Medium = 2` ve `High = 3` yazılır |
| `Status` | `RecurringSuggestionStatus` | `Pending = 1`, `Accepted = 2`, `Dismissed = 3`, `Expired = 4` |
| `DecidedAt` | datetime? | Kabul/ret zamanı |
| `CreatedSubscriptionId` | int? | Kabulde oluşan abonelik |
| `CreatedRecurringTransactionId` | int? | Kabulde oluşan tekrarlayan işlem |
| `LastDetectedAt` | datetime | Job'un kalıbı en son gördüğü an |
| `CreateTime`, `IsDeleted`, … | — | `BaseEntity` |

**Index'ler:**

- Unique `(UserId, NormalizedName, CurrencyId, TransactionType)`: aynı kalıp için tek kayıt; reddedilen kalıbın tekrar önerilmemesini garanti eder.
- `(UserId, Status)`: liste sorgusu.

### 5.2 `TransactionV2.Source` (yeni kolon)

```csharp
public enum TransactionSource
{
    Manual = 0,
    RecurringTransaction = 1,
    Subscription = 2,
    Goal = 3
}
```

- Migration varsayılanı `0` (`Manual`). Mevcut satırların gerçek kaynağı bilinmediği için geçmiş veri isim eşleşmesiyle ayıklanır ([6.2](#62-dışlamalar)).
- Değer şu yerlerde set edilir: `RecurringTransactionJob` → `RecurringTransaction`, `MarkSubscriptionAsPaidCommandHandler` → `Subscription`, `ContributeToGoalCommandHandler` → `Goal`. `CreateTransactionCommandHandler` varsayılanı kullanır.
- `TransactionDto`'ya eklenmez; istemciye şimdilik gerek yok.

### 5.3 Enum'lar

```csharp
// EngagementSignalType (eklenen değer)
RecurringPatternDetected = 10   // 9, Wrapped tasarımında YearInReviewReady için ayrıldı

// RecurringSuggestionKind (yeni)
Subscription = 1,
RecurringTransaction = 2

// RecurringSuggestionStatus (yeni)
Pending = 1,
Accepted = 2,
Dismissed = 3,
Expired = 4
```

### 5.4 Migration

`AddRecurringSuggestions`:

- `RecurringSuggestions` tablosu ve index'leri.
- `TransactionsV2.Source` kolonu (`int`, not null, default `0`).
- Mevcut veriye dokunulmaz.

---

## 6. Tespit algoritması

Algoritma veritabanından bağımsız saf bir sınıftadır: `Application/Shared/RecurringPatternDetector.cs`. Girdi bir kullanıcının işlem listesi, çıktı aday kalıplar.

### 6.1 Gruplama ve isim normalizasyonu

İşlemler `(NormalizedName, CurrencyId, TransactionType)` ile gruplanır. Normalizasyon (`tr-TR` kültürü):

1. Küçük harfe çevir, baştaki/sondaki boşlukları at.
2. Rakamları ve noktalama işaretlerini sil ("Netflix 11/2026" → "netflix").
3. Türkçe ve İngilizce ay adlarını sil ("Kira Kasım" → "kira").
4. Birden fazla boşluğu teke indir.
5. Sonuç 2 karakterden kısaysa işlem gruplanmaz.

Etiket gruplama anahtarına girmez: kullanıcı aynı ödemeyi farklı aylarda farklı etiketle girmiş olabilir. Öneride en sık görülen etiket kümesi kullanılır.

### 6.2 Dışlamalar

Bir işlem aday havuzuna şu durumlarda **girmez**:

| Kural | Neden |
|---|---|
| `Source != Manual` | Zaten bir seri tarafından üretilmiş |
| `GoalId != null` | Hedef katkısı; kendi akışı var |
| `TransactionType = Saving` | Birikim işlemi; gelir/gider değil |
| `IsDeleted` | Silinmiş |

Bir grup şu durumlarda **önerilmez**:

| Kural | Neden |
|---|---|
| `NormalizedName`, kullanıcının aktif bir `Subscription.Name`'iyle eşleşiyor | Abonelik zaten var (geçmiş veri `Source` olmadan da yakalanır) |
| `NormalizedName`, kullanıcının bitmemiş bir `RecurringTransaction`'ının `Name`'iyle veya `StateData` içindeki işlemin adıyla eşleşiyor | Seri zaten var |
| Aynı anahtarla `Accepted` veya `Dismissed` öneri var | Kullanıcı karar verdi |

### 6.3 Sıklık tespiti

Grup tarih sırasına dizilir, ardışık işlemler arasındaki gün farkları hesaplanır. Aynı gün içindeki birden fazla işlem tek olay sayılır (tutarları toplanır).

| Sıklık | Kabul bandı (gün) | Medyan bandı (gün) | En az olay | Aktiflik sınırı (son işlemden bu yana) |
|---|---|---|---|---|
| `Weekly` | 5 – 9 | 6 – 8 | 4 | 11 gün |
| `Monthly` | 25 – 35 | 27 – 33 | 3 | 45 gün |
| `Yearly` | 350 – 380 | 355 – 375 | 2 | 400 gün |

Bir grup bir sıklığa şu koşulların **hepsi** sağlanırsa atanır:

- Aralıkların medyanı medyan bandında.
- Aralıkların en az %80'i kabul bandında (**düzenlilik oranı**).
- Olay sayısı en az eşiği karşılıyor.
- Son işlem aktiflik sınırı içinde (bitmiş seriler önerilmez).

Birden fazla sıklık uyarsa en kısa olan seçilir. Hiçbiri uymazsa grup atlanır.

### 6.4 Tutar ve güven

- `AverageAmount`, `LastAmount`; `IsAmountStable = cv <= 0,15` (`cv` = standart sapma / ortalama).
- **Güven:**

| Değer | Koşul |
|---|---|
| `High = 3` | Olay sayısı ≥ eşik + 2, düzenlilik oranı = 1,0 ve `IsAmountStable` |
| `Medium = 2` | Eşikleri karşılıyor ama High değil |
| `Low` | Yazılmaz |

- **Tür:** `Expense` → `Subscription`, `Income` → `RecurringTransaction`.
- **`NextExpectedDate`:** `CalculateInterval(LastDate, Frequency, 1)`; sonuç bugün veya öncesiyse bugünü geçene kadar ilerletilir.

### 6.5 Örnek

"Netflix" giderleri: 3 Haz, 3 Tem, 4 Ağu, 3 Eyl, 3 Eki, 3 Kas; hepsi 199 ₺.

| Adım | Sonuç |
|---|---|
| Aralıklar | 30, 32, 30, 30, 31 → medyan 30 |
| Sıklık | `Monthly` (5/5 aralık bantta, düzenlilik 1,0) |
| Olay | 6 ≥ 3 + 2 |
| Tutar | cv = 0 → sabit |
| Güven | **High** |
| Tür | Gider → `Subscription` |
| Sonraki tarih | 3 Ara 2026 |

---

## 7. RecurringPatternDetectionJob

`Infrastructure/Jobs/RecurringPatternDetectionJob.cs`, mevcut job'lar gibi `BackgroundService` ve `Task.Delay(24 saat)` döngüsü. Belirli bir saatte çalışması gerekmez.

**Hangi kullanıcılar taranır:**

- Normal turda: son 2 günde `Source = Manual` işlem oluşturmuş kullanıcılar (her gün tüm kullanıcıları taramamak için).
- İlk kurulumda bir kez tüm aktif kullanıcılar: `IParameterManager` üzerinden `RecurringPatternDetectionJob.FullScan = true` parametresi; tur bitince job parametreyi `false`'a çeker. Mevcut `Recalculate*` job'larının parametre kalıbıyla aynı.
- Ayrıca `Pending` önerisi olan kullanıcılar (öneri süresi dolmuş mu kontrolü için).

**Kullanıcı başına akış:**

1. Son **400 gün**ün işlemleri tek sorguda çekilir (yıllık kalıp için 2 olay gerekiyor).
2. Aktif abonelik ve tekrarlayan işlem adları ile mevcut öneri anahtarları çekilir.
3. `RecurringPatternDetector` çalışır.
4. Her aday için:
   - Kayıt yoksa `Pending` olarak eklenir. `High` ise bildirim adayı olur.
   - `Pending` kayıt varsa alanları güncellenir (`LastDetectedAt`, tutarlar, `NextExpectedDate`).
   - `Accepted` / `Dismissed` ise dokunulmaz.
5. Bu turda tespit edilmeyen `Pending` kayıtlar `Expired` yapılır (seri bitmiş).
6. Kullanıcı başına ayrı `SaveChanges`; bir kullanıcının hatası loglanır, diğerleri etkilenmez.

Job, `Api` host'unun `Jobs` listesine eklenir.

---

## 8. API

Base route: `/api/recurringsuggestions` (mevcut `/api/recurringtransactions` adlandırmasıyla uyumlu). Tüm endpoint'ler kimlik doğrulaması ister ve yalnızca giriş yapan kullanıcının önerileriyle çalışır.

| Method | Route | Açıklama |
|---|---|---|
| `GET` | `/` | `Pending` öneriler |
| `POST` | `/{suggestionId}/accept` | Kabul et, abonelik veya tekrarlayan işlem oluştur |
| `POST` | `/{suggestionId}/dismiss` | Reddet |

### 8.1 Liste

Sıralama: `Confidence` azalan, sonra `AverageAmount` azalan. Sayfalama yok (kullanıcı başına öneri sayısı küçük).

```json
[
  {
    "id": 41,
    "displayName": "Netflix",
    "kind": 1,
    "transactionType": 1,
    "frequency": 2,
    "currency": { "id": 1, "code": "TRY", "symbol": "₺", "...": "..." },
    "averageAmount": 199,
    "lastAmount": 199,
    "isAmountStable": true,
    "occurrenceCount": 6,
    "firstDate": "2026-06-03T00:00:00",
    "lastDate": "2026-11-03T00:00:00",
    "nextExpectedDate": "2026-12-03T00:00:00",
    "confidence": 3,
    "labels": [ { "id": 21, "name": "Eğlence", "colorCode": "#9C27B0" } ],
    "recentTransactions": [
      { "id": 9812, "name": "Netflix", "amount": 199, "transactionDate": "2026-11-03T00:00:00" }
    ]
  }
]
```

- `recentTransactions`: kanıt olarak en yeni en fazla 6 işlem.
- `labels`: kullanıcının hâlâ var olan etiketleri; silinmiş etiket listeden düşer.
- Enum değerleri sayıdır. `frequency` mevcut `RecurringTransactionIntervals` değerleridir (`Weekly = 1`, `Monthly = 2`, `Yearly = 3`); `transactionType` mevcut `TransactionTypes` değeridir (`Income = 0`, `Expense = 1`).

### 8.2 Kabul

```http
POST /api/recurringsuggestions/41/accept
{
  "name": "Netflix",
  "amount": 199,
  "currencyId": 1,
  "frequency": 2,
  "startDate": "2026-12-03",
  "labels": [21]
}
```

| Alan | Zorunlu | Varsayılan | Kural |
|---|---|---|---|
| `name` | Hayır | `DisplayName` | Boş olamaz, en fazla 256 |
| `amount` | Hayır | `LastAmount` | `> 0`. Abonelikte `null` gönderilebilir (değişken tutarlı fatura) |
| `currencyId` | Hayır | öneri | Mevcut para birimi |
| `frequency` | Hayır | öneri | `Weekly`, `Monthly`, `Yearly` |
| `startDate` | Hayır | `NextExpectedDate` | **Bugünden sonra olmalı** ([3. madde 2](#3-mevcut-koddan-çıkan-kısıtlar)) |
| `labels` | Hayır | öneri etiketleri | Kullanıcının etiketi ya da sistem etiketi |

**Handler akışı:**

1. Öneriyi bul (`UserId` eşleşmeli) → yoksa `NotFoundException`.
2. `Status != Pending` ise `BusinessRuleException("Bu öneri için zaten karar verilmiş.")`.
3. `SuggestedKind`'a göre:
   - `Subscription` → `CreateSubscriptionCommand { Name, Amount, CurrencyId, StartDate, Frequency, Interval = 1, Labels }`
   - `RecurringTransaction` → `CreateRecurringTransactionCommand { Name, StartDate, Frequency, Interval = 1, Transaction = { Name, Amount, CurrencyId, TransactionType, TransactionDate = StartDate, Labels } }`
4. Dönen id `CreatedSubscriptionId` / `CreatedRecurringTransactionId` alanına, `Status = Accepted`, `DecidedAt = now`.
5. Adım 3 ve 4 tek DB transaction'ında; create komutu hata verirse öneri `Pending` kalır.

Yanıt:

```json
{ "suggestionId": 41, "subscriptionId": 57, "recurringTransactionId": null }
```

Tür değiştirme (gideri tekrarlayan işlem yapmak) ilk sürümde yok; istemci `kind` göndermez.

### 8.3 Reddetme

```http
POST /api/recurringsuggestions/41/dismiss
```

`Status = Dismissed`, `DecidedAt = now`. Zaten karar verilmişse `BusinessRuleException`. Yanıt `data: {}`.

### 8.4 Hatalar

Mevcut altyapı gereği `NotFoundException`, `AlreadyExistsException` ve `BusinessRuleException` **üçü de 404** döner (`ApiExceptionHandlingMiddleware`). İstemci bunları mesajdan ayırt eder; ayrıntı web dokümanında.

| Durum | Exception | HTTP |
|---|---|---|
| Validasyon (`startDate` geçmiş, `amount <= 0`) | FluentValidation | 400 |
| Öneri yok veya başkasına ait | `NotFoundException` | 404 |
| Öneri zaten kabul/ret edilmiş | `BusinessRuleException` | 404 |
| Para birimi / etiket yok | `NotFoundException` (create komutundan) | 404 |

---

## 9. Bildirim

- Job yeni bir `High` öneri eklediğinde, kullanıcı için son 7 günde `RecurringPatternDetected` sinyali yoksa bir sinyal yazılır. Aynı turda birden fazla yeni öneri varsa en yüksek tutarlı olan seçilir.
- Payload:

```csharp
public class RecurringPatternSignalPayload
{
    public int SuggestionId { get; set; }
    public string Name { get; set; }
    public decimal Amount { get; set; }
    public int CurrencyId { get; set; }
    public RecurringTransactionIntervals Frequency { get; set; }
    public int PendingCount { get; set; }   // bildirim anındaki toplam bekleyen öneri
}
```

- `EngagementSignalDispatchJob.BuildArgs`: `{0}` ad, `{1}` biçimlendirilmiş tutar, `{2}` lokalize sıklık ("her ay"). `BuildData`: `suggestionId`, böylece bildirime tıklayan kullanıcı doğrudan öneriye gider.
- Lokalizasyon (`scripts/localizations/notification-localizations.sql`, `ButceYonet.Notification`):

| Anahtar | TR |
|---|---|
| `EngagementSignal.RecurringPatternDetected` | **Bunu her ay mı ödüyorsun?** · {0} için {2} {1} ödeme görüyoruz. Abonelik olarak ekleyip hatırlatma alabilirsin. |

Sıklık kelimeleri (`her hafta`, `her ay`, `her yıl`) aynı gruba ayrı anahtarlar olarak eklenir. Script değişince Redis'teki lokalizasyon cache'i temizlenmeli.

---

## 10. Eklenecek ve değişecek dosyalar

| Dosya | Durum |
|---|---|
| `Domain/Entities/RecurringSuggestion.cs` | Yeni |
| `Domain/Enums/TransactionSource.cs`, `RecurringSuggestionKind.cs`, `RecurringSuggestionStatus.cs` | Yeni |
| `Domain/Enums/EngagementSignalType.cs` | `RecurringPatternDetected = 10` |
| `Domain/Entities/TransactionV2.cs` | `Source` alanı |
| `Domain/Entities/EngagementSignalPayloads.cs` | `RecurringPatternSignalPayload` |
| `Infrastructure/Data/EntityTypeConfiguration/RecurringSuggestionEntityTypeConfiguration.cs` | Yeni, index'ler |
| `Migrations/*_AddRecurringSuggestions.cs` | Yeni |
| `Application/Shared/RecurringPatternDetector.cs` | Yeni, saf |
| `Infrastructure/Jobs/RecurringPatternDetectionJob.cs` | Yeni |
| `Application/Features/RecurringSuggestions/GetRecurringSuggestions/*` | Yeni |
| `Application/Features/RecurringSuggestions/AcceptRecurringSuggestion/*` | Yeni (command, validator, handler) |
| `Application/Features/RecurringSuggestions/DismissRecurringSuggestion/*` | Yeni |
| `Application/Shared/Dtos/RecurringSuggestionDto.cs` | Yeni |
| `Api/Controllers/RecurringSuggestionsController.cs` | Yeni |
| `CreateSubscriptionCommandHandler.cs`, `CreateRecurringTransactionCommandHandler.cs` | `{ id }` döndürür |
| `RecurringTransactionJob.cs`, `MarkSubscriptionAsPaidCommandHandler.cs`, `ContributeToGoalCommandHandler.cs` | `Source` set eder |
| `EngagementSignalDispatchJob.cs` | Yeni case: `BuildArgs`, `BuildData` |
| `scripts/localizations/notification-localizations.sql` | Yeni anahtarlar |
| `Api/appsettings.json` | `Jobs` listesine `RecurringPatternDetectionJob` |

---

## 11. Tasarım kararları ve gerekçeleri

| Karar | Gerekçe | Alternatif ve neden seçilmedi |
|---|---|---|
| Öneriler tabloda saklanıyor | Reddedilen kalıp hatırlanmalı; liste her açılışta 400 günlük tarama yapmamalı | İstek anında hesaplamak: ret bilgisi yine bir tabloya gerekir, maliyet istemciye yansır |
| Gider → abonelik | Abonelik işlemi kendiliğinden oluşturmaz; yanlış tespit kullanıcının verisini bozmaz | Gider → tekrarlayan işlem: yanlış bir tespit her ay hayalet gider üretir |
| Gelir → tekrarlayan işlem | Maaş gibi gelirlerin otomatik girilmesi asıl kazanım | Abonelik: abonelik modeli sadece gider (`MarkSubscriptionAsPaid` gider yazıyor) |
| Başlangıç = sonraki beklenen tarih | `RecurringTransactionJob` geçmiş dönemleri telafi ediyor; geçmiş tarih mükerrer işlem üretir | İlk tespit tarihi: kullanıcının elle girdiği tüm aylar ikiye katlanır |
| `Source` kolonu + isim eşleşmesi | Kolon gelecek için kesin, isim eşleşmesi geçmiş veri için yeterli | Sadece isim eşleşmesi: kullanıcı seriyi yeniden adlandırınca kırılır |
| Etiket gruplama anahtarında değil | Aynı ödeme farklı etiketlerle girilebiliyor | Etiketle gruplamak: kalıplar bölünür, eşiğe ulaşamaz |
| Kabul mevcut create komutlarını çağırıyor | Etiket doğrulaması ve `NextOccurrence` hesabı tek yerde kalır | Kayıtları handler'da elle oluşturmak: iş kuralı kopyası |
| Reddetme kalıcı | Aynı öneriyi tekrar göstermek güveni düşürür | Belirli süre sonra yeniden önermek: ilk sürüm için gereksiz karmaşıklık |

---

## 12. Test planı

### 12.1 `RecurringPatternDetector` birim testleri

| Senaryo | Beklenen |
|---|---|
| 6 aylık, her ay 3'ünde 199 ₺ | Monthly, High, Subscription |
| Aylık ama tarihler 1–5 arası oynuyor (aralıklar 28–34) | Monthly, Medium |
| 3 olay, aralıklar 30 ve 60 (bir ay atlanmış) | Düzenlilik %50 → aday yok |
| Haftalık 5 olay, 7'şer gün | Weekly |
| 2 yıllık, 365 gün arayla | Yearly, Medium |
| Son işlem 50 gün önce (aylık) | Aktif değil → aday yok |
| Tutarlar 450 / 520 / 610 (fatura) | Monthly, `IsAmountStable = false`, Medium |
| Gelir, her ay 1'inde | `RecurringTransaction` |
| "Kira Ekim", "Kira Kasım", "kira  aralık" | Tek grup: "kira" |
| Aynı gün iki "Market" işlemi | Tek olay, tutarlar toplanır |
| İsim 1 karakter ("x") | Gruplanmaz |

### 12.2 Job ve handler testleri

- `Source = RecurringTransaction` işlemler aday olmuyor.
- `Source` alanı gelmeden önce oluşmuş "Kira" serisi, aktif `RecurringTransaction` adıyla eşleştiği için önerilmiyor.
- Reddedilen kalıp sonraki turda yeniden `Pending` olmuyor.
- Tespit edilmeyen `Pending` kalıp `Expired` oluyor.
- 7 gün içinde ikinci `High` öneri bildirim üretmiyor.
- Kabul: abonelik oluşuyor, `CreatedSubscriptionId` doluyor, `Status = Accepted`.
- Kabul: `startDate` bugün veya geçmişse 400, öneri `Pending` kalıyor.
- Kabul: create komutu etiket bulamazsa (404) öneri `Pending` kalıyor.
- Kabul edilen gelir serisi için `RecurringTransactionJob` geçmiş dönemlerde işlem **üretmiyor**.
- Başka kullanıcının önerisi 404.

---

## 13. Yayına alma adımları

1. Migration uygulanır (`Source` varsayılanı 0 olduğu için kesinti yok).
2. Lokalizasyon script'i çalıştırılır, Redis'teki `ButceYonet.Notification` anahtarları temizlenir.
3. `RecurringPatternDetectionJob.FullScan = true` parametresi eklenir ve **bildirim kapalıyken** ilk tarama yapılır (`RecurringPatternDetectionJob.NotificationsEnabled = false`). Böylece ilk gün tüm kullanıcılara aynı anda push gitmez.
4. Öneri dağılımına bakılır (kullanıcı başına öneri sayısı, güven dağılımı). Gerekirse eşikler ayarlanır.
5. `NotificationsEnabled = true` yapılır.

---

## 14. Bilinen sınırlamalar ve açık sorular

**Sınırlamalar:**

| Sınırlama | Etki |
|---|---|
| İki haftalık, üç aylık gibi sıklıklar yok | Bu kalıplar önerilmez |
| Ayın son günü / ilk iş günü kalıpları `Monthly` olarak önerilir | Kullanıcı kabul ekranında sıklığı değiştirebilir |
| Farklı isimle girilen aynı ödeme ("Netflix", "Netflx") ayrı gruptur | Eşiğe ulaşamayabilir |
| Kabulde geçmiş işlemler seriyle ilişkilendirilmez | Seri ekranında geçmiş görünmez |

**Açık sorular:**

- [ ] Reddetme kalıcı mı kalsın, yoksa tutar belirgin değişirse (ör. %30) yeniden önerilsin mi?
- [ ] İki haftalık sıklık (maaşı iki haftada bir yatanlar) ilk sürüme girsin mi?
- [ ] Abonelik dışında kalan değişken giderler (elektrik faturası) için ayrı bir "fatura" türü gerekir mi?
- [ ] `EngagementSignalType` değeri: Wrapped henüz geliştirilmediği için 9 boş. Hangi özellik önce yayına çıkarsa 9'u o mu alsın?
