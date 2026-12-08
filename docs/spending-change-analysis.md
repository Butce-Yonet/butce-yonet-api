# Harcama Fark Analizi: Backend Geliştirme Dokümanı

| | |
|---|---|
| **Branch** | `main` |
| **Tarih** | 18.11.2026 |
| **Kapsam** | İki dönem arasındaki gider farkını etiket bazında açıklayan, şelale (waterfall) grafiğe hazır rapor endpoint'i |
| **Durum** | Uygulandı. Migration, job veya script gerekmez. Uygulamadaki farklar için [bölüm 12](#12-uygulama-notları) |
| **İlgili doküman** | Web entegrasyonu için [`spending-change-analysis-web-integration.md`](./spending-change-analysis-web-integration.md) |

---

## İçindekiler

1. [Özet](#1-özet)
2. [Mevcut category-spending raporuyla ilişkisi](#2-mevcut-category-spending-raporuyla-ilişkisi)
3. [Ürün kararları](#3-ürün-kararları)
4. [Dönemlerin belirlenmesi](#4-dönemlerin-belirlenmesi)
5. [Hesaplama](#5-hesaplama)
6. [Mimari](#6-mimari)
7. [API](#7-api)
8. [Eklenecek ve değişecek dosyalar](#8-eklenecek-ve-değişecek-dosyalar)
9. [Tasarım kararları ve gerekçeleri](#9-tasarım-kararları-ve-gerekçeleri)
10. [Test planı](#10-test-planı)
11. [Bilinen sınırlamalar ve açık sorular](#11-bilinen-sınırlamalar-ve-açık-sorular)
12. [Uygulama notları](#12-uygulama-notları)

---

## 1. Özet

Kullanıcı *"Bu ay neden daha çok harcadım?"* sorusunun cevabını tek ekranda görecek:

> Bu ay geçen ayın aynı günlerine göre **3.200 ₺ fazla** harcadın: Market +1.800, Ulaşım +1.100, Seyahat +900 (yeni), Spor −500, Eğlence −400.

- İki dönemin gider toplamı ve aradaki fark, etiket bazında **köprü** (bridge) olarak döner: `önceki toplam + Σ etiket farkları (+ düzeltme) = şimdiki toplam`. İstemci bunu doğrudan şelale grafiğe çevirir.
- Karşılaştırma: önceki dönem, geçen yılın aynı dönemi veya son 3 dönemin ortalaması.
- Devam eden dönem, karşılaştırılan dönemin **aynı gün sayısıyla** kıyaslanır (18 Kasım'da Kasım 1–18 ile Ekim 1–18).
- En çok artan etiketler için artışa yol açan en büyük işlemler gösterilir.
- Yeni tablo, job veya bildirim yok; mevcut rapor tablolarından okunan bir endpoint.

---

## 2. Mevcut category-spending raporuyla ilişkisi

`GET /api/reports/category-spending` her etiket için `PreviousAmount` dönüyor; yani kısmen bir karşılaştırma zaten var. Ancak fark analizi için yetersiz:

| Konu | `category-spending` (mevcut) | `spending-change` (yeni) |
|---|---|---|
| Önceki dönem | Aynı **gün sayısı** kadar geriye: Kasım için 2–31 Ekim | Takvim ayına (veya bütçe dönemine) göre: Kasım için 1–31 Ekim |
| Devam eden ay | 1–18 Kasım ile 13–31 Ekim karşılaştırılır | 1–18 Kasım ile 1–18 Ekim |
| Bu dönem harcaması olmayan etiket | Listede yok; düşüş görünmez | `gone` olarak listede |
| Para birimi verilmezse | Tüm para birimleri **toplanır** | `currencyId` zorunlu |
| Fark ve yüzde | İstemci hesaplar | Sunucu hesaplar |
| Toplam farkın açıklanması | Yok | Köprü + çok etiketli işlem düzeltmesi |
| Etiket id'si | Dönmüyor (sadece ad) | Dönüyor |

`category-spending` **değiştirilmez**; mevcut istemcileri bozmamak için olduğu gibi kalır. Önceki dönem hesabındaki gün kayması ayrıca not edilir ([bölüm 11](#11-bilinen-sınırlamalar-ve-açık-sorular)).

---

## 3. Ürün kararları

| Konu | Karar |
|---|---|
| Plan kısıtı | Yok |
| Kapsam | Giderler etiket bazında; gelir ve net yalnızca özet satırı olarak |
| Para birimi | Tek para birimi, zorunlu parametre |
| Dönem | Aylık; başlangıç günü 1–28 seçilebilir (bütçe dönemleriyle aynı kural) |
| Karşılaştırma | `previousPeriod` (varsayılan), `samePeriodLastYear`, `threeMonthAverage` |
| Devam eden dönem | Otomatik olarak "bugüne kadar" karşılaştırılır |
| Listelenen etiket | Mutlak farka göre ilk N (varsayılan 8), kalanı "Diğer etiketler" |
| Etken işlemler | En çok artan ilk 3 etiket için en büyük 3'er işlem |
| Bildirim | Yok (ilk sürümde) |

---

## 4. Dönemlerin belirlenmesi

Dönem kesimi `BudgetPeriodCalculator` ile yapılır; böylece fark analizi ve bütçe ekranı aynı dönem tanımını kullanır.

**Şimdiki dönem:**

- `period = YYYY-MM` ve `periodStartDay = d` → başlangıç `YYYY-MM-d`, bitiş bir sonraki ayın `d − 1`'i.
- `period` verilmezse bugünü içeren dönem.
- Dönem bugünü içeriyorsa **kısmi** dönemdir: bitiş = bugün, `isPartial = true`. Karşılaştırılan gün sayısı `n = bugün − başlangıç + 1`.
- Gelecek dönem istenirse 400.

**Karşılaştırma dönemi:**

| `compareTo` | Tam dönem | Kısmi dönemde |
|---|---|---|
| `previousPeriod` | Bir önceki dönemin tamamı | Bir önceki dönemin ilk `n` günü |
| `samePeriodLastYear` | 12 ay önceki dönemin tamamı | O dönemin ilk `n` günü |
| `threeMonthAverage` | Önceki 3 dönemin ortalaması | Her birinin ilk `n` günü, sonra ortalama |

Karşılaştırma döneminin ilk `n` günü, o dönemin uzunluğunu aşamaz (31 günlük bir dönem 28 günlük Şubat'a karşılaştırılırsa Şubat'ın tamamı alınır).

**Örnekler** (bugün 18 Kasım 2026):

| İstek | Şimdiki | Karşılaştırılan |
|---|---|---|
| `period` yok, `periodStartDay=1` | 1–18 Kas (kısmi) | 1–18 Eki |
| `period=2026-10` | 1–31 Eki | 1–30 Eyl |
| `period=2026-10&compareTo=samePeriodLastYear` | 1–31 Eki 2026 | 1–31 Eki 2025 |
| `periodStartDay=15` | 15 Kas–14 Ara → kısmi 15–18 Kas (`n=4`) | 15–18 Eki |
| `compareTo=threeMonthAverage` | 1–18 Kas | Ağu, Eyl, Eki'nin 1–18'leri ortalaması |

---

## 5. Hesaplama

### 5.1 Veri

Kullanıcının tüm ilgili aralığı (karşılaştırmanın en erken başlangıcından şimdiki dönemin sonuna kadar) **tek seferde** yüklenir:

- **Etiket bazında gider:** `IBudgetSpendingCalculator.LoadAsync` ile alınan snapshot. Her etiket için geçici (kaydedilmeyen) bir `Budget { UserLabelId, CurrencyId }` nesnesiyle `GetSpent` çağrılır. Bütçe önerisindeki yaklaşımın aynısıdır ([`budget-suggestions.md` › 6.3](./budget-suggestions.md#63-harcamanın-okunması)); fark analizi ile bütçe ekranı aynı rakamı gösterir.
- **Toplam gider:** Aynı snapshot üzerinden `UserLabelId = null` ile (genel bütçe gibi `NonCategorized` tablosundan, çok etiketli işlemler bir kez sayılır).
- **Gelir:** `NonCategorizedTransactionReport`, `Income`, aynı aralık, tek sorgu.
- **Etiket listesi:** Her iki taraftaki aralıkta gider satırı olan `CategorizedTransactionReportV2.UserLabelId`'leri. Böylece **sadece birinde** harcaması olan etiketler de listeye girer. `UserLabel` ile join; soft-delete edilmiş etiketler de dahil edilir (`isDeleted: true` ile), çünkü geçmiş harcamaları raporlarda duruyor.

### 5.2 Etiket kalemleri

Her etiket için:

| Alan | Formül |
|---|---|
| `previousAmount` | Karşılaştırma tutarı (`threeMonthAverage`'da 3 dönemin ortalaması, 2 ondalık) |
| `currentAmount` | Şimdiki dönem tutarı |
| `delta` | `current − previous` |
| `deltaPercent` | `previous > 0` ise `delta / previous × 100` (2 ondalık); değilse `null` |
| `changeType` | `new` (previous = 0, current > 0), `gone` (previous > 0, current = 0), `increased`, `decreased`, `unchanged` (\|delta\| < 0,01) |

Sıralama: `|delta|` azalan; eşitlikte `currentAmount` azalan. İlk `topN` kalem listelenir; kalanlar tek bir `otherLabels` kaleminde toplanır (`count`, `previousAmount`, `currentAmount`, `delta`). `unchanged` kalemler listeye girmez, `otherLabels`'a eklenir.

### 5.3 Köprü ve çok etiketli düzeltme

```
previousTotal + Σ(etiket delta'ları) + Σ(otherLabels.delta) + multiLabelAdjustment = currentTotal
```

- `previousTotal` / `currentTotal`: `NonCategorized` toplamı (her işlem bir kez).
- Etiket toplamları çok etiketli işlemleri **her etiketine** tam tutarla sayar. Bu yüzden etiket farklarının toplamı, toplam farktan sapabilir.
- `multiLabelAdjustment = (currentTotal − previousTotal) − Σ tüm etiket delta'ları`. İstemci bunu köprüde ayrı bir çubuk olarak gösterir; böylece şelale her zaman doğru toplamda kapanır.
- Kullanıcının hiç çok etiketli işlemi yoksa düzeltme 0'dır ve istemci gizler.

Etiketsiz işlemler (`IsMatched = false`) rapor tablolarına girmediği için ne toplamlarda ne kalemlerde yer alır. Yanıtta bu bilgi `unlabeledExpenseCount` alanıyla verilir (işlem tablosundan, şimdiki dönem için adet); istemci "X etiketsiz gider bu analize dahil değil" notunu gösterir.

### 5.4 Etken işlemler (`drivers`)

`changeType` `increased` veya `new` olan, `delta`'ya göre ilk **3** etiket için:

- Şimdiki dönemde, o etikete sahip, ana para biriminde, silinmemiş en büyük **3** gider işlemi (`TransactionsV2` + `TransactionLabelsV2`).
- Alanlar: `id`, `name`, `amount`, `transactionDate`.

Tek sorguyla (üç etiket için `IN`) alınır ve bellekte etiketlere dağıtılır.

### 5.5 Gelir ve net özeti

```json
"income": { "previousAmount": 85000, "currentAmount": 85000, "delta": 0 },
"net":    { "previousAmount": 70200, "currentAmount": 67000, "delta": -3200 }
```

`net = gelir − gider`. Kısmi dönemde gelir genelde ay başında yattığı için yanıltıcı olabilir; istemci kısmi dönemde net satırını ikincil gösterir.

---

## 6. Mimari

```mermaid
flowchart TD
    C[ReportsController<br/>GET /api/reports/spending-change] --> H[GetSpendingChangeReportQueryHandler]
    H --> PR[SpendingChangePeriodResolver<br/><i>saf: şimdiki + karşılaştırma aralıkları</i>]
    PR --> PC[BudgetPeriodCalculator<br/><i>mevcut</i>]
    H --> SC[BudgetSpendingCalculator<br/><i>mevcut: gider snapshot'ı</i>]
    H --> INC[(NonCategorized: gelir)]
    H --> L[(UserLabels)]
    H --> T[(TransactionsV2: drivers,<br/>etiketsiz adet)]
    H --> B[SpendingChangeBuilder<br/><i>saf: kalemler, köprü, sıralama</i>]
```

Dönem çözümleme ve köprü hesabı **saf** sınıflardadır; tarih uçları ve yuvarlama birim testleriyle sabitlenir.

---

## 7. API

| Method | Route | Açıklama |
|---|---|---|
| `GET` | `/api/reports/spending-change` | Fark analizi |

### 7.1 Parametreler

| Query | Tip | Zorunlu | Varsayılan | Kural |
|---|---|---|---|---|
| `currencyId` | int | Evet | | `> 0`, mevcut para birimi (yoksa 404) |
| `period` | string | Hayır | bugünü içeren dönem | `YYYY-MM`, gelecek olamaz |
| `periodStartDay` | int | Hayır | 1 | 1–28 |
| `compareTo` | string | Hayır | `previousPeriod` | `previousPeriod`, `samePeriodLastYear`, `threeMonthAverage` |
| `topN` | int | Hayır | 8 | 1–20 |

### 7.2 Yanıt (`SpendingChangeReportDto`)

```json
{
  "currency": { "id": 1, "code": "TRY", "symbol": "₺", "...": "..." },
  "compareTo": "previousPeriod",
  "current":    { "startDate": "2026-11-01T00:00:00", "endDate": "2026-11-18T00:00:00" },
  "comparison": { "startDate": "2026-10-01T00:00:00", "endDate": "2026-10-18T00:00:00" },
  "isPartial": true,
  "daysCompared": 18,
  "previousTotal": 14800,
  "currentTotal": 18000,
  "totalDelta": 3200,
  "totalDeltaPercent": 21.62,
  "items": [
    { "label": { "id": 12, "name": "Market", "colorCode": "#4CAF50", "isDeleted": false }, "previousAmount": 4100, "currentAmount": 5900, "delta": 1800, "deltaPercent": 43.9, "changeType": "increased" },
    { "label": { "id": 14, "name": "Ulaşım", "colorCode": "#FF9800", "isDeleted": false }, "previousAmount": 1900, "currentAmount": 3000, "delta": 1100, "deltaPercent": 57.89, "changeType": "increased" },
    { "label": { "id": 18, "name": "Seyahat", "colorCode": "#2196F3", "isDeleted": false }, "previousAmount": 0, "currentAmount": 900, "delta": 900, "deltaPercent": null, "changeType": "new" },
    { "label": { "id": 22, "name": "Spor", "colorCode": "#795548", "isDeleted": false }, "previousAmount": 500, "currentAmount": 0, "delta": -500, "deltaPercent": -100, "changeType": "gone" },
    { "label": { "id": 21, "name": "Eğlence", "colorCode": "#9C27B0", "isDeleted": false }, "previousAmount": 1600, "currentAmount": 1200, "delta": -400, "deltaPercent": -25, "changeType": "decreased" }
  ],
  "otherLabels": { "count": 4, "previousAmount": 2100, "currentAmount": 2350, "delta": 250 },
  "multiLabelAdjustment": 50,
  "drivers": [
    { "labelId": 12, "transactions": [ { "id": 10233, "name": "Migros", "amount": 1450, "transactionDate": "2026-11-09T00:00:00" } ] },
    { "labelId": 14, "transactions": [ { "id": 10190, "name": "Benzin", "amount": 2100, "transactionDate": "2026-11-04T00:00:00" } ] },
    { "labelId": 18, "transactions": [ { "id": 10301, "name": "Otobüs bileti", "amount": 900, "transactionDate": "2026-11-14T00:00:00" } ] }
  ],
  "income": { "previousAmount": 85000, "currentAmount": 85000, "delta": 0 },
  "net":    { "previousAmount": 70200, "currentAmount": 67000, "delta": -3200 },
  "unlabeledExpenseCount": 3
}
```

Köprü kontrolü: `14.800 + (1.800 + 1.100 + 900 − 500 − 400) + 250 + 50 = 18.000`.

- Enum benzeri alanlar (`compareTo`, `changeType`) **string** döner; değer kümesi genişleyebilir, istemci bilinmeyeni `unchanged` gibi ele alır.
- Veri yoksa (iki dönemde de gider yok) `items: []`, toplamlar 0; 200 döner.
- Sunucu cache'i: 15 dakika, mevcut rapor endpoint'leriyle aynı kalıp. Anahtar: `DotBoil:ButceYonet:Report:SpendingChange:{period}-{periodStartDay}-{compareTo}-{currencyId}-{topN}:{userId}`. Kısmi dönemde anahtar tarih içerdiği için gün değişince yenilenir.

### 7.3 Hatalar

| Durum | HTTP |
|---|---|
| `currencyId` eksik/≤ 0, `period` biçimi, gelecek dönem, `periodStartDay`, `compareTo`, `topN` geçersiz | 400 |
| Para birimi yok | 404 (`NotFoundException(Currency)`) |

---

## 8. Eklenecek ve değişecek dosyalar

| Dosya | Durum |
|---|---|
| `Application/Features/SpendingChangeReports/GetSpendingChangeReport/GetSpendingChangeReportQuery.cs` | Yeni; `ToString()` cache anahtarı mevcut rapor query'leri gibi |
| `.../GetSpendingChangeReportQueryValidator.cs` | Yeni |
| `.../GetSpendingChangeReportQueryHandler.cs` | Yeni |
| `Application/Shared/SpendingChangePeriodResolver.cs` | Yeni, saf |
| `Application/Shared/SpendingChangeBuilder.cs` | Yeni, saf |
| `Application/Shared/Dtos/SpendingChangeReportDto.cs` | Yeni |
| `Api/Controllers/ReportsController.cs` | `[HttpGet("spending-change")]` |

Migration, job, lokalizasyon veya bildirim değişikliği **yok**.

---

## 9. Tasarım kararları ve gerekçeleri

| Karar | Gerekçe | Alternatif ve neden seçilmedi |
|---|---|---|
| Yeni endpoint | `category-spending`'in önceki dönem tanımını değiştirmek mevcut istemcilerin gösterdiği rakamları değiştirir | Mevcut endpoint'i genişletmek: davranış değişikliği ve parametre karmaşası |
| Kısmi dönemde "aynı gün sayısı" | Ayın 18'inde tüm Ekim'le kıyaslamak her zaman "daha az harcadın" der | Tam dönemle kıyas: ay ortasında anlamsız |
| `currencyId` zorunlu | Farklı para birimlerini toplamak yanlış sonuç verir | Varsayılan para birimi seçmek: istemci zaten seçili para birimini biliyor |
| `IBudgetSpendingCalculator` kullanımı | Bütçe ekranı ve bütçe önerisiyle aynı rakamlar | Ayrı sorgu: tanım kayması riski |
| `multiLabelAdjustment` | Şelale toplamı doğru kapanmazsa kullanıcı rakamlara güvenmez | Çok etiketli işlemi ilk etiketine yazmak: hangi etiketin "ilk" olduğu anlamlı değil |
| Silinmiş etiketler dahil | Geçmiş harcamaları raporlarda duruyor; çıkarılırsa köprü kapanmaz | Gizlemek: toplamlarla tutarsızlık |
| `drivers` sadece ilk 3 etiket | "Neden?" sorusu artışlar için soruluyor; maliyet sınırlı | Tüm etiketler: yanıt büyür, ekranda kullanılmaz |

---

## 10. Test planı

### 10.1 `SpendingChangePeriodResolver`

| Senaryo | Beklenen |
|---|---|
| Bugün 18 Kas, `period` yok | 1–18 Kas vs 1–18 Eki, `isPartial`, `n = 18` |
| `period=2026-10` | 1–31 Eki vs 1–30 Eyl, tam |
| `period=2026-03` (31 gün) vs Şubat (28) | Şubat'ın tamamı |
| Bugün 31 Mart, kısmi `n = 31`, karşılaştırma Şubat | Şubat'ın 28 günü |
| `periodStartDay=15`, bugün 18 Kas | 15–18 Kas vs 15–18 Eki |
| `periodStartDay=15`, bugün 10 Kas | 15 Eki–10 Kas (`n = 27`) vs 15 Eyl–11 Eki (Eylül 30 gün olduğu için bitiş bir gün kayar) |
| `samePeriodLastYear`, `period=2024-02` (artık yıl) | 1–29 Şub 2024 vs 1–28 Şub 2023 |
| `threeMonthAverage`, kısmi 18 gün | Üç dönemin her birinin ilk 18 günü |
| Gelecek `period` | Validator hatası |

### 10.2 `SpendingChangeBuilder`

- Bölüm 7.2 örneği: köprü 18.000'de kapanıyor, `multiLabelAdjustment = 50`.
- Çok etiketli işlem yok: düzeltme 0.
- Sadece önceki dönemde harcanan etiket `gone`, sadece şimdikinde `new`.
- `previous = 0` → `deltaPercent = null`.
- `topN = 2`: kalan etiketler ve `unchanged` kalemler `otherLabels`'da; köprü yine kapanıyor.
- Sıralama eşitliğinde `currentAmount` azalan.

### 10.3 Handler

- Silinmiş etiketin geçmiş harcaması `isDeleted: true` ile listede.
- Başka para birimindeki giderler sonuca girmiyor.
- `drivers` en çok artan 3 etiket için en büyük 3'er işlem; silinmiş işlem yok.
- `unlabeledExpenseCount` şimdiki dönemdeki etiketsiz gider adedi.
- Market'in `currentAmount`'u, aynı dönem için Market bütçesinin `spentAmount`'uyla aynı.

---

## 11. Bilinen sınırlamalar ve açık sorular

**Sınırlamalar:**

| Sınırlama | Not |
|---|---|
| Etiketsiz giderler analize girmiyor | Rapor tablolarının tanımı; `unlabeledExpenseCount` ile bildirilir |
| Alt kategori yok | Etiket hiyerarşisi gelirse kalemler gruplanabilir |
| Kur çevirisi yok | Para birimi başına ayrı analiz |
| `category-spending`'in önceki dönemi takvim ayına uymuyor | Bu feature kapsamında düzeltilmiyor; ayrı bir karar gerekir (bir sonraki maddeye bakın) |

**Açık sorular:**

- [ ] `category-spending`'in önceki dönem hesabı (aynı gün sayısı geriye) takvim ayına çevrilsin mi? Çevrilirse mevcut ekranlardaki "önceki dönem" rakamları değişir.
- [ ] Aylık özet maili/bildirimi ("Ekim'de Eylül'e göre 2.300 ₺ daha az harcadın") bu endpoint üzerine kurulsun mu? Finansal sağlık skoru bildirimiyle birleştirilebilir.
- [ ] Gelir tarafı için de etiket bazında köprü gerekli mi?

---

## 12. Uygulama notları

| Konu | Uygulama |
|---|---|
| Saf sınıfların yeri | `Application/SpendingChange/` altında (`SpendingChangePeriodResolver`, `SpendingChangeBuilder`), `Application/Shared` yerine. Yeni rapor feature'larıyla (FinancialHealth, ReportConsistency) aynı düzen |
| `period` ve `periodStartDay` | `period=YYYY-MM` o ayın `periodStartDay`'inde başlayan dönemdir. Başlangıcı bugünden sonraysa "gelecek" sayılır (400). Örneğin bugün 7 Aralık ve `periodStartDay=15` iken `period=2026-12` 400 döner; bu dönem `2026-11`'dir |
| `period` yokken | Bugünü içeren dönem, `BudgetPeriodCalculator.GetPeriod` ile |
| Kısmi dönem | Karşılaştırmanın her dönemi `başlangıç + n − 1`'de kesilir, kendi dönem sonunu aşmaz |
| `threeMonthAverage` | Etiket, toplam ve gelir tutarları 3 dönemin toplamı / 3, 2 ondalık (`AwayFromZero`). `comparison` en eski dönemin başı – en yeni dönemin sonu |
| Etiket listesi | Aralıktaki (karşılaştırmanın başı – şimdiki dönemin sonu) gider satırı olan etiketler. Her iki dönemde de 0 olan etiket (ör. yalnızca 3 ay ortalamasının aralar arasındaki günlerinde harcaması olan) atlanır |
| `unchanged` | `\|delta\| < 0,01`. Listeye girmez, `otherLabels`'a eklenir |
| `multiLabelAdjustment` | `\|değer\| < 0,01` ise 0 döner |
| `drivers` | En çok artan 3 etiket (`increased`/`new`, `delta` azalan; eşitlikte `currentAmount`). Etiket listede olmasa da (ör. `topN` küçükken) hesaplanır. İşlem tarihi şimdiki dönemde, silinmemiş işlem ve silinmemiş etiket bağı. Eşit tutarda yeni tarih önce |
| `unlabeledExpenseCount` | Şimdiki dönemde, **seçili para birimindeki** silinmemiş, `IsMatched = false` gider adedi |
| Cache | 15 dk, `ReportCache` sürümlü anahtar (işlem değişince geçersiz olur). Anahtar `...:{period\|current}-{periodStartDay}-{compareTo}-{currencyId}-{topN}-{bugün yyyyMMdd}:{userId}`; tarih her zaman eklenir |
| Para birimi | Silinmemiş `Currency` aranır; yoksa `NotFoundException(Currency)` → 404 |

**Doğrulama:** Bölüm 10.1 ve 10.2 senaryolarının tamamı saf sınıflarda (bölüm 7.2 örneği: köprü 18.000'de kapanıyor, düzeltme 50). Handler geçici bir MySQL 8 üzerinde denendi: çok etiketli işlemde düzeltme −200 ve köprü kapanıyor, silinmiş etiket `gone` + `isDeleted`, başka para birimi ve başka kullanıcı hariç, `drivers` sırası ve silinmiş işlemin dışlanması, etiketsiz adet, gelir/net, Market tutarının bütçe hesaplayıcısıyla aynı olması, `samePeriodLastYear` (veri yok, yüzde `null`), `threeMonthAverage` (633,33), varsayılan kısmi dönem, veri olmayan para birimi, 404 ve validator kuralları. Gerçek veriyle ve çalışan API üzerinde denenmedi.
