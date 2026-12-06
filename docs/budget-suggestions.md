# Bütçe Önerisi: Backend Geliştirme Dokümanı

| | |
|---|---|
| **Branch** | `feature/budget-suggestions` (açılacak) |
| **Tarih** | 18.11.2026 |
| **Kapsam** | Geçmiş harcamaya dayalı genel ve etiket bazlı aylık bütçe limiti önerisi |
| **Durum** | Tasarım. Kod yazılmadı |
| **İlgili doküman** | Web entegrasyonu için [`budget-suggestions-web-integration.md`](./budget-suggestions-web-integration.md), bütçe altyapısı için [`budget-limits.md`](./budget-limits.md) |

---

## İçindekiler

1. [Özet](#1-özet)
2. [Ürün kararları](#2-ürün-kararları)
3. [Temel tasarım fikri](#3-temel-tasarım-fikri)
4. [Mimari](#4-mimari)
5. [Veri modeli](#5-veri-modeli)
6. [Hesaplama katmanı](#6-hesaplama-katmanı)
7. [API](#7-api)
8. [Eklenecek ve değişecek dosyalar](#8-eklenecek-ve-değişecek-dosyalar)
9. [Tasarım kararları ve gerekçeleri](#9-tasarım-kararları-ve-gerekçeleri)
10. [Test planı](#10-test-planı)
11. [Yayına alma adımları](#11-yayına-alma-adımları)
12. [Bilinen sınırlamalar](#12-bilinen-sınırlamalar)
13. [Açık sorular](#13-açık-sorular)

---

## 1. Özet

Kullanıcı bütçe oluştururken limiti tahmin etmek yerine gerçek harcamasına dayalı bir öneri görecek: *"Son 3 ayda Market'e ortalama 4.427 ₺ harcadın, 4.700 ₺ öneriyoruz."* Sistem şunları yapacak:

- Seçilen para biriminde, son N **tamamlanmış** dönemin harcamasını genel ve etiket bazında çıkaracak.
- Her kalem için bir **öneri** (ortalama +%5) ve bir **tasarruf önerisi** (ortalama −%10) üretecek.
- Az veri veya dalgalı harcamada önerinin güvenilirliğini **güven skoru** ile bildirecek.
- Kalem için zaten bütçe varsa onu işaretleyecek; istemci düzenleme ekranında "limitin harcamana göre düşük/yüksek" ipucu gösterebilecek.

Bütçe oluşturma akışı değişmiyor; öneri sadece okuma yapan tek bir endpoint.

---

## 2. Ürün kararları

| Konu | Karar |
|---|---|
| Plan kısıtı | **Yok.** Bütçe gibi tüm planlarda açık |
| Analiz penceresi | Aktif dönem hariç son 1–6 tamamlanmış dönem, varsayılan 3 |
| Dönem kesimi | İstekteki `periodStartDay`'e göre, bütçe dönemleriyle aynı kural |
| Öneri | Ortalama × 1,05, yukarı yuvarlanır |
| Tasarruf önerisi | Ortalama × 0,90, aşağı yuvarlanır; 0 olursa `null` |
| Kapsam | Genel öneri + seçilen para biriminde gideri olan her etiket |
| Oluşturma | Yeni endpoint yok; istemci mevcut `POST /api/budgets` kullanır |
| Kalıcılık | Öneriler saklanmaz, her istekte hesaplanır |

---

## 3. Temel tasarım fikri

> **Öneri, bütçe ekranının harcamayı hesapladığı kaynakla birebir aynı yerden hesaplanır.**

Bütçe altyapısı harcamayı rapor tablolarından (`CategorizedTransactionReportV2`, `NonCategorizedTransactionReport`) `IBudgetSpendingCalculator` üzerinden okuyor ([`budget-limits.md` › 6.2](./budget-limits.md#62-budgetspendingcalculator-veritabanı)). Öneri de aynı snapshot'ı kullanırsa:

- "Son 3 ayda ortalama 4.427 ₺" dediğimiz rakam, kullanıcı bütçeyi oluşturduktan sonra detay ekranındaki `history` grafiğinde gördüğü rakamlarla **aynı** olur.
- Genel öneri `NonCategorized` tablosundan geldiği için çok etiketli işlemler iki kez sayılmaz; bu kural bütçeden miras alınır.
- Yeni tablo, yeni senkronizasyon veya yeni job gerekmez.

Hesaplamanın kendisi (ortalama, yuvarlama, güven) veritabanından bağımsız **saf** bir sınıfa konur; böylece eşikler ve yuvarlama kuralları birim testiyle sabitlenir.

---

## 4. Mimari

```mermaid
flowchart TD
    C[BudgetsController<br/>GET /api/budgets/suggestions] --> H[GetBudgetSuggestionsQueryHandler]
    H --> PC[BudgetPeriodCalculator<br/><i>saf: dönemler (mevcut)</i>]
    H --> SC[BudgetSpendingCalculator<br/><i>DB: harcama snapshot'ı (mevcut)</i>]
    H --> SG[BudgetSuggestionCalculator<br/><i>saf: ortalama, yuvarlama, güven (yeni)</i>]
    H --> B[(Budgets)]
    H --> L[(UserLabels)]
    SC --> R1[(CategorizedTransactionReportV2)]
    SC --> R2[(NonCategorizedTransactionReport)]
```

Yeni olan yalnızca handler, saf hesaplayıcı ve DTO'lar. Diğer kutular `feature/budgets` ile gelen mevcut sınıflar.

---

## 5. Veri modeli

**Değişiklik yok.** Yeni tablo, kolon, index veya migration eklenmiyor.

Okunan tablolar:

| Tablo | Ne için |
|---|---|
| `NonCategorizedTransactionReport` | Genel öneri harcaması; kullanıcının ilk kayıt tarihi |
| `CategorizedTransactionReportV2` | Etiket öneri harcaması; gideri olan etiketlerin listesi |
| `UserLabels` | Etiket adı ve rengi |
| `Budgets` | `existingBudget` eşlemesi |
| `Currencies` | Para birimi doğrulama ve DTO |

Performans notu: rapor sorguları `NotebookV2.UserId`, `TransactionType` ve `Term` üzerinden filtreleniyor; bütçe listesiyle aynı sorgu şekli. En fazla 6 dönemlik aralık, bütçe detayının 12 dönemlik `history` aralığından küçük.

---

## 6. Hesaplama katmanı

### 6.1 Dönemlerin belirlenmesi

```csharp
var all = BudgetPeriodCalculator.GetPeriods(request.PeriodStartDay, DateTime.Now, request.PeriodCount + 1);
var completed = all.Take(all.Count - 1).ToList();   // son eleman aktif dönem, atılır
```

| startDay | Bugün | `periodCount = 3` ile analiz edilen dönemler |
|---|---|---|
| 1 | 18 Kas 2026 | Ağu, Eyl, Eki 2026 |
| 15 | 18 Kas 2026 | 15 Ağu–14 Eyl, 15 Eyl–14 Eki, 15 Eki–14 Kas |
| 15 | 10 Kas 2026 | 15 Tem–14 Ağu, 15 Ağu–14 Eyl, 15 Eyl–14 Eki |

### 6.2 Kapsanan dönemler

Kullanıcının uygulamayı kullanmadığı dönemler ortalamaya `0` olarak girerse öneri gerçeğin altında kalır. Bu yüzden:

1. Kullanıcının **ilk rapor kaydının** `Term`'i bulunur (`NonCategorizedTransactionReport`, tüm para birimleri, gelir ve gider dahil).
2. `Start`'ı bu tarihten **önce** olan dönemler atılır. İlk kaydın düştüğü dönem de kısmi olduğu için atılmış olur.
3. Kalan dönem yoksa `items: []` döner, `coveredPeriodCount = 0`.

Gelir kayıtları da dahil edilir: kullanıcı uygulamayı kullanıyor ama bir etikete hiç harcama yapmıyorsa o ayın `0` olması gerçek bir bilgidir.

### 6.3 Harcamanın okunması

```csharp
var snapshot = await _spendingCalculator.LoadAsync(_user.Id, covered[0].Start, covered[^1].End, ct);

// Kaydedilmeyen, sadece GetSpent'e anahtar olarak verilen nesneler
var general = new Budget { UserLabelId = null, CurrencyId = request.CurrencyId };
var byLabel = labelIds.Select(id => new Budget { UserLabelId = id, CurrencyId = request.CurrencyId });

decimal[] Spends(Budget b) => covered.Select(p => snapshot.GetSpent(b, p.Start, p.End)).ToArray();
```

Etiket listesi: kapsanan aralıkta, seçilen para biriminde `TransactionType = Expense` olan `CategorizedTransactionReportV2` satırlarının `UserLabelId`'leri (distinct). Hiç gideri olmayan etiketler ve sadece gelir içeren etiketler böylece listeye girmez. Genel öneri, toplam harcama `0`'dan büyükse eklenir.

### 6.4 `BudgetSuggestionCalculator` (saf)

`Application/Shared/BudgetSuggestionCalculator.cs`

```csharp
public static class BudgetSuggestionCalculator
{
    public const decimal BufferRate = 1.05m;
    public const decimal SavingRate = 0.90m;

    public static BudgetSuggestionResult Calculate(IReadOnlyList<decimal> spends);
    public static decimal GetStep(decimal average);
    public static SuggestionConfidence GetConfidence(IReadOnlyList<decimal> spends);
}
```

| Alan | Formül |
|---|---|
| `AverageAmount` | `spends.Average()`, 2 haneye yuvarlanır |
| `MinAmount` / `MaxAmount` | `spends.Min()` / `spends.Max()` |
| `SuggestedAmount` | `CeilTo(average × 1,05, step)` |
| `SavingAmount` | `FloorTo(average × 0,90, step)`; sonuç `0` ise `null` |
| `Confidence` | Aşağıdaki tablo |

**Yuvarlama adımı:**

| Ortalama | Adım |
|---|---|
| < 1.000 | 50 |
| 1.000 – 9.999,99 | 100 |
| 10.000 – 99.999,99 | 500 |
| ≥ 100.000 | 1.000 |

**Güven:** `cv = standartSapma / ortalama` (popülasyon standart sapması; ortalama 0 ise kalem zaten listeye girmez).

| Değer | Koşul |
|---|---|
| `High = 3` | `spends.Count >= 3` ve `cv <= 0,35` |
| `Medium = 2` | `spends.Count >= 2` ve `cv <= 0,75` |
| `Low = 1` | Diğer |

**Örnek hesap** (Market, Ağu–Eki: 3.980 / 4.410 / 4.890):

| Adım | Değer |
|---|---|
| Ortalama | 4.426,67 |
| Adım | 100 |
| Öneri | 4.426,67 × 1,05 = 4.648 → **4.700** |
| Tasarruf | 4.426,67 × 0,90 = 3.984 → **3.900** |
| cv | 371,7 / 4.426,67 = 0,08 → **High** |

Tek seferlik büyük harcama örneği (Seyahat: 6.000 / 0 / 0): ortalama 2.000, öneri 2.100, cv 1,41 → **Low**. İstemci bu durumda limit alanını otomatik doldurmaz.

### 6.5 `existingBudget` eşlemesi

Kullanıcının seçilen para birimindeki bütçeleri tek sorguda çekilir (`UserId`, `CurrencyId`) ve `UserLabelId` (genel için `null`) üzerinden kalemlere eşlenir. Eşleşen kalemde `{ id, amount }` döner.

### 6.6 Sıralama

Genel öneri ilk sırada, ardından etiketler `AverageAmount`'a göre azalan; eşitlikte etiket adına göre.

---

## 7. API

Base route: `/api/budgets`. Kimlik doğrulaması gerekir; yalnızca giriş yapan kullanıcının verisi okunur.

| Method | Route | Açıklama |
|---|---|---|
| `GET` | `/suggestions?currencyId=1&periodStartDay=1&periodCount=3` | Öneriler |

**Doğrulama** (`GetBudgetSuggestionsQueryValidator`):

| Alan | Kural | Hata |
|---|---|---|
| `CurrencyId` | `> 0` | 400 |
| `PeriodStartDay` | `BudgetPeriodCalculator.MinStartDay`–`MaxStartDay` (1–28), varsayılan 1 | 400 |
| `PeriodCount` | 1–6, varsayılan 3 | 400 |
| Para birimi | Mevcut olmalı → yoksa `NotFoundException(Currency)` | 404 |

**Yanıt** (`BudgetSuggestionsDto`, alan listesi ve tam örnek web dokümanında: [bölüm 3](./budget-suggestions-web-integration.md#3-typescript-tipleri), [bölüm 4.1](./budget-suggestions-web-integration.md#41-önerileri-getir)):

```json
{
  "currency": { "id": 1, "code": "TRY", "...": "..." },
  "periodStartDay": 1,
  "requestedPeriodCount": 3,
  "coveredPeriodCount": 3,
  "items": [
    {
      "label": { "id": 12, "name": "Market", "colorCode": "#4CAF50" },
      "isGeneral": false,
      "averageAmount": 4426.67,
      "minAmount": 3980,
      "maxAmount": 4890,
      "suggestedAmount": 4700,
      "savingAmount": 3900,
      "confidence": 3,
      "history": [ { "periodStart": "2026-08-01T00:00:00", "periodEnd": "2026-08-31T00:00:00", "spentAmount": 3980 } ],
      "existingBudget": { "id": 7, "amount": 5000 }
    }
  ]
}
```

- Enum'lar sayı olarak döner (`confidence`), mevcut bütçe API'siyle aynı.
- Tarihler saat dilimsiz takvim günüdür (`periodStart`, `periodEnd` dahil).
- **Cache yok.** Sonuç sadece dönem değişince veya geçmiş tarihli işlem girilince değişir; maliyeti bütçe detayından düşük olduğu için sunucu cache'i gereksiz.

---

## 8. Eklenecek ve değişecek dosyalar

| Dosya | Durum | İçerik |
|---|---|---|
| `Application/Features/Budgets/GetBudgetSuggestions/GetBudgetSuggestionsQuery.cs` | Yeni | `CurrencyId`, `PeriodStartDay = 1`, `PeriodCount = 3` |
| `Application/Features/Budgets/GetBudgetSuggestions/GetBudgetSuggestionsQueryValidator.cs` | Yeni | Bölüm 7 kuralları |
| `Application/Features/Budgets/GetBudgetSuggestions/GetBudgetSuggestionsQueryHandler.cs` | Yeni | Bölüm 6.1–6.6 akışı. `BaseHandler`'dan türer, `GetBudgetQueryHandler` ile aynı bağımlılık kalıbı |
| `Application/Shared/BudgetSuggestionCalculator.cs` | Yeni | Saf hesaplayıcı (bölüm 6.4) |
| `Application/Shared/Dtos/BudgetSuggestionsDto.cs` | Yeni | `BudgetSuggestionsDto`, `BudgetSuggestionItemDto`, `ExistingBudgetRefDto`; dönem satırı için mevcut `BudgetPeriodDto` kullanılır |
| `Domain/Enums/SuggestionConfidence.cs` | Yeni | `Low = 1`, `Medium = 2`, `High = 3` |
| `Api/Controllers/BudgetsController.cs` | Değişir | `[HttpGet("suggestions")]` action'ı, diğer action'larla aynı `ProducesResponseType` setiyle |

Controller notu: sabit `suggestions` segmenti `{budgetId}` parametreli route'a göre öncelikli eşleştiği için çakışma olmaz. Yine de `{budgetId:int}` kısıtı eklemek niyeti netleştirir.

`IBudgetSpendingCalculator`, `BudgetPeriodCalculator` ve rapor tablolarında **değişiklik yok**.

---

## 9. Tasarım kararları ve gerekçeleri

| Karar | Gerekçe | Alternatif ve neden seçilmedi |
|---|---|---|
| Ortalama (medyan değil) | 3 dönemlik pencerede medyan tek bir değere indirgenir ve sıfırlı ayları tamamen yok sayar | Medyan: tek seferlik harcamaya dayanıklı ama 3 değerle bilgi kaybı büyük. Dalgalanma zaten güven skoruna yansıyor |
| Aktif dönem hariç | Ay ortasında aktif dönem eksik olduğundan ortalamayı aşağı çeker | Aktif dönemi gün sayısına göre ölçeklemek: ay başı harcamaları (kira) yüzünden yanıltıcı |
| %5 tampon | Ortalama kadar limit koyan kullanıcının yarısı her ay %80 uyarısını erken görür | Tampon yok: ilk aydan uyarı yağmuru, bütçeden vazgeçme riski |
| Kapsanmayan dönemleri atmak | Yeni kullanıcıda "henüz kullanmıyordum" ayları ortalamayı düşürür | Sıfır kabul etmek: 6 haftalık kullanıcıya gerçeğin 1/3'ü kadar limit önerir |
| Sunucu yuvarlaması | Web ve mobil aynı rakamı göstersin | İstemci yuvarlaması: platformlar arası tutarsızlık |
| Kalıcı öneri tablosu yok | Hesap ucuz, sonuç rapor tablolarından türetilebilir | Gece job'ı ile önceden hesaplamak: tazelik sorunu ve fazladan senkronizasyon |
| Toplu oluşturma endpoint'i yok | Mevcut `POST` ve hata kodları yeterli; kapsam küçük kalır | `POST /api/budgets/bulk`: transaction ve kısmi hata semantiği tasarlamak gerekir, ilk sürüm için gereksiz |

---

## 10. Test planı

### 10.1 Birim testleri: `BudgetSuggestionCalculator`

| Senaryo | Girdi | Beklenen |
|---|---|---|
| Normal | 3.980 / 4.410 / 4.890 | ort. 4.426,67, öneri 4.700, tasarruf 3.900, High |
| Adım sınırı | ortalama 999,99 / 1.000 / 9.999,99 / 10.000 | adım 50 / 100 / 100 / 500 |
| Tam katı | ortalama 4.000 → ×1,05 = 4.200 | öneri 4.200 (fazladan yukarı yuvarlama yok) |
| Sıfırlı dönemler | 6.000 / 0 / 0 | ort. 2.000, öneri 2.100, Low |
| Tek dönem | 4.500 | Low |
| İki dönem, düşük dalga | 4.000 / 4.400 | Medium |
| Küçük tutar | 30 / 30 / 30 | öneri 50, tasarruf 0 → `null` |

### 10.2 Handler testleri

- Aktif dönem `history`'de yer almıyor.
- `periodStartDay = 15` ile dönemler 15'inden 14'üne kesiliyor.
- İlk kaydı 6 hafta önce olan kullanıcıda `periodCount = 3` → `coveredPeriodCount = 1`.
- İlk ayındaki kullanıcıda `items: []`.
- Sadece gelir içeren etiket listede yok; başka para birimindeki gider sonucu etkilemiyor.
- İki etiketli 1.000 ₺'lik işlem: iki etiketin önerisine de 1.000 girer, genel öneriye bir kez girer.
- Mevcut bütçesi olan kalemde `existingBudget` dolu, diğerlerinde `null`.
- Başka kullanıcının verisi sonuca karışmıyor.
- Silinmiş (soft delete) bütçe `existingBudget` olarak dönmüyor.

### 10.3 Tutarlılık testi

Öneriden bütçe oluşturulduktan sonra `GET /api/budgets/{id}?historyCount=4` yanıtındaki ilk üç dönemin `spentAmount` değerleri, öneri yanıtındaki `history` ile **birebir aynı** olmalı.

---

## 11. Yayına alma adımları

1. `feature/budget-suggestions` branch'i `feature/budgets` merge edildikten sonra `main`'den açılır (bütçe altyapısına bağımlı).
2. Migration yok; lokalizasyon script'i değişmiyor (metinler istemcide).
3. Deploy sonrası Swagger'da `GET /api/budgets/suggestions` kontrol edilir; 3 aydan uzun süredir aktif bir test hesabıyla bölüm 10.3'teki tutarlılık doğrulanır.
4. Web ekibine [`budget-suggestions-web-integration.md`](./budget-suggestions-web-integration.md) iletilir.

---

## 12. Bilinen sınırlamalar

| Sınırlama | Etki | Not |
|---|---|---|
| Çok etiketli işlemler | Etiket önerilerinin toplamı genel öneriyi geçebilir | Bütçe altyapısıyla aynı davranış; split işlem özelliği gelirse çözülür |
| Kur çevirisi yok | Aynı etikete iki para biriminde harcayan kullanıcı iki ayrı öneri görür | Bütçeler de para birimi bazlı |
| Mevsimsellik | Aralık gibi yüksek ayları ayrıca tahmin etmez | Güven skoru dalgalanmayı kısmen yansıtır |
| Limit geçmişi yok | Düzenleme ipucu bugünkü limitle karşılaştırır | Bütçe altyapısının mevcut sınırlaması |
| İlk kayıt tarihi tüm para birimlerinden | Sonradan ikinci para birimi kullanmaya başlayan kullanıcıda o para biriminin ilk ayları `0` sayılır | Para birimi bazlı ilk kayıt tarihine geçmek kolay; ihtiyaç görülürse yapılır |

---

## 13. Açık sorular

- [ ] Çok küçük ortalamalı etiketler (ör. 50 ₺ altı) listeden çıkarılsın mı?
- [ ] `currencyId` gönderilmediğinde sunucu en çok kullanılan para birimini mi seçsin, yoksa zorunlu mu kalsın? (Şu anki tasarım: zorunlu.)
- [ ] `BufferRate` (%5) ve `SavingRate` (%10) `IParameterManager` üzerinden parametrik olsun mu?
- [ ] Güven eşikleri (0,35 / 0,75) gerçek kullanıcı verisiyle kalibre edilmeli mi? Yayın sonrası `confidence` dağılımına bakılabilir.
