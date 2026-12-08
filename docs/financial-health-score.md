# Finansal Sağlık Skoru: Backend Geliştirme Dokümanı

| | |
|---|---|
| **Branch** | `main` |
| **Tarih** | 18.11.2026 |
| **Kapsam** | Her ay kullanıcı başına 0–100 arası finansal sağlık skoru, beş bileşen, aylık geçmiş, iyileştirme önerileri ve aylık bildirim |
| **Durum** | Uygulandı. Migration, parametre ve lokalizasyon script'leri henüz hiçbir ortamda uygulanmadı. Uygulamadaki farklar için [bölüm 16](#16-uygulama-notları) |
| **İlgili doküman** | Web entegrasyonu için [`financial-health-score-web-integration.md`](./financial-health-score-web-integration.md) |

---

## İçindekiler

1. [Özet](#1-özet)
2. [Ürün kararları](#2-ürün-kararları)
3. [Skor modeli](#3-skor-modeli)
4. [Mevcut veriden gelen kısıtlar](#4-mevcut-veriden-gelen-kısıtlar)
5. [Mimari](#5-mimari)
6. [Veri modeli](#6-veri-modeli)
7. [Hesaplama katmanı](#7-hesaplama-katmanı)
8. [FinancialHealthScoreJob](#8-financialhealthscorejob)
9. [API](#9-api)
10. [Bildirim](#10-bildirim)
11. [Eklenecek ve değişecek dosyalar](#11-eklenecek-ve-değişecek-dosyalar)
12. [Tasarım kararları ve gerekçeleri](#12-tasarım-kararları-ve-gerekçeleri)
13. [Test planı](#13-test-planı)
14. [Yayına alma adımları](#14-yayına-alma-adımları)
15. [Açık sorular](#15-açık-sorular)
16. [Uygulama notları](#16-uygulama-notları)

---

## 1. Özet

Kullanıcıya her ayın başında tek bir sayı gösterilecek: *"Ekim skorun 71 (Eylül'de 64). En çok bütçe uyumun iyileşti."*

- Skor beş bileşenden oluşur: **birikim oranı**, **bütçe uyumu**, **birikim yastığı**, **nakit akışı** ve **takip düzeni**.
- Her ayın 1'inde, biten ay için hesaplanır ve saklanır; böylece aylık geçmiş (trend) gösterilebilir.
- Verisi olmayan bileşen skoru düşürmez, hesaptan çıkarılır ve kullanıcıya "şunu yaparsan skorun daha doğru olur" denir.
- Her skorla birlikte en fazla 3 somut **iyileştirme önerisi** döner ("2 bütçen aşıldı", "12 işlemin etiketsiz").

---

## 2. Ürün kararları

| Konu | Karar |
|---|---|
| Plan kısıtı | Yok. Bileşen detayları ileride premium yapılabilir; ilk sürümde hepsi açık |
| Hesaplama sıklığı | Ayda bir, biten ay için. Ay içinde canlı skor yok |
| Para birimi | Tek para birimi: son 3 ayda en çok işlem yapılan. Kur çevirisi yok |
| Ölçek | 0–100 tam sayı |
| Bantlar | 0–39 `AT_RISK`, 40–59 `DEVELOPING`, 60–79 `GOOD`, 80–100 `EXCELLENT` |
| Uygunluk | Biten ayda en az 10 işlem ve en az 1 gider. Değilse skor üretilmez |
| Geçmiş | 12 aylık skor geçmişi döner |
| Bildirim | Her ay skor hazır olduğunda bir push, dalgalar halinde |

---

## 3. Skor modeli

Skor, kullanılabilir bileşenlerin **ağırlıklı ortalamasıdır**:

```
Skor = round( Σ (ağırlık_i × bileşen_i) / Σ ağırlık_i )     yalnızca kullanılabilir bileşenler üzerinden
```

En az 3 bileşen kullanılabilir değilse skor üretilmez (`status = insufficientData`).

| Bileşen | Kod | Ağırlık | Pencere | Formül (0–100) | Kullanılamaz durumu |
|---|---|---|---|---|---|
| Birikim oranı | `SAVINGS_RATE` | 30 | Son 3 ay | `r = (gelir − gider) / gelir`; `clamp(r / 0,20, 0, 1) × 100`. %20 ve üstü tam puan | 3 ayda gelir = 0 |
| Bütçe uyumu | `BUDGET_ADHERENCE` | 20 | Her bütçenin biten son dönemi | Bütçe başına: ≤ %100 → 1; ≤ %110 → 0,5; üstü → 0. Ortalama × 100 | Ana para biriminde bütçe yok |
| Birikim yastığı | `SAVINGS_CUSHION` | 20 | Ay sonu bakiye, son 3 ay gider | `ay = Σ hedef birikimleri / aylık ortalama gider`; `clamp(ay / 6, 0, 1) × 100`. 6 aylık yastık tam puan | 3 ayda gider = 0 |
| Nakit akışı | `CASH_FLOW` | 15 | Son 3 ay | Net (gelir − gider) pozitif olan ay sayısı / 3 × 100 | 3 ayın hiçbirinde gelir yok |
| Takip düzeni | `TRACKING` | 15 | Biten ay | `aktiflik = clamp(işlem girilen gün / 15, 0, 1)`; `etiketli = 1 − etiketsiz gider / tüm gider (adet)`; `aktiflik × etiketli × 100` | Her zaman kullanılabilir |

**Bileşen notları:**

- **Birikim oranı** gider/gelir dengesini ölçer; %20 eşiği yaygın kullanılan 50/30/20 kuralının birikim payıdır.
- **Bütçe uyumu**, bütçeyi "biraz" aşanı tamamen aşanla aynı tutmamak için %110'a kadar yarım puan verir.
- **Birikim yastığı**, acil durum fonu özelliği henüz olmadığı için tüm hedeflerin `CurrentAmount` toplamını vekil olarak kullanır. Hedefi olmayan kullanıcıda bileşen **0** olarak hesaba girer (veri eksik değil, yastık yok).
- **Takip düzeni** skorun kendi güvenilirliğini ölçer: düzenli ve etiketli girilmeyen veriyle hesaplanan skor yanıltıcıdır. Etiketsiz işlemler raporlara girmediği için ([bölüm 4](#4-mevcut-veriden-gelen-kısıtlar)) bu bileşen onları işlem tablosundan sayar.

**Örnek** (Ekim 2026):

| Bileşen | Ham değer | Puan | Ağırlık | Katkı |
|---|---|---|---|---|
| Birikim oranı | %14 | 70 | 30 | 2.100 |
| Bütçe uyumu | 4 bütçeden 3'ü uyumlu, 1'i %106 | 87,5 | 20 | 1.750 |
| Birikim yastığı | 2,1 ay | 35 | 20 | 700 |
| Nakit akışı | 3 aydan 3'ü pozitif | 100 | 15 | 1.500 |
| Takip düzeni | 18 aktif gün, %8 etiketsiz | 92 | 15 | 1.380 |
| **Toplam** | | | **100** | **7.430 / 100 = 74** → `GOOD` |

Bütçesi olmayan bir kullanıcıda aynı hesap 80 ağırlık üzerinden yapılır: `(2.100 + 700 + 1.500 + 1.380) / 80 = 71`.

---

## 4. Mevcut veriden gelen kısıtlar

| Kısıt | Etkisi | Ele alınışı |
|---|---|---|
| Etiketsiz işlemler (`IsMatched = false`) rapor tablolarına hiç girmiyor | Gelir/gider toplamları etiketsiz işlemleri içermiyor; etiketsiz gideri çok olan kullanıcının birikim oranı **olduğundan yüksek** çıkar | Takip düzeni bileşeni etiketsiz gider oranını cezalandırır; öneri listesine "X işlemin etiketsiz" eklenir. Rapor tanımı değişirse ([`report-consistency-check.md` › 15](./report-consistency-check.md#15-açık-sorular)) skor kendiliğinden düzelir |
| Rapor tablolarında sapma riski | Bütün bileşenler rapor toplamlarına dayanıyor | Skor job'ı, tutarlılık kontrolünden (04:00) **sonra** (06:00) çalışır |
| Gelir girmeyen kullanıcılar | Birikim oranı ve nakit akışı hesaplanamaz | Bileşenler "kullanılamaz" olur, ağırlıkları dağılır; öneri: "Gelirini girersen skorun daha doğru olur" |
| Acil durum fonu kavramı yok | Yastık için tüm hedefler sayılıyor | Acil fon hesaplayıcı yapılırsa bileşen yalnızca o hedefe bakacak şekilde daraltılabilir |
| Hedef bakiyesi geçmişi tutulmuyor | Geçmiş ayların yastığı yeniden hesaplanamaz | Skor hesaplandığı anki `CurrentAmount` ile dondurulur; geçmiş skorlar yeniden hesaplanmaz |

---

## 5. Mimari

```mermaid
flowchart TD
    J[FinancialHealthScoreJob<br/><i>her ayın 1'i, 06:00 TR</i>] --> I[FinancialHealthInputLoader<br/><i>DB: kullanıcı başına girdiler</i>]
    I --> R[(NonCategorizedTransactionReport)]
    I --> B[(Budgets) +<br/>BudgetSpendingCalculator]
    I --> G[(Goals)]
    I --> T[(TransactionsV2)]
    J --> C[FinancialHealthCalculator<br/><i>saf: bileşenler, skor, bant</i>]
    J --> A[FinancialHealthActionBuilder<br/><i>saf: iyileştirme önerileri</i>]
    J --> S[(FinancialHealthScores)]
    J --> ES[(EngagementSignals)] --> DJ[EngagementSignalDispatchJob]

    API[ReportsController<br/>GET /api/reports/financial-health] --> H[GetFinancialHealthQueryHandler] --> S
```

Hesaplama ve öneri üretimi **saf** sınıflardadır; girdi yükleme ayrıdır. Böylece formüller ve eşikler birim testleriyle sabitlenir.

---

## 6. Veri modeli

### 6.1 `FinancialHealthScore` (yeni)

`Domain/Entities/FinancialHealthScore.cs`, tablo `FinancialHealthScores`

| Alan | Tip | Açıklama |
|---|---|---|
| `Id` | int | PK |
| `UserId` | int | |
| `Period` | date | Değerlendirilen ayın ilk günü (`2026-10-01`) |
| `CurrencyId` | int | Ana para birimi |
| `Status` | `FinancialHealthStatus` | `Scored = 1`, `InsufficientData = 2` |
| `Score` | int? | 0–100; `InsufficientData`'da null |
| `Band` | string(16) | `AT_RISK`, `DEVELOPING`, `GOOD`, `EXCELLENT` |
| `ComponentsJson` | string | Bileşen listesi (ham değer, puan, ağırlık, kullanılabilir mi) |
| `ActionsJson` | string | İyileştirme önerileri (kod + parametreler) |
| `CalculationVersion` | int | Formül değişirse; eski kayıtlar yeniden hesaplanmaz, sürümüyle gösterilir |
| `CalculatedAt` | datetime | |
| `NotifiedAt` | datetime? | Bildirim sinyali üretildi mi |
| `ViewedAt` | datetime? | Kullanıcı açtı mı (metrik) |

**Index:** Unique `(UserId, Period)`; job'ın idempotent olmasının temeli.

### 6.2 `ComponentsJson` şeması

```json
[
  { "code": "SAVINGS_RATE",     "available": true,  "rawValue": 0.14, "score": 70,   "weight": 30 },
  { "code": "BUDGET_ADHERENCE", "available": true,  "rawValue": 0.875, "score": 87.5, "weight": 20, "detail": { "budgetCount": 4, "withinCount": 3, "slightlyOverCount": 1, "overCount": 0 } },
  { "code": "SAVINGS_CUSHION",  "available": true,  "rawValue": 2.1,  "score": 35,   "weight": 20 },
  { "code": "CASH_FLOW",        "available": true,  "rawValue": 3,    "score": 100,  "weight": 15 },
  { "code": "TRACKING",         "available": true,  "rawValue": 0.92, "score": 92,   "weight": 15, "detail": { "activeDays": 18, "unlabeledExpenseCount": 4, "expenseCount": 50 } }
]
```

Kullanılamayan bileşende `available: false`, `rawValue` ve `score` `null` olur. `rawValue` birimi bileşene göre değişir: oran (0–1), ay sayısı veya pozitif ay adedi. İstemci tarafındaki gösterim kuralları web dokümanında.

### 6.3 `ActionsJson` şeması

```json
[
  { "code": "BUDGET_EXCEEDED",       "params": { "count": 1 } },
  { "code": "BUILD_CUSHION",         "params": { "targetAmount": 98000 } },
  { "code": "LABEL_TRANSACTIONS",    "params": { "count": 4 } }
]
```

### 6.4 Enum'lar

```csharp
// EngagementSignalType (eklenen değer)
FinancialHealthScoreReady = 11   // 9 Wrapped, 10 tekrarlayan işlem tespiti için ayrıldı

// FinancialHealthStatus (yeni)
Scored = 1,
InsufficientData = 2
```

### 6.5 Migration

`AddFinancialHealthScores`: tablo ve unique index. Mevcut tablolara dokunulmaz.

---

## 7. Hesaplama katmanı

### 7.1 Girdiler (`FinancialHealthInputLoader`)

`period` = biten ay (ör. Ekim 2026). Pencere = `period` ve önceki 2 ay (Ağustos–Ekim).

| Girdi | Kaynak |
|---|---|
| Ana para birimi | Pencerede en çok işlemi olan `CurrencyId` (`TransactionsV2`) |
| Aylık gelir, gider (3 ay) | `NonCategorizedTransactionReport`, ana para birimi, `Income` / `Expense`, aylara göre gruplanmış |
| Bütçe dönem sonuçları | Ana para birimindeki bütçeler; her biri için `BudgetPeriodCalculator.GetPeriod(startDay, period sonu)` ile **biten** dönem ve `IBudgetSpendingCalculator` ile harcama. Dönemi `period` sonundan sonra biten bütçe (ör. ayın 15'inde başlayan) için bir önceki tamamlanmış dönem kullanılır |
| Hedef birikimleri | `Goals`, ana para birimi, silinmemiş, `Σ CurrentAmount` (hesaplama anındaki değer) |
| Aktif gün sayısı | `period` içinde `Source = Manual` (alan yoksa tüm) işlemlerin `CreateTime` günü, tekrarsız |
| Etiketsiz gider sayısı | `period` içinde `TransactionType = Expense`, `IsMatched = false`, silinmemiş işlem adedi |
| Gider sayısı | `period` içinde silinmemiş `Expense` işlem adedi |

Bütçe dönemlerinde mevcut `IBudgetSpendingCalculator` kullanıldığı için bütçe ekranındaki yüzdelerle skordaki yüzdeler aynıdır.

### 7.2 `FinancialHealthCalculator` (saf)

`Application/Shared/FinancialHealthCalculator.cs`

```csharp
public static class FinancialHealthCalculator
{
    public const int CalculationVersion = 1;
    public const int MinAvailableComponents = 3;

    public static FinancialHealthResult Calculate(FinancialHealthInput input);
    public static string GetBand(int score);   // 0–39, 40–59, 60–79, 80–100
}
```

Bileşen formülleri [bölüm 3](#3-skor-modeli)'teki tablodur. Puanlar bileşen düzeyinde 1 ondalığa, toplam skor tam sayıya yuvarlanır (`MidpointRounding.AwayFromZero`).

### 7.3 `FinancialHealthActionBuilder` (saf)

En fazla **3** öneri, aşağıdaki öncelik sırasıyla:

| Öncelik | Kod | Koşul | Parametreler |
|---|---|---|---|
| 1 | `ADD_INCOME` | Birikim oranı veya nakit akışı kullanılamaz | — |
| 2 | `BUDGET_EXCEEDED` | Aşılan (≥ %100) bütçe var | `count` |
| 3 | `LABEL_TRANSACTIONS` | Etiketsiz gider oranı > %10 | `count` |
| 4 | `BUILD_CUSHION` | Yastık bileşeni < 50 | `targetAmount` = 3 aylık ortalama gider × 3, adıma yuvarlanmış |
| 5 | `CREATE_BUDGET` | Bütçe yok | — |
| 6 | `NEGATIVE_MONTHS` | Nakit akışında negatif ay var | `count` |
| 7 | `TRACK_MORE` | Aktif gün < 10 | `activeDays` |

Metinler istemcide lokalize edilir; backend sadece kod ve sayı döner.

### 7.4 Değişim ve en büyük etken

Bir önceki ayın kaydı `Scored` ise:

- `scoreChange = score − previousScore`
- `topMover` = puanı en çok değişen **kullanılabilir** bileşen (her iki ayda da kullanılabilir olmalı), işaretiyle birlikte. Bildirim ve kart metni ("en çok bütçe uyumun iyileşti") buradan gelir.

Bu alanlar saklanmaz, okuma anında iki kayıttan hesaplanır.

---

## 8. FinancialHealthScoreJob

`Infrastructure/Jobs/FinancialHealthScoreJob.cs`. Saatte bir uyanır; Wrapped job'ındaki "zamanı geldi mi, eksik kayıt var mı?" kalıbını kullanır ([`wrapped.md` › 4](./wrapped.md#4-wrappedgenerationjob)).

**Faz 1, üretim:** Ayın 1'i 06:00 TR'den itibaren, ayın 3'üne kadar.

- Hedef `period` = geçen ay.
- Geçen ay en az bir işlemi olan ve `(UserId, period)` kaydı bulunmayan kullanıcılar 500'erli batch'lerle işlenir.
- Kullanıcı başına ayrı `SaveChanges`; hata loglanır, kullanıcı sonraki turda yeniden denenir.
- Uygun olmayanlar için de `InsufficientData` kaydı yazılır (her turda yeniden hesaplanmasınlar diye).
- 06:00 seçimi, 04:00'teki rapor tutarlılık kontrolünden sonra çalışmak içindir.

**Faz 2, bildirim:** Ayın 1'i–3'ü, 11:00–21:00 arası, saatte en fazla `NotificationsPerHour` (varsayılan 1.500) `Scored` kayıt için sinyal yazılır, `NotifiedAt` set edilir. Dispatch kapasitesi ve sessiz saat gerekçesi Wrapped dokümanıyla aynı.

**Yeni kullanıcı:** Ay ortasında kaydolan kullanıcı için ilk skor bir sonraki ayın 1'inde hesaplanır; uygunluk eşiğine takılırsa `InsufficientData` olur.

**Parametreler** (`IParameterManager`, grup `FinancialHealthScoreJob`): `IsActive`, `NotificationsEnabled`, `NotificationsPerHour`, `ForcePeriod`, `ForceUserIds` (test için; doluysa pencere kontrolü atlanır, bildirim gönderilmez).

---

## 9. API

`ReportsController` altında, mevcut `period-summary` ve `category-spending` adlandırmasıyla uyumlu.

| Method | Route | Açıklama |
|---|---|---|
| `GET` | `/api/reports/financial-health` | Son skor, bileşenler, öneriler, 12 aylık geçmiş |
| `GET` | `/api/reports/financial-health?period=2026-09` | Belirli bir ayın skoru |
| `POST` | `/api/reports/financial-health/viewed` | `ViewedAt` işaretler (son kayıt için) |

### 9.1 Yanıt (`FinancialHealthDto`)

```json
{
  "status": "scored",
  "period": "2026-10-01T00:00:00",
  "currency": { "id": 1, "code": "TRY", "symbol": "₺", "...": "..." },
  "score": 74,
  "band": "GOOD",
  "previousScore": 64,
  "scoreChange": 10,
  "topMover": { "code": "BUDGET_ADHERENCE", "change": 37.5 },
  "components": [
    { "code": "SAVINGS_RATE", "available": true, "rawValue": 0.14, "score": 70, "weight": 30, "detail": null }
  ],
  "actions": [
    { "code": "BUDGET_EXCEEDED", "params": { "count": 1 } }
  ],
  "history": [
    { "period": "2026-08-01T00:00:00", "status": "scored", "score": 58 },
    { "period": "2026-09-01T00:00:00", "status": "scored", "score": 64 },
    { "period": "2026-10-01T00:00:00", "status": "scored", "score": 74 }
  ],
  "calculationVersion": 1,
  "calculatedAt": "2026-11-01T03:12:09Z"
}
```

| `status` | Anlamı |
|---|---|
| `scored` | Skor var |
| `insufficientData` | Ay için kayıt var ama skor üretilemedi; `actions` yine dolu olabilir (ör. `ADD_INCOME`) |
| `notAvailable` | Hiç kayıt yok (yeni kullanıcı veya ilk hesaplama henüz yapılmadı) |

- `status` alanı Wrapped ile aynı yaklaşım: durum HTTP koduyla değil alanla bildirilir, her zaman 200.
- `history` eskiden yeniye, en fazla 12 ay, son eleman istenen ay.
- Sunucu cache'i: 15 dakika, mevcut rapor endpoint'leriyle aynı anahtar kalıbı (`DotBoil:ButceYonet:Report:FinancialHealth:{period}:{userId}`). Ayda bir değiştiği için daha uzun da olabilir.

### 9.2 Doğrulama

| Alan | Kural | Hata |
|---|---|---|
| `period` | `YYYY-MM`, gelecek ay olamaz | 400 |

---

## 10. Bildirim

- `FinancialHealthScoreReady` sinyali; payload:

```csharp
public class FinancialHealthSignalPayload
{
    public DateTime Period { get; set; }
    public int Score { get; set; }
    public int? ScoreChange { get; set; }
    public string TopMoverCode { get; set; }   // null olabilir
}
```

- `BuildKey` iki varyant seçer: değişim varsa `EngagementSignal.FinancialHealthScoreReady`, yoksa (ilk skor) `EngagementSignal.FinancialHealthScoreReadyFirst`.
- `BuildData`: `type`, `period` (`"2026-10"`); mobil deep link skor ekranına gider.

| Anahtar | TR |
|---|---|
| `EngagementSignal.FinancialHealthScoreReady` | **{0} finansal sağlık skorun: {1}** · Geçen aya göre {2}. Detaylara göz at. |
| `EngagementSignal.FinancialHealthScoreReadyFirst` | **İlk finansal sağlık skorun hazır: {1}** · Skorunu nelerin etkilediğini gör. |

`{0}` lokalize ay adı, `{1}` skor, `{2}` "+10 puan" / "−4 puan" / "değişmedi".

---

## 11. Eklenecek ve değişecek dosyalar

| Dosya | Durum |
|---|---|
| `Domain/Entities/FinancialHealthScore.cs` | Yeni |
| `Domain/Enums/FinancialHealthStatus.cs` | Yeni |
| `Domain/Enums/EngagementSignalType.cs` | `FinancialHealthScoreReady = 11` |
| `Domain/Entities/EngagementSignalPayloads.cs` | `FinancialHealthSignalPayload` |
| `Infrastructure/Data/EntityTypeConfiguration/FinancialHealthScoreEntityTypeConfiguration.cs` | Yeni |
| `Migrations/*_AddFinancialHealthScores.cs` | Yeni |
| `Application/Shared/FinancialHealthCalculator.cs`, `FinancialHealthActionBuilder.cs` | Yeni, saf |
| `Infrastructure/Services/FinancialHealthInputLoader.cs` | Yeni |
| `Infrastructure/Jobs/FinancialHealthScoreJob.cs` | Yeni |
| `Application/Features/FinancialHealth/GetFinancialHealth/*` | Yeni |
| `Application/Features/FinancialHealth/MarkFinancialHealthViewed/*` | Yeni |
| `Application/Shared/Dtos/FinancialHealthDto.cs` | Yeni |
| `Api/Controllers/ReportsController.cs` | İki action |
| `EngagementSignalDispatchJob.cs` | `BuildKey`, `BuildArgs`, `BuildData` case'leri |
| `scripts/localizations/notification-localizations.sql` | Yeni anahtarlar |
| `Api/appsettings.json` | `Jobs` listesine `FinancialHealthScoreJob` |

---

## 12. Tasarım kararları ve gerekçeleri

| Karar | Gerekçe | Alternatif ve neden seçilmedi |
|---|---|---|
| Ayda bir, saklanan skor | Trend gösterilebilir; skor ay içinde her işlemle oynamaz, kullanıcı "her gün kontrol" kaygısına itilmez | Canlı skor: dalgalı, hedef bakiyesi geçmişi olmadığından tutarlı geçmiş üretilemez |
| Eksik bileşen hesaptan çıkar | Bütçe kullanmayan kullanıcı skoru yüzünden cezalandırılmamalı | Eksik = 0: yeni özellikleri kullanmayanları haksız yere düşürür |
| Hedefi olmayanda yastık = 0 | Birikim yastığı olmaması gerçek bir finansal risk | Kullanılamaz saymak: en önemli risk sinyalini gizler |
| Takip düzeni bileşeni | Etiketsiz ve seyrek veriyle hesaplanan skor yanıltıcı; kullanıcıyı doğru veri girmeye yönlendirir | Sadece finansal bileşenler: veri kalitesi düşük kullanıcıya şişkin skor |
| Tek para birimi | Kur çevirisi yok | Para birimi başına skor: kullanıcıya iki skor anlatmak zor |
| Kodlar ve sayılar döner, metin dönmez | TR/EN metinleri ve ton istemcide değiştirilebilir | Sunucuda metin: her metin değişikliği deploy gerektirir |
| `CalculationVersion` | Formül değişince eski skorlar yeniden hesaplanmadan ayırt edilebilir | Geçmişi yeniden hesaplamak: hedef bakiyesi geçmişi olmadığı için mümkün değil |

---

## 13. Test planı

### 13.1 `FinancialHealthCalculator`

| Senaryo | Beklenen |
|---|---|
| Bölüm 3 örneği | 74, `GOOD` |
| Aynı kullanıcı, bütçesiz | 71 |
| Gelir yok (birikim oranı ve nakit akışı kullanılamaz), bütçe var | Kalan 3 bileşen: skor üretilir |
| Gelir yok, bütçe yok | 2 bileşen < 3 → `InsufficientData` |
| Birikim oranı negatif | Bileşen 0 |
| Birikim oranı %35 | Bileşen 100 (tavan) |
| Bütçe %100,00 tam | Uyumlu (1) |
| Bütçe %110,01 | 0 |
| Hedef yok | Yastık 0, kullanılabilir |
| Bant sınırları 39/40, 59/60, 79/80 | Doğru bant |
| Yuvarlama 73,5 | 74 |

### 13.2 `FinancialHealthActionBuilder`

- 7 koşulun hepsi sağlanınca ilk 3 öncelik dönüyor.
- `BUILD_CUSHION.targetAmount` 3 aylık ortalama giderin 3 katı, yuvarlanmış.

### 13.3 Job ve handler

- Aynı ay iki kez çalışınca ikinci tur kayıt üretmiyor.
- Ayın 15'inde başlayan bütçe için Ekim skorunda 15 Eyl–14 Eki dönemi kullanılıyor.
- Uygunluk eşiği altında `InsufficientData` kaydı yazılıyor, bildirim gitmiyor.
- `period` parametresiyle geçmiş ay okunuyor; gelecek ay 400.
- `history` 12 ayı geçmiyor, sıralaması doğru.
- Bütçe uyumu yüzdeleri, aynı dönem için `GET /api/budgets/{id}` yanıtındaki `history` ile aynı.

---

## 14. Yayına alma adımları

1. Migration, lokalizasyon script'i, Redis lokalizasyon cache temizliği.
2. `ForceUserIds` + `ForcePeriod = 2026-10` ile iç ekipte hesaplanıp skorların makul olduğu kontrol edilir.
3. İlk üretim **1 Aralık 2026** (Kasım skoru). İlk ay `NotificationsEnabled = false` ile çalıştırılıp skor dağılımına bakılması önerilir; bantlar veya ağırlıklar gerekirse `CalculationVersion = 2` ile ayarlanır.
4. Dağılım makulse bildirimler açılır. 1 Ocak'ta Wrapped bildirimleriyle çakışmaması için Ocak'ta skor bildirimleri **2 Ocak**'tan başlatılır (`ForceNotificationStartDay` parametresi veya tek seferlik ayar).

---

## 15. Açık sorular

- [ ] Ağırlıklar (30/20/20/15/15) ve %20 birikim eşiği ürün ekibince onaylandı mı?
- [ ] Birikim yastığı tüm hedefleri mi saysın, yoksa kullanıcı "acil durum fonu" olarak işaretlediği hedefi mi? (İkincisi `Goal`'a bir alan ekler.)
- [ ] Bileşen detayları premium olsun mu?
- [ ] Etiketsiz giderlerin raporlara girmemesi değişecek mi? Değişirse birikim oranı düşer; skorlar `CalculationVersion` ile ayrılmalı.
- [ ] Ocak ayında Wrapped ve skor bildirimleri aynı hafta gidecek; ikisi birleştirilsin mi (Wrapped'ın son kartı olarak Aralık skoru)?

---

## 16. Uygulama notları

| Konu | Uygulama |
|---|---|
| Kodun yeri | Saf sınıflar `Application/FinancialHealth/` altında (`FinancialHealthCalculator`, `FinancialHealthActionBuilder`, `FinancialHealthTrend`, modeller). Girdi yükleme ve hesaplama `Infrastructure/Services/FinancialHealthScoreService.cs` (`IFinancialHealthScoreService`); ayrı bir `FinancialHealthInputLoader` sınıfı yok |
| `CurrencyId`, `Band` | Nullable. Pencerede hiç işlem yoksa para birimi, `InsufficientData`'da bant boş |
| Aktif gün | `TransactionsV2`'de kaynak (manuel/otomatik) alanı olmadığı için `CreateTime`'ı biten ayda olan **tüm** silinmemiş işlemlerin günleri sayılır |
| Uygunluk sayıları | İşlem, gider ve etiketsiz gider sayıları biten ayın **tüm para birimlerinden** gelir; gelir/gider toplamları, bütçeler ve hedefler yalnızca ana para biriminden |
| Bütçe dönemi | `LastCompletedPeriod`: period sonunu içeren dönem period sonundan sonra bitiyorsa bir önceki dönem. Dönem bittikten sonra oluşturulan bütçe değerlendirilmez |
| `BUDGET_EXCEEDED` | Bileşenle tutarlı olsun diye **%100'ün üstü** sayılır (tam %100 uyumlu kabul edildiği için tablodaki "≥ %100" yerine) |
| `BUILD_CUSHION.targetAmount` | 3 aylık ortalama gider × 3, **iki anlamlı basamağa yukarı** yuvarlanır (97.940 → 98.000) |
| Bileşen puanları | Toplam skor, 1 ondalığa yuvarlanmış bileşen puanlarından hesaplanır |
| Job pencereleri | Üretim: ayın 1'i 06:00 – 3'ü sonu. Bildirim: 11:00–21:00, ayın 1'i–3'ü; **Ocak'ta 2'si–4'ü** (sabit kural; ayrı `ForceNotificationStartDay` parametresi yok) |
| Parametreler | `IParameterManager`, bölüm `FinancialHealthScoreJob`. Satır yoksa `IsActive = true`, `NotificationsEnabled = true`, `NotificationsPerHour = 1500`. Script (`scripts/parameters/financial-health-score.sql`) ilk ay için `NotificationsEnabled = false` yazar |
| `ForceUserIds` | Doluysa pencere atlanır; bu kullanıcılar `ForcePeriod` (yoksa geçen ay) için **her saat** yeniden hesaplanır, mevcut kayıt güncellenir, bildirim gitmez |
| Cache | `GET` 15 dakika (`DotBoil:ButceYonet:Report:FinancialHealth:{period\|latest}:{userId}`). Job kayıt yazınca kullanıcının `latest` ve ilgili ay anahtarlarını siler |
| `POST /viewed` | Kullanıcının en son ayına ait kaydı işaretler (koşullu `ExecuteUpdate`, ilk çağrı yazar) |
| Bildirim metni | `{0}` kültürün ay adı (büyük harfle), `{2}` TR "+10 puan / −4 puan / değişmedi", EN "+10 points / −4 points / no change". Mail için de Subject/Title/Body anahtarları eklendi |
| Etiketsiz filtresi | `LABEL_TRANSACTIONS` önerisi için `GET /api/transactions`'a `OnlyUnlabeled` (bool) eklendi: silinmemiş hiçbir etiketi olmayan işlemler |

**Doğrulama:** Bölüm 13.1–13.2 senaryoları saf sınıflarda (bölüm 3 örneği 74 / `GOOD`, bütçesiz 71, sınırlar, yuvarlama, öneri önceliği, hedef tutarı, `topMover`, job pencereleri). Girdi yükleme, job (iki turda tekrar kayıt yok, uygun olmayan için `InsufficientData`), bildirim dalgası, `GET` (son ay, `?period`, geçmiş, `notAvailable`), doğrulama (13. ay ve gelecek ay 400), `/viewed` ve `OnlyUnlabeled` sorgusu geçici bir MySQL 8 üzerinde denendi. 15'inde başlayan bütçe için 15 Eyl – 14 Eki dönemi kullanılıyor. Gerçek veriyle ve çalışan API üzerinde denenmedi.
