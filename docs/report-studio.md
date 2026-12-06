# Rapor Stüdyosu (Faz 1): Backend Geliştirme Dokümanı

| | |
|---|---|
| **Branch** | `feature/report-studio` (açılacak) |
| **Tarih** | 18.11.2026 |
| **Kapsam** | Kullanıcının kendi raporunu tanımlayıp çalıştırabildiği, kaydedebildiği ve CSV olarak dışa aktarabildiği sorgu motoru; hazır şablonlar |
| **Durum** | Tasarım. Kod yazılmadı |
| **İlgili doküman** | Web entegrasyonu için [`report-studio-web-integration.md`](./report-studio-web-integration.md) |

---

## İçindekiler

1. [Özet](#1-özet)
2. [Ürün kararları](#2-ürün-kararları)
3. [Temel tasarım fikri](#3-temel-tasarım-fikri)
4. [Katalog: boyutlar, ölçüler, filtreler](#4-katalog-boyutlar-ölçüler-filtreler)
5. [Rapor tanımı (JSON şeması)](#5-rapor-tanımı-json-şeması)
6. [Etiket semantiği](#6-etiket-semantiği)
7. [Sorgu motoru](#7-sorgu-motoru)
8. [Veri modeli](#8-veri-modeli)
9. [API](#9-api)
10. [Şablonlar](#10-şablonlar)
11. [CSV dışa aktarma](#11-csv-dışa-aktarma)
12. [Sınırlar ve performans](#12-sınırlar-ve-performans)
13. [Eklenecek ve değişecek dosyalar](#13-eklenecek-ve-değişecek-dosyalar)
14. [Tasarım kararları ve gerekçeleri](#14-tasarım-kararları-ve-gerekçeleri)
15. [Test planı](#15-test-planı)
16. [Sonraki fazlar ve açık sorular](#16-sonraki-fazlar-ve-açık-sorular)

---

## 1. Özet

Kullanıcı hazır raporların dışında kendi sorularını sorabilecek: *"Son 6 ayda Ev ve Market etiketli harcamalarım ay ay nasıl değişti?"*, *"Hafta sonu mu hafta içi mi daha çok harcıyorum?"*, *"En çok para bıraktığım 10 yer neresi?"*

- Rapor, sunucudaki sabit bir **katalogdan** seçilen ölçü, boyut, filtre ve tarih aralığından oluşan bir **JSON tanımıdır**. Ham SQL yoktur.
- Sunucu tanımı doğrular, kullanıcının işlemleri üzerinde çalıştırır ve grafiğe hazır bir tablo döner.
- Tanımlar kaydedilebilir, şablonlardan başlatılabilir ve CSV olarak dışa aktarılabilir.
- **Tamamen ücretsiz.** Plan kısıtı yok.

---

## 2. Ürün kararları

| Konu | Karar |
|---|---|
| Plan | Ücretsiz; `PlanFeatures`'a ekleme yok |
| Kaydedilmiş rapor sınırı | Kullanıcı başına 50 (kötüye kullanım koruması, ürün kısıtı değil) |
| Etiket filtresi | Seçilen etiketlerden **herhangi birini** taşıyan işlem tam tutarla raporlanır; birden fazla seçili etiketi taşıyan işlem **bir kez** sayılır ([bölüm 6](#6-etiket-semantiği)) |
| Etiket boyutu | İşlem, taşıdığı her etiketin grubunda tam tutarla görünür; genel toplam tekrarsız verilir |
| Para birimi | Tek para birimi, tanımda zorunlu. Kur çevirisi yok |
| Etiketsiz işlemler | Varsayılan **hariç** (diğer ekranlarla aynı); filtreyle dahil edilebilir |
| Görselleştirme | Çizgi, çubuk, yığılı çubuk, pasta, tablo |
| Karşılaştırma (önceki dönem vb.) | Faz 2 |
| Panolar, ana ekrana sabitleme | Faz 2 |
| Rapor oluşturma | Web; görüntüleme web ve mobil (aynı API) |

---

## 3. Temel tasarım fikri

> **Rapor stüdyosu rapor tablolarından değil, doğrudan işlem tablosundan okur.**

| | Rapor tabloları | İşlem tablosu |
|---|---|---|
| Etiketsiz işlem | Yok | Var |
| İşlem adı (yer/satıcı) | Yok | Var |
| Haftanın günü, ISO hafta | Günlük bucket'tan türetilebilir | Var |
| Hedef | Yok | `GoalId` |
| Senkron sapması | Etkilenir | Etkilenmez |
| Hız | Çok hızlı | Kullanıcı başına yılda birkaç bin satır: yeterince hızlı |

Bir kullanıcının veri hacmi küçük olduğu için sorgu iki adımda çalışır: **filtreler SQL'de** uygulanır ve hafif bir satır listesi belleğe alınır, **gruplama ve hesaplama bellekte** yapılır. Bu, etiket çoğaltma, hafta/haftanın günü gruplaması ve "Diğer" kovası gibi kuralların EF çevirisiyle uğraşmadan, test edilebilir saf kodla yazılmasını sağlar.

Rapor tabloları ile işlem tablosu arasında sapma varsa stüdyo ile hazır ekranlar farklı rakam gösterebilir. Bu yüzden [rapor tutarlılık kontrolünün](./report-consistency-check.md) stüdyodan önce veya birlikte yayına alınması önerilir.

---

## 4. Katalog: boyutlar, ölçüler, filtreler

Katalog kodda sabittir ve `GET /api/reports/studio/catalog` ile istemciye verilir; istemci arayüzü bu listeden kurar.

### 4.1 Boyutlar

Bir raporda **0–2** boyut olabilir.

| Kod | Ad | Değer | Not |
|---|---|---|---|
| `date` | Tarih | Grain'e göre kova başlangıcı | `grain`: `day`, `week` (ISO, Pazartesi), `month`, `quarter`, `year`. Boş kovalar **0 ile doldurulur** (sürekli eksen) |
| `weekday` | Haftanın günü | 1–7 (ISO, 1 = Pazartesi) | 7 değerin hepsi döner |
| `label` | Etiket | `UserLabelId` | Çoğaltma kuralı [bölüm 6](#6-etiket-semantiği). Etiketsiz dahilse `null` = "Etiketsiz" |
| `transactionType` | İşlem tipi | `Income`, `Expense`, `Saving` | |
| `payee` | Yer / açıklama | Normalize edilmiş işlem adı | Görünen ad: grubun en sık orijinal adı |
| `goal` | Hedef | `GoalId` | Sadece hedefe bağlı işlemler; diğerleri `null` |
| `labeled` | Etiket durumu | `true` / `false` | Etiketsiz dahil edildiğinde anlamlı |

`date` ve `weekday` aynı raporda birlikte kullanılamaz. Aynı boyut iki kez seçilemez.

### 4.2 Ölçüler

Bir raporda **1–3** ölçü olabilir.

| Kod | Ad | Formül |
|---|---|---|
| `sum` | Toplam tutar | `Σ Amount` |
| `count` | İşlem sayısı | Tekrarsız işlem adedi |
| `avg` | Ortalama işlem | `sum / count` |
| `max` | En büyük işlem | `max(Amount)` |
| `min` | En küçük işlem | `min(Amount)` |
| `activeDays` | İşlem olan gün sayısı | Tekrarsız `TransactionDate` günü |

Tüm tutarlar 2 ondalık, `MidpointRounding.AwayFromZero`.

### 4.3 Filtreler

| Kod | Tip | Zorunlu | Not |
|---|---|---|---|
| `currencyId` | int | Evet | |
| `transactionTypes` | int[] | Hayır | Boşsa `Income` + `Expense` (birikim hariç; hedef raporlarında açıkça seçilir) |
| `labelIds` | int[] | Hayır | Kullanıcının etiketleri ve sistem etiketleri (`UserId = null`). Eşleşme: **herhangi biri** |
| `excludeLabelIds` | int[] | Hayır | Bu etiketlerden **herhangi birini** taşıyan işlem hariç |
| `includeUnlabeled` | bool | Hayır | Varsayılan `false`. `labelIds` doluysa anlamsızdır ve yok sayılır |
| `goalIds` | int[] | Hayır | |
| `payeeContains` | string | Hayır | Normalize edilmiş adda arar, en fazla 64 karakter |
| `amountMin`, `amountMax` | decimal | Hayır | İşlem tutarı aralığı (dahil) |

### 4.4 Tarih aralığı

| Tür | Değerler |
|---|---|
| `relative` | `last7Days`, `last30Days`, `thisMonth`, `lastMonth`, `last3Months`, `last6Months`, `last12Months`, `thisYear`, `lastYear` |
| `absolute` | `from`, `to` (`YYYY-MM-DD`, dahil) |

- Göreli aralıklar **her çalıştırmada** yeniden çözülür (kaydedilmiş "Bu ay" raporu Aralık'ta Aralık'ı gösterir). `last3Months` = içinde bulunulan ay dahil son 3 takvim ayı.
- En geniş aralık 5 yıl.
- Tarih mevcut handler'larla aynı şekilde sunucu saatine (`DateTime.Now`) göre çözülür.

---

## 5. Rapor tanımı (JSON şeması)

```json
{
  "version": 1,
  "measures": ["sum"],
  "dimensions": [
    { "code": "date", "grain": "month" },
    { "code": "label" }
  ],
  "filters": {
    "currencyId": 1,
    "transactionTypes": [1],
    "labelIds": [12, 30]
  },
  "dateRange": { "type": "relative", "value": "last6Months" },
  "sort": { "by": "dimension", "key": "date", "direction": "asc" },
  "limit": 10,
  "visualization": { "type": "stackedBar" }
}
```

| Alan | Kural |
|---|---|
| `version` | Şu an `1`. Şema değişirse eski tanımlar sunucuda yükseltilir (`DefinitionMigrator`) |
| `measures` | 1–3, tekrarsız |
| `dimensions` | 0–2, [4.1](#41-boyutlar) kuralları |
| `sort.by` | `measure` veya `dimension`; `key` seçili bir ölçü/boyut. Varsayılan: `date` varsa tarihe göre artan, yoksa ilk ölçüye göre azalan |
| `limit` | 1–50, varsayılan 10. Sadece **kategorik** boyutlara (`label`, `payee`, `goal`) uygulanır; sınırı aşan gruplar `__other__` ("Diğer") kovasında toplanır. İki boyutlu raporda ikinci boyuta uygulanır |
| `visualization.type` | `line`, `bar`, `stackedBar`, `pie`, `table` (uyumluluk [5.1](#51-görselleştirme-uyumluluğu)) |

### 5.1 Görselleştirme uyumluluğu

| Tip | Koşul |
|---|---|
| `table` | Her tanım |
| `line` | İlk boyut `date` |
| `bar` | En az 1 boyut |
| `stackedBar` | Tam 2 boyut ve tek ölçü; ölçü yalnızca `sum` veya `count` (ortalama, en büyük gibi ölçüler üst üste toplanamaz) |
| `pie` | Tam 1 kategorik boyut, tek ölçü (`sum` veya `count`) |

Uyumsuz tanım 400 döner; katalog her görselleştirmenin koşulunu da içerir ki istemci seçenekleri önceden devre dışı bırakabilsin.

---

## 6. Etiket semantiği

Örnek veri (Kasım, TRY, gider):

| İşlem | Tutar | Etiketler |
|---|---|---|
| A: Mobilya mağazası | 1.000 | Ev, Market |
| B: Migros | 400 | Market |
| C: Boya | 300 | Ev |
| D: Kafe | 150 | (etiketsiz) |

### 6.1 Filtre

| Filtre | Dahil işlemler | `sum` | `count` |
|---|---|---|---|
| `labelIds: [Ev]` | A, C | 1.300 | 2 |
| `labelIds: [Market]` | A, B | 1.400 | 2 |
| `labelIds: [Ev, Market]` | A, B, C (**A bir kez**) | 1.700 | 3 |
| `labelIds: [Ev], excludeLabelIds: [Market]` | C | 300 | 1 |
| Filtre yok | A, B, C | 1.700 | 3 |
| Filtre yok, `includeUnlabeled: true` | A, B, C, D | 1.850 | 4 |

### 6.2 Etiket boyutu

Gruplama `label` ile yapıldığında işlem **taşıdığı her etiketin** satırında tam tutarla yer alır:

| Etiket | `sum` | `count` |
|---|---|---|
| Market | 1.400 (A + B) | 2 |
| Ev | 1.300 (A + C) | 2 |
| **Toplam (`totals`)** | **1.700** | **3** |

- Satırların toplamı (2.700) genel toplamdan (1.700) büyüktür. Yanıttaki `totals` her zaman işlemleri **tekrarsız** sayar; `meta.multiLabelOverlap = true` olur ve istemci not gösterir.
- `labelIds` filtresi varken `label` boyutuyla gruplanırsa **sadece seçilen etiketlerin** satırları döner. `[Ev]` filtresi + `label` boyutu → yalnızca "Ev: 1.300". A işleminin Market tarafı gösterilmez, çünkü kullanıcı Market'i seçmedi.
- `excludeLabelIds` ile hariç tutulan işlem hiçbir satırda görünmez.
- `includeUnlabeled: true` ise etiketsiz işlemler `label = null` satırında toplanır.
- `pie` görselleştirmesinde `multiLabelOverlap = true` ise dilimler %100'ü aşan bir bütünü temsil eder. Bu durumda yanıt bir uyarı taşır (`warnings: ["PIE_OVERLAP"]`); istemci pasta yerine çubuk önerir.

### 6.3 Diğer boyutlarda

`date`, `weekday`, `transactionType`, `payee`, `goal`, `labeled` boyutlarında her işlem **tek** satıra düşer; çoğaltma yoktur.

---

## 7. Sorgu motoru

### 7.1 Akış

```mermaid
flowchart LR
    D[Tanım JSON] --> V[ReportDefinitionValidator<br/><i>katalog + uyumluluk</i>]
    V --> R[DateRangeResolver<br/><i>göreli → mutlak</i>]
    R --> L[ReportRowLoader<br/><i>SQL: filtreler + projeksiyon</i>]
    L --> A[ReportAggregator<br/><i>saf: genişletme, gruplama, ölçüler,<br/>Diğer kovası, boş kova doldurma, sıralama</i>]
    A --> S[ReportResultDto]
```

### 7.2 `ReportRowLoader` (veritabanı)

```csharp
transactions
  .Where(t => t.NotebookV2.UserId == userId && !t.IsDeleted)
  .Where(t => t.CurrencyId == f.CurrencyId)
  .Where(t => types.Contains(t.TransactionType))
  .Where(t => t.TransactionDate >= from && t.TransactionDate < toExclusive)
  .WhereIf(!f.IncludeUnlabeled && f.LabelIds is null, t => t.IsMatched)
  .WhereIf(f.LabelIds is not null, t => t.TransactionLabelsV2.Any(l => !l.IsDeleted && f.LabelIds.Contains(l.UserLabelId)))
  .WhereIf(f.ExcludeLabelIds is not null, t => !t.TransactionLabelsV2.Any(l => !l.IsDeleted && f.ExcludeLabelIds.Contains(l.UserLabelId)))
  .WhereIf(f.GoalIds is not null, t => t.GoalId != null && f.GoalIds.Contains(t.GoalId.Value))
  .WhereIf(f.AmountMin is not null, t => t.Amount >= f.AmountMin)
  .WhereIf(f.AmountMax is not null, t => t.Amount <= f.AmountMax)
  .Select(t => new ReportRow(t.Id, t.TransactionDate, t.Amount, t.TransactionType, t.Name, t.GoalId,
      t.TransactionLabelsV2.Where(l => !l.IsDeleted).Select(l => l.UserLabelId).ToList()))
  .Take(MaxRows + 1)
```

- `payeeContains` normalizasyon gerektirdiği için bellekte uygulanır.
- `MaxRows + 1` ile sınır aşımı tespit edilir ([bölüm 12](#12-sınırlar-ve-performans)).
- Etiket adları/renkleri ve hedef adları sonuçta geçen id'ler için ayrı, küçük sorgularla çekilir.

### 7.3 `ReportAggregator` (saf)

1. `payeeContains` uygula.
2. Her satır için boyut anahtarlarını üret. `label` boyutunda satır, etiketleri kadar **genişletilir** (filtrede `labelIds` varsa yalnızca kesişen etiketler kadar). Ölçüler genişletilmiş satırlar üzerinden, **grup içinde işlem id'sine göre tekrarsız** hesaplanır.
3. `totals`: genişletme **yapılmadan**, filtrelenmiş işlemler üzerinden.
4. Kategorik boyutta `limit` uygula: ilk ölçüye göre ilk N grup, kalanı `__other__`. `__other__` kovasının ölçüleri de işlemler üzerinden yeniden hesaplanır (ör. `avg` toplanmaz, yeniden bölünür).
5. `date` boyutunda aralıktaki tüm kovaları üret, boşları 0 (`max`, `min`, `avg` için `null`) ile doldur. `weekday` için 7 kova.
6. Sırala.

### 7.4 İsim normalizasyonu (`payee`)

Tekrarlayan işlem tespitindeki normalizasyon kuralının aynısı ([`recurring-detection.md` › 6.1](./recurring-detection.md#61-gruplama-ve-isim-normalizasyonu)): küçük harf (`tr-TR`), rakam ve noktalama silme, ay adlarını silme, boşluk sadeleştirme. Ortak bir `TransactionNameNormalizer` sınıfına konur; hangi feature önce yazılırsa sınıfı o oluşturur.

---

## 8. Veri modeli

### 8.1 `SavedReport` (yeni)

`Domain/Entities/SavedReport.cs`, tablo `SavedReports`

| Alan | Tip | Açıklama |
|---|---|---|
| `Id` | int | PK |
| `UserId` | int | |
| `Name` | string(128) | Zorunlu |
| `Description` | string(512)? | |
| `DefinitionJson` | string | [Bölüm 5](#5-rapor-tanımı-json-şeması) |
| `DefinitionVersion` | int | |
| `TemplateCode` | string(64)? | Şablondan oluşturulduysa |
| `LastRunAt` | datetime? | Kullanım metriği |
| `CreateTime`, `UpdateTime`, `IsDeleted`, … | — | `BaseEntity` (soft delete) |

**Index:** `(UserId, IsDeleted)`.

`DefinitionJson` kaydedilirken doğrulanır. Sonradan silinen bir etiket veya hedef tanımda kalabilir; çalıştırmada yok sayılır ve `meta.warnings`'e `MISSING_LABEL` / `MISSING_GOAL` eklenir. Rapor bozulmaz.

### 8.2 Migration

`AddSavedReports`:

- `SavedReports` tablosu ve index'i.
- `TransactionsV2` üzerine `(NotebookV2Id, TransactionDate)` bileşik index'i ([bölüm 12](#12-sınırlar-ve-performans)). Veri değişikliği yok.

---

## 9. API

Yeni controller: `ReportStudioController`, route `api/reports/studio` (mevcut `api/reports/...` altında).

| Method | Route | Açıklama |
|---|---|---|
| `GET` | `/catalog` | Boyutlar, ölçüler, filtreler, göreli aralıklar, görselleştirme koşulları |
| `GET` | `/templates` | Şablon listesi (kod + tanım) |
| `POST` | `/query` | Kaydedilmemiş bir tanımı çalıştır (önizleme) |
| `POST` | `/query/export` | Kaydedilmemiş tanımı CSV olarak indir |
| `GET` | `/saved` | Kaydedilmiş raporlar (ad, açıklama, görselleştirme tipi, güncellenme) |
| `GET` | `/saved/{id}` | Tanımıyla birlikte |
| `POST` | `/saved` | Kaydet (`name`, `description?`, `definition`, `templateCode?`) |
| `PUT` | `/saved/{id}` | Güncelle |
| `DELETE` | `/saved/{id}` | Sil (soft delete) |
| `GET` | `/saved/{id}/result` | Kaydedilmiş raporu çalıştır |
| `GET` | `/saved/{id}/export` | Kaydedilmiş raporu CSV olarak indir |

### 9.1 Sonuç (`ReportResultDto`)

```json
{
  "columns": [
    { "key": "date", "kind": "dimension", "type": "date", "grain": "month" },
    { "key": "label", "kind": "dimension", "type": "label" },
    { "key": "sum", "kind": "measure", "type": "money" }
  ],
  "rows": [
    { "date": "2026-06-01", "label": 12, "sum": 4630.00 },
    { "date": "2026-06-01", "label": 30, "sum": 2100.00 }
  ],
  "totals": { "sum": 38420.50 },
  "lookups": {
    "labels": { "12": { "name": "Market", "colorCode": "#4CAF50" }, "30": { "name": "Ev", "colorCode": "#8D6E63" } },
    "goals": {},
    "payees": {}
  },
  "meta": {
    "currency": { "id": 1, "code": "TRY", "symbol": "₺", "...": "..." },
    "from": "2026-06-01",
    "to": "2026-11-30",
    "transactionCount": 214,
    "multiLabelOverlap": true,
    "unlabeledExcludedCount": 9,
    "truncated": false,
    "warnings": []
  }
}
```

| Alan | Açıklama |
|---|---|
| `columns` | Boyutlar sonra ölçüler, tanımdaki sırayla. `type`: `date`, `weekday`, `label`, `transactionType`, `payee`, `goal`, `bool`, `money`, `number` |
| `rows` | Boyut değerleri id/kod olarak; adlar `lookups`'tan. `"__other__"` "Diğer" kovası, `null` "Etiketsiz"/"Hedefsiz" |
| `totals` | Tekrarsız işlemler üzerinden tüm ölçüler |
| `meta.unlabeledExcludedCount` | Aynı aralık ve filtrede, `includeUnlabeled = false` olduğu için dışarıda kalan etiketsiz işlem adedi (istemci "9 etiketsiz işlem dahil değil" notu için) |
| `meta.warnings` | `PIE_OVERLAP`, `MISSING_LABEL`, `MISSING_GOAL`, `TRUNCATED` |

Tutarlar JSON `number`, tarihler `YYYY-MM-DD` (saat dilimsiz takvim günü).

### 9.2 Doğrulama hataları

Tanım hataları **400** döner; `Messages` makine tarafından okunabilir kodlar içerir, böylece istemci hangi alanın hatalı olduğunu gösterebilir:

| Kod | Örnek |
|---|---|
| `REPORT.MEASURE_REQUIRED` | Ölçü yok |
| `REPORT.TOO_MANY_DIMENSIONS` | 3 boyut |
| `REPORT.UNKNOWN_DIMENSION:{code}` | Katalogda olmayan boyut |
| `REPORT.INVALID_COMBINATION:date+weekday` | |
| `REPORT.VISUALIZATION_INCOMPATIBLE:{type}` | |
| `REPORT.CURRENCY_REQUIRED` | |
| `REPORT.DATE_RANGE_TOO_WIDE` | 5 yıldan uzun |
| `REPORT.UNSUPPORTED_VERSION` | |

Diğer hatalar: kaydedilmiş rapor yok/başkasına ait → 404 (`NotFoundException`); 50 rapor sınırı → `BusinessRuleException("Kaydedilmiş rapor sınırına ulaştın.")` (mevcut altyapıda **404** döner, istemci mesajdan ayırt eder).

---

## 10. Şablonlar

Kodda sabit (`ReportTemplates.cs`); ad ve açıklama metinleri istemcide `templateCode` ile lokalize edilir. `currencyId` şablonda boştur, istemci kullanıcının varsayılan para birimiyle doldurur.

| Kod | Ad (TR) | Ölçü | Boyut | Tarih | Görsel |
|---|---|---|---|---|---|
| `MONTHLY_EXPENSE_TREND` | Aylık gider trendi | `sum` | `date:month` | `last12Months` | `line` |
| `LABEL_DISTRIBUTION` | Etiketlere göre dağılım | `sum` | `label` (limit 8) | `thisMonth` | `bar` |
| `LABEL_MONTHLY` | Etiket bazında aylık | `sum` | `date:month`, `label` (limit 6) | `last6Months` | `stackedBar` |
| `TOP_PAYEES` | En çok harcadığım yerler | `sum`, `count` | `payee` (limit 10) | `last3Months` | `bar` |
| `WEEKDAY_PATTERN` | Haftanın günlerine göre | `sum`, `count` | `weekday` | `last3Months` | `bar` |
| `INCOME_VS_EXPENSE` | Gelir ve gider | `sum` | `date:month`, `transactionType` | `last12Months` | `bar` |
| `AVERAGE_TICKET` | Ortalama işlem tutarı | `avg` | `date:month` | `last12Months` | `line` |
| `GOAL_CONTRIBUTIONS` | Hedef katkıları | `sum` | `goal` | `thisYear` | `bar` (tip filtresi: `Saving`) |

`LABEL_DISTRIBUTION` bilinçli olarak `pie` değil `bar`: çok etiketli işlemlerde pasta %100'ü aşar ([6.2](#62-etiket-boyutu)).

---

## 11. CSV dışa aktarma

Projede dosya döndüren ilk endpoint'ler bunlar olacak. Handler `byte[]` + dosya adı döner; controller `File(bytes, "text/csv; charset=utf-8", fileName)` ile yanıtlar (`BaseResponse` zarfı kullanılmaz). Hata durumları normal JSON zarfıyla döner.

| Kural | Değer |
|---|---|
| Kodlama | UTF-8, BOM'lu (Excel Türkçe karakterleri doğru açsın) |
| Ayraç | `;` (Türkçe Excel'in varsayılanı). `?delimiter=comma` ile `,` |
| Ondalık | Ayraç `;` iken `,` (`1234,50`), `,` iken `.` |
| Başlık | Kullanıcının dilinde sütun adları (`User.ActiveLanguage`) |
| Boyut değerleri | Adlar (etiket adı, ay "2026-06", gün adı) |
| Son satır | "Toplam" satırı (`totals`) |
| Dosya adı | `{rapor-adı-slug}_{from}_{to}.csv` |
| Satır sınırı | Sonuçla aynı (bölüm 12) |

---

## 12. Sınırlar ve performans

| Sınır | Değer | Aşılırsa |
|---|---|---|
| Taranan işlem | 50.000 | İlk 50.000 işlem kullanılır, `meta.truncated = true`, `TRUNCATED` uyarısı |
| Sonuç satırı | 2.000 | `day` grain + 5 yıl gibi tanımlar validator'da reddedilir (`REPORT.TOO_MANY_BUCKETS`) |
| Tarih aralığı | 5 yıl | 400 |
| Kaydedilmiş rapor | 50 / kullanıcı | `BusinessRuleException` |
| Sunucu cache'i | 5 dakika | Anahtar: kullanıcı + tanımın normalize JSON hash'i + çözülmüş tarih aralığı |
| İstek sıklığı | Kullanıcı başına dakikada 60 `/query` | 429 (önizleme debounce'u istemcide; bu sadece koruma) |

**Index:** `TransactionsV2` üzerinde bugün yalnızca tek kolonlu `NotebookV2Id`, `CurrencyId` ve `GoalId` index'leri var (model snapshot). Sorgu kullanıcının defterleri üzerinden tarih aralığıyla filtrelendiği için `AddSavedReports` migration'ı `(NotebookV2Id, TransactionDate)` bileşik index'ini de ekler. Bu index bütçe, fark analizi ve tutarlılık kontrolü gibi tarih aralıklı diğer sorgulara da yarar.

Yük tahmini: tipik kullanıcı yılda 1.000–3.000 işlem; 12 aylık bir rapor tek sorguda birkaç bin hafif satır ve bellekte milisaniyeler düzeyinde gruplama demek.

---

## 13. Eklenecek ve değişecek dosyalar

| Dosya | Durum |
|---|---|
| `Domain/Entities/SavedReport.cs` | Yeni |
| `Infrastructure/Data/EntityTypeConfiguration/SavedReportEntityTypeConfiguration.cs` | Yeni |
| `Migrations/*_AddSavedReports.cs` | Yeni |
| `Application/ReportStudio/Catalog/ReportCatalog.cs` | Yeni; boyut, ölçü, filtre, görsel koşulları |
| `Application/ReportStudio/Definitions/ReportDefinition.cs`, `ReportDefinitionValidator.cs`, `DefinitionMigrator.cs` | Yeni |
| `Application/ReportStudio/Execution/DateRangeResolver.cs` | Yeni, saf |
| `Application/ReportStudio/Execution/ReportAggregator.cs` | Yeni, saf |
| `Infrastructure/Services/ReportRowLoader.cs` | Yeni |
| `Application/ReportStudio/Export/CsvReportWriter.cs` | Yeni, saf |
| `Application/ReportStudio/Templates/ReportTemplates.cs` | Yeni |
| `Application/Shared/TransactionNameNormalizer.cs` | Yeni veya tekrarlayan işlem tespitinden |
| `Application/Features/ReportStudio/*` | Query/command/handler'lar: `GetCatalog`, `GetTemplates`, `RunQuery`, `ExportQuery`, `GetSavedReports`, `GetSavedReport`, `CreateSavedReport`, `UpdateSavedReport`, `DeleteSavedReport`, `RunSavedReport`, `ExportSavedReport` |
| `Application/Shared/Dtos/ReportStudio/*` | Yeni |
| `Api/Controllers/ReportStudioController.cs` | Yeni |
| Lokalizasyon | CSV başlıkları için yeni grup `ButceYonet.ReportStudio` (TR/EN) |

---

## 14. Tasarım kararları ve gerekçeleri

| Karar | Gerekçe | Alternatif ve neden seçilmedi |
|---|---|---|
| Beyaz listeli JSON tanımı | Güvenlik (her sorgu `UserId` ile sınırlı), performans öngörülebilir, istemci arayüzü katalogdan kurulur | Ham SQL / serbest ifade: güvenlik ve destek yükü kabul edilemez |
| İşlem tablosundan okuma | Etiketsiz işlem, işlem adı, hedef boyutları mümkün; senkron sapmalarından bağımsız | Rapor tabloları: bu boyutlar yok |
| Filtre SQL'de, gruplama bellekte | Etiket genişletme, ISO hafta, "Diğer" kovası saf kodda test edilebilir; veri hacmi küçük | Her şeyi SQL'de: dinamik `GroupBy` çevirisi kırılgan |
| Filtrede "herhangi biri", bir kez sayım | Ürün kararı: Ev de seçilse Market de seçilse işlem rapora girmeli, iki kez sayılmamalı | "Hepsi" eşleşmesi: ilk sürümde gereksiz; Faz 2'de `labelMatch: all` eklenebilir |
| Etiket boyutunda tam tutar + tekrarsız `totals` | Her etiketin satırı kullanıcının o etiket için beklediği rakamı gösterir; genel toplam yanıltmaz | Tutarı etiketlere bölmek: kullanıcı "Ev" satırında işlemin tamamını görmek istiyor |
| Göreli tarih her çalıştırmada çözülür | Kaydedilmiş "Bu ay" raporu güncel kalır | Kayıtta sabitlemek: kullanıcı her ay raporu düzenlemek zorunda kalır |
| Şablonlarda pasta yok | Çok etiketli işlemlerde pasta %100'ü aşar | Pasta: kullanıcıyı yanıltabilir |
| Ücretsiz, 50 rapor sınırı | Ürün kararı; sınır sadece kötüye kullanım için | Plan limiti: şu an istenmiyor |

---

## 15. Test planı

### 15.1 `ReportAggregator` (saf)

| Senaryo | Beklenen |
|---|---|
| [Bölüm 6](#6-etiket-semantiği) filtre tablosunun her satırı | Tablodaki `sum` / `count` |
| `label` boyutu, filtre yok | Market 1.400 / 2, Ev 1.300 / 2, `totals` 1.700 / 3, `multiLabelOverlap = true` |
| `label` boyutu, `labelIds: [Ev]` | Tek satır: Ev 1.300 |
| `label` boyutu, `includeUnlabeled` | `null` satırı 150 / 1 |
| `limit: 1` ile `label` | Market + `__other__` (Ev 1.300); `__other__` ölçüleri yeniden hesaplanmış |
| `avg` ve `__other__` | Ortalamaların ortalaması değil, işlemler üzerinden |
| `date:month`, 6 aylık aralık, 2 ayda işlem yok | 6 satır, boş aylarda `sum = 0`, `avg = null` |
| `date:week` | ISO hafta, Pazartesi başlangıç; yıl sınırında doğru (2026-W53 / 2027-W01) |
| `weekday` | 7 satır |
| `payee`: "Migros", "MIGROS 2", "migros." | Tek grup, görünen ad en sık orijinal |
| `count` ve `label` boyutu | Grup içinde tekrarsız işlem adedi |

### 15.2 Validator

- Katalogdaki her kural için geçerli/geçersiz örnek.
- `stackedBar` + `avg` → `VISUALIZATION_INCOMPATIBLE`.
- `day` grain + 5 yıl → `TOO_MANY_BUCKETS`.

### 15.3 Handler ve entegrasyon

- Başka kullanıcının işlemi hiçbir koşulda sonuçta yok (iki kullanıcı, aynı etiket id'leri).
- Sistem etiketi (`UserId = null`) filtrede kullanılabiliyor; başka kullanıcının etiket id'si sonuç döndürmüyor.
- Silinmiş işlem ve silinmiş etiket bağlantısı sonuçta yok.
- Silinmiş etiketi içeren kaydedilmiş rapor çalışıyor, `MISSING_LABEL` uyarısı var.
- Kaydedilmiş "Bu ay" raporu farklı günlerde farklı aralıkla çalışıyor.
- 51. rapor kaydı reddediliyor.
- CSV: BOM var, `;` ayraç, `1234,50` ondalık, Türkçe karakterler, toplam satırı.
- **Tutarlılık:** Etiketsiz hariç, tek etiket filtresi ve `date:month` ile stüdyo sonucu, aynı ay ve etiket için bütçe ekranındaki `spentAmount` ile aynı (rapor tablolarında sapma yoksa).

---

## 16. Sonraki fazlar ve açık sorular

**Faz 2:** panolar, ana ekrana sabitleme, karşılaştırma (`compareTo`), `labelMatch: all`, mobilde oluşturma.
**Faz 3:** bütçe/hedef/skor metrikleri, PDF dışa aktarma, salt okunur paylaşım linki.

**Açık sorular:**

- [ ] Etiketsiz giderlerin diğer ekranlara dahil edilmesi kararı (önceki dokümanlarda açık) değişirse `includeUnlabeled` varsayılanı da değişmeli mi?
- [ ] `Saving` (birikim) tipi varsayılan filtrede hariç; kullanıcılar "giderlerim" derken birikimi beklemiyor varsayımı doğru mu?
- [ ] CSV'den sonra Excel (`.xlsx`) talebi gelirse Faz 2'ye mi eklenmeli?
