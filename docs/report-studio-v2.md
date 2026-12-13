# Rapor Stüdyosu (Faz 2–3): Backend Geliştirme Dokümanı

| | |
|---|---|
| **Branch** | `feature/report-studio-v2` (Faz 1'den sonra açılacak) |
| **Tarih** | 18.11.2026 |
| **Kapsam** | Faz 1 üzerine: detaya inme, karşılaştırma, hesaplanmış ölçüler, otomatik içgörüler, gelişmiş filtreler, referans çizgileri, panolar (Faz 2); doğal dille rapor, zamanlanmış rapor e-postası, paylaşım linki (Faz 3) |
| **Durum** | Tasarım. Kod yazılmadı. [Faz 1](./report-studio.md) tamamlanmadan başlanmaz |
| **İlgili doküman** | Web entegrasyonu için [`report-studio-v2-web-integration.md`](./report-studio-v2-web-integration.md) |

---

## İçindekiler

1. [Özet ve önceliklendirme](#1-özet-ve-önceliklendirme)
2. [Tanım sürümü 2](#2-tanım-sürümü-2)
3. [Faz 2.1: Detaya inme](#3-faz-21-detaya-inme)
4. [Faz 2.2: Karşılaştırma](#4-faz-22-karşılaştırma)
5. [Faz 2.3: Hesaplanmış ölçüler](#5-faz-23-hesaplanmış-ölçüler)
6. [Faz 2.4: Otomatik içgörüler](#6-faz-24-otomatik-içgörüler)
7. [Faz 2.5: Gelişmiş filtreler](#7-faz-25-gelişmiş-filtreler)
8. [Faz 2.6: Referans çizgileri](#8-faz-26-referans-çizgileri)
9. [Faz 2.7: Panolar](#9-faz-27-panolar)
10. [Faz 3.1: Doğal dille rapor (Gemini)](#10-faz-31-doğal-dille-rapor-gemini)
11. [Faz 3.2: Zamanlanmış rapor e-postası](#11-faz-32-zamanlanmış-rapor-e-postası)
12. [Faz 3.3: Paylaşım linki](#12-faz-33-paylaşım-linki)
13. [Veri modeli özeti ve migration'lar](#13-veri-modeli-özeti-ve-migrationlar)
14. [Eklenecek ve değişecek dosyalar](#14-eklenecek-ve-değişecek-dosyalar)
15. [Test planı](#15-test-planı)
16. [Açık sorular](#16-açık-sorular)

---

## 1. Özet ve önceliklendirme

Faz 1 kullanıcının rapor **kurmasını** sağladı. Faz 2 raporları **anlamayı** (neden, neye göre, ne değişti), Faz 3 raporlara **ulaşmayı** (konuşarak sor, e-postayla al, paylaş) kolaylaştırır.

| Sıra | Özellik | Faz | Kullanıcı değeri | Backend büyüklüğü | Yeni tablo |
|---|---|---|---|---|---|
| 1 | Detaya inme | 2.1 | "Bu çubuğun içinde ne var?" | Küçük | Yok |
| 2 | Karşılaştırma | 2.2 | "Geçen yıla göre nasılım?" | Orta | Yok |
| 3 | Otomatik içgörüler | 2.4 | Grafiği yorumlamak zorunda kalmamak | Küçük | Yok |
| 4 | Hesaplanmış ölçüler | 2.3 | Pay, kümülatif, hareketli ortalama | Küçük | Yok |
| 5 | Gelişmiş filtreler | 2.5 | "Hem Ev hem Market olanlar" | Küçük | Yok |
| 6 | Referans çizgileri | 2.6 | Bütçe limitini grafikte görmek | Küçük | Yok |
| 7 | Panolar | 2.7 | Birden fazla raporu tek ekranda, ana ekranda | Orta | 2 |
| 8 | Doğal dille rapor | 3.1 | Rapor kurmayı bilmeyen kullanıcı | Orta | 1 (kullanım sayacı) |
| 9 | Zamanlanmış e-posta | 3.2 | Uygulamayı açmadan takip | Orta | 1 |
| 10 | Paylaşım linki | 3.3 | Eş/aile ile paylaşmak | Küçük | Kolon |

Tüm özellikler **ücretsizdir** (Faz 1 kararı). Maliyeti olan tek özellik doğal dille rapordur (LLM çağrısı); kötüye kullanıma karşı günlük kullanım sınırıyla korunur.

---

## 2. Tanım sürümü 2

Faz 2–3 tanım şemasına alan ekler. `version: 2` tanımlar yeni alanları taşıyabilir; `version: 1` tanımlar `DefinitionMigrator` ile 2'ye yükseltilir (yeni alanlar varsayılanla). Kaydedilmiş raporlar okunurken yükseltilir, kaydedilirken 2 yazılır.

```json
{
  "version": 2,
  "measures": [
    { "code": "sum", "transform": "none" }
  ],
  "dimensions": [{ "code": "date", "grain": "month" }],
  "filters": {
    "currencyId": 1,
    "transactionTypes": [1],
    "labelIds": [12, 30],
    "labelMatch": "any",
    "payeeKeys": ["migros"]
  },
  "dateRange": { "type": "relative", "value": "last6Months" },
  "compareTo": "samePeriodLastYear",
  "referenceLines": [{ "type": "average" }, { "type": "budget" }],
  "visualization": { "type": "line" }
}
```

| Değişiklik | v1 | v2 |
|---|---|---|
| `measures` | `["sum"]` | `[{ "code": "sum", "transform": "none" }]`. v1 string dizisi de kabul edilir ve dönüştürülür |
| `filters.labelMatch` | Yok (her zaman `any`) | `any` / `all` |
| `filters.payeeKeys` | Yok | Normalize yer anahtarları listesi |
| `compareTo` | Yok | `none` / `previousPeriod` / `samePeriodLastYear` |
| `referenceLines` | Yok | Bölüm 8 |

İstemciye dönen katalog (`GET /catalog`) `version: 2` olur ve yeni alanların seçeneklerini ve koşullarını içerir.

---

## 3. Faz 2.1: Detaya inme

Kullanıcı grafikteki bir noktaya, çubuğa veya tablo satırına tıklayınca o değeri oluşturan işlemleri görür.

### 3.1 Endpoint

```http
POST /api/reports/studio/query/transactions
{
  "definition": { ... },
  "cell": { "date": "2026-06-01", "label": 12 },
  "page": 1,
  "pageSize": 20,
  "sort": "amountDesc"
}
```

| Alan | Kural |
|---|---|
| `definition` | Raporun tanımı (kaydedilmiş rapor için de istemci tanımı gönderir; pano override'ları uygulanmış haliyle) |
| `cell` | Tanımdaki her boyut için bir değer; sonuçtaki `rows` elemanının boyut alanlarıyla aynı biçim. Boş `{}` = tüm rapor (totals) |
| `page`, `pageSize` | 1+, 1–50 |
| `sort` | `amountDesc` (varsayılan), `amountAsc`, `dateDesc`, `dateAsc` |

Kaydedilmiş rapor kısayolu: `POST /api/reports/studio/saved/{id}/transactions` (gövde: `cell`, sayfalama).

### 3.2 Davranış

- Tanımdaki filtreler ve çözülmüş tarih aralığı aynen uygulanır.
- Her boyut değeri ek filtreye çevrilir: `date` → kovanın başı–sonu, `weekday` → gün, `label` → **o etiketi taşıyan** işlemler (tam tutar; Faz 1 etiket kuralı), `payee` → normalize anahtar eşitliği, `goal` / `transactionType` / `labeled` → eşitlik. `null` değerler "etiketsiz", "hedefsiz" anlamındadır.
- `"__other__"` hücresi: sunucu raporu yeniden çalıştırıp ilk N grubu belirler ve **bunların dışındaki** grupların işlemlerini döner.
- Hücre değeri raporla çelişirse (ör. sonuçta olmayan bir etiket) boş liste döner, hata değil.

### 3.3 Yanıt

```json
{
  "items": [
    { "id": 10233, "name": "Migros", "amount": 1450, "transactionDate": "2026-06-09",
      "transactionType": 1, "labels": [ { "id": 12, "name": "Market", "colorCode": "#4CAF50" } ], "goalId": null }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 37,
  "cellTotals": { "sum": 4630.00, "count": 37 }
}
```

`cellTotals`, hücrenin rapordaki değeriyle aynı olmalıdır (tutarlılık testi, bölüm 15). Sayfalama mevcut DotBoil pagination'ına bağlanmaz; liste bellekteki satırlardan kesilir (Faz 1 satır yükleyicisi yeniden kullanılır).

---

## 4. Faz 2.2: Karşılaştırma

### 4.1 Karşılaştırma aralığı

| `compareTo` | Karşılaştırma aralığı |
|---|---|
| `previousPeriod` | Göreli aralıklarda takvime göre bir önceki eş aralık (`last6Months` → ondan önceki 6 ay; `thisMonth` → geçen ay). Mutlak aralıkta aynı uzunlukta hemen önceki aralık |
| `samePeriodLastYear` | Aynı aralığın bir yıl öncesi |

Aralık **devam eden bir dönemi** içeriyorsa (ör. `thisMonth`, `thisYear`) karşılaştırma aralığı da **aynı gün sayısıyla** kesilir; kural fark analizindeki resolver'la aynıdır ve o sınıf ortaklaştırılır ([`spending-change-analysis.md` › 4](./spending-change-analysis.md#4-dönemlerin-belirlenmesi)).

### 4.2 Satırların eşleştirilmesi

- **`date` boyutu varsa:** Kovalar **sırayla** eşleşir (karşılaştırmanın 1. kovası ↔ şimdikinin 1. kovası). Haziran 2026 ↔ Haziran 2025 gibi.
- **Kategorik boyutlarda:** Aynı anahtar eşleşir (Market ↔ Market). Sadece bir tarafta olan grup diğer tarafta 0 kabul edilir.
- `limit` ve "Diğer" kovası **şimdiki dönemin** sıralamasıyla belirlenir; karşılaştırma tarafında aynı gruplar kullanılır.

### 4.3 Yanıt eklentisi

Her ölçü için üç ek kolon:

| Kolon | İçerik |
|---|---|
| `{ölçü}__prev` | Karşılaştırma değeri |
| `{ölçü}__delta` | `şimdiki − önceki` |
| `{ölçü}__deltaPct` | `önceki > 0` ise yüzde (2 ondalık), değilse `null` |

```json
"columns": [
  { "key": "date", "kind": "dimension", "type": "date", "grain": "month" },
  { "key": "sum", "kind": "measure", "type": "money" },
  { "key": "sum__prev", "kind": "comparison", "of": "sum", "type": "money" },
  { "key": "sum__delta", "kind": "comparison", "of": "sum", "type": "money" },
  { "key": "sum__deltaPct", "kind": "comparison", "of": "sum", "type": "percent" }
],
"rows": [
  { "date": "2026-06-01", "sum": 13200, "sum__prev": 11800, "sum__delta": 1400, "sum__deltaPct": 11.86, "__prevDate": "2025-06-01" }
],
"totals": { "sum": 82400, "sum__prev": 76100, "sum__delta": 6300, "sum__deltaPct": 8.28 },
"meta": { "comparisonFrom": "2025-06-01", "comparisonTo": "2025-11-30", "...": "..." }
```

`date` boyutunda her satır karşılaştırma kovasının başlangıcını `__prevDate` alanında taşır (tooltip için).

### 4.4 Kısıtlar

- `compareTo` ile en fazla **2 ölçü** (kolon sayısı patlamasın).
- `pie` görselleştirmesiyle kullanılamaz (`REPORT.VISUALIZATION_INCOMPATIBLE:pie`).
- `transform` `cumulative` veya `movingAverage3` olan ölçüyle kullanılabilir; dönüşüm her iki tarafa ayrı uygulanır.
- Sorgu maliyeti iki katıdır; satır yükleyici iki aralığı **tek sorguda** (birleşik aralık) çeker, bellekte ayırır.

---

## 5. Faz 2.3: Hesaplanmış ölçüler

Her ölçüye bir `transform` uygulanabilir. Dönüşümler gruplamadan **sonra**, `ReportAggregator` içinde uygulanır.

| `transform` | Formül | Koşul | Kolon tipi |
|---|---|---|---|
| `none` | — | — | Ölçünün tipi |
| `share` | Değer / ilgili toplam × 100. 1 boyutta toplam = `totals`; 2 boyutta toplam = **birinci boyut kovasının** tekrarsız toplamı | Ölçü `sum` veya `count`; en az 1 boyut | `percent` |
| `cumulative` | Tarih sırasıyla birikimli toplam | İlk boyut `date`; ölçü `sum` veya `count` | Ölçünün tipi |
| `movingAverage3` | Kendisi ve önceki 2 kovanın ortalaması; ilk 2 kovada `null` | İlk boyut `date` | Ölçünün tipi |
| `perDay` | Değer / kovadaki gün sayısı. Devam eden kovada geçen gün sayısı | `date` boyutu; ölçü `sum` veya `count` | Ölçünün tipi |

**Çok etiketli işlemler ve `share`:** Etiket boyutunda payların toplamı %100'ü aşabilir, çünkü toplam tekrarsızdır ama etiket satırları tam tutar taşır. `meta.multiLabelOverlap = true` iken yanıt `warnings`'e `SHARE_OVERLAP` ekler; istemci "Paylar toplamı %100'ü aşabilir" notunu gösterir. Bu, Faz 1 etiket kararının doğal sonucudur.

Aynı ölçü farklı dönüşümlerle iki kez seçilebilir (`sum` + `sum:cumulative`). Kolon anahtarı `{ölçü}` (none) veya `{ölçü}:{transform}` olur.

---

## 6. Faz 2.4: Otomatik içgörüler

Her sonuçla birlikte en fazla **3** kısa içgörü döner. LLM kullanılmaz; kurallar deterministiktir ve `ReportInsightBuilder` (saf) sınıfındadır. Sunucu kod ve sayı döner, metin istemcide lokalize edilir.

| Kod | Koşul | Parametreler | Örnek metin |
|---|---|---|---|
| `PEAK` | `date` boyutu, ≥ 3 kova, en yüksek kova ortalamanın ≥ %25 üstünde | `bucket`, `value`, `aboveAvgPct` | "En yüksek ay Ağustos: 52.000 ₺, ortalamanın %38 üstünde." |
| `TREND` | `date` boyutu, ≥ 4 kova, doğrusal eğim anlamlı (R² ≥ 0,5) | `direction`, `pctPerBucket` | "Harcaman her ay ortalama %4 artıyor." |
| `TOP_SHARE` | Tek kategorik boyut, ilk grubun payı ≥ %40 | `key`, `sharePct` | "Market toplamın %46'sını oluşturuyor." |
| `CONCENTRATION` | `payee` boyutu, ilk 3 grup toplamın ≥ %50'si | `count`, `sharePct` | "Harcamanın yarısından fazlası 3 yerde." |
| `WEEKEND` | `weekday` boyutu, hafta sonu payı ≥ %40 | `sharePct` | "Harcamanın %44'ü hafta sonu." |
| `COMPARE_UP` / `COMPARE_DOWN` | `compareTo` var, \|toplam fark\| ≥ %10 | `deltaPct`, `topKey`, `topDelta` | "Geçen yıla göre %8 fazla; en çok Market arttı (+1.400 ₺)." |
| `NEW_GROUP` | `compareTo` var, önceki dönemde 0 olan grup ilk 5'te | `key`, `value` | "Seyahat bu dönem ilk kez listede: 4.200 ₺." |

Öncelik tablodaki sırayladır; aynı anda en fazla 3 tanesi döner. Sadece birinci ölçü (`transform: none`) üzerinden hesaplanır.

```json
"insights": [
  { "code": "PEAK", "params": { "bucket": "2026-08-01", "value": 52000, "aboveAvgPct": 38 } },
  { "code": "TREND", "params": { "direction": "up", "pctPerBucket": 4.1 } }
]
```

---

## 7. Faz 2.5: Gelişmiş filtreler

| Filtre | Açıklama |
|---|---|
| `labelMatch: "all"` | İşlem seçilen etiketlerin **hepsini** taşımalı ("Hem Ev hem Market"). Varsayılan `any` (Faz 1 davranışı) |
| `payeeKeys` | Normalize yer anahtarları listesi (`["migros","a101"]`). Detaya inme ve grafikten filtre ekleme için. `payeeContains` ile birlikte kullanılabilir (ikisi de sağlanmalı) |
| `amountMin` / `amountMax` | Faz 1'deki gibi |

`labelMatch: "all"` ve `label` boyutu birlikte kullanıldığında satırlar yine yalnızca seçilen etiketlerdir (Faz 1 kuralı) ve her satır aynı işlem kümesini gösterir; yanıt `warnings`'e `ALL_MATCH_SAME_ROWS` ekler.

Yer önerisi için yardımcı endpoint:

```http
GET /api/reports/studio/payees?q=mig&currencyId=1&limit=10
→ [ { "key": "migros", "displayName": "Migros", "count": 84 } ]
```

Son 12 ayın işlemlerinden, normalize anahtara göre gruplanmış, işlem sayısına göre sıralı.

---

## 8. Faz 2.6: Referans çizgileri

Grafiğe yatay referans çizgileri eklenir. Sunucu değeri hesaplar, istemci çizer.

| `type` | Değer | Koşul |
|---|---|---|
| `average` | Birinci ölçünün kovalar üzerinden ortalaması | En az 1 boyut |
| `budget` | İlgili bütçenin **bugünkü** limiti | Ölçü `sum` (`transform: none` veya `perDay`), `date` boyutu `month` grain, tip filtresi yalnızca `Expense`, ve: etiket filtresi **tek etiket** ise o etiketin bütçesi; etiket filtresi yoksa genel bütçe. Bütçe yoksa çizgi dönmez |
| `target` | Kullanıcının girdiği sabit değer (`value`) | En az 1 boyut |

```json
"referenceLines": [
  { "type": "average", "value": 13733.33 },
  { "type": "budget", "value": 5000, "budgetId": 7, "labelId": 12 }
]
```

- `perDay` dönüşümünde bütçe çizgisi günlük limite çevrilir (limit / dönemdeki gün).
- Bütçenin `periodStartDay`'i 1 değilse ay kovalarıyla hizalanmaz; yanıt `warnings`'e `BUDGET_PERIOD_MISALIGNED` ekler (çizgi yine döner).
- Limit geçmişi tutulmadığı için tüm aylar için bugünkü limit kullanılır (bütçe altyapısının bilinen sınırlaması).

---

## 9. Faz 2.7: Panolar

### 9.1 Kavram

Pano, kaydedilmiş raporlardan oluşan bir ızgaradır. Kullanıcının bir **ana panosu** olabilir; web ve mobil ana ekranında gösterilir.

### 9.2 Veri modeli

**`Dashboard`** (`Dashboards`)

| Alan | Tip | Açıklama |
|---|---|---|
| `Id`, `UserId` | int | |
| `Name` | string(128) | |
| `IsHome` | bool | Kullanıcı başına en fazla bir `true` (filtered unique index) |
| `DateRangeOverrideJson` | string? | Doluysa tüm bileşenlerin `dateRange`'i bununla değiştirilir |
| `CurrencyIdOverride` | int? | Doluysa tüm bileşenlerin `currencyId`'si |
| `CreateTime`, `UpdateTime`, `IsDeleted` | | `BaseEntity` |

**`DashboardWidget`** (`DashboardWidgets`)

| Alan | Tip | Açıklama |
|---|---|---|
| `Id`, `DashboardId` | int | |
| `SavedReportId` | int | FK, `NoAction` |
| `X`, `Y`, `W`, `H` | int | 12 kolonlu ızgara; `W` 3–12, `H` 2–8 |
| `TitleOverride` | string(128)? | |
| `VisualizationOverride` | string? | Aynı rapor farklı panoda farklı görünebilsin |
| `SortOrder` | int | Mobil sıralama (ızgara yerine liste) |

**Sınırlar:** Kullanıcı başına 10 pano, pano başına 12 bileşen.

### 9.3 Endpoint'ler

| Method | Route | Açıklama |
|---|---|---|
| `GET` | `/dashboards` | Liste |
| `GET` | `/dashboards/home` | Ana pano (yoksa `null`) |
| `GET` | `/dashboards/{id}` | Pano + bileşenler (tanımlar dahil) |
| `POST` | `/dashboards` | Oluştur |
| `PUT` | `/dashboards/{id}` | Ad, override'lar, `isHome`, **tüm bileşen düzeni** (tek çağrıda) |
| `DELETE` | `/dashboards/{id}` | Sil |
| `GET` | `/dashboards/{id}/results` | Tüm bileşenlerin sonuçları tek yanıtta |

`PUT` bileşen listesini bütün olarak alır (ekle/çıkar/taşı tek işlemde); `id`'si olmayan bileşen yeni kabul edilir, listede olmayan silinir.

### 9.4 Toplu sonuç

```json
{
  "dashboardId": 3,
  "results": [
    { "widgetId": 11, "status": "ok", "result": { "...": "ReportResult" } },
    { "widgetId": 12, "status": "error", "errorCode": "REPORT.MISSING_REPORT" }
  ]
}
```

- Bileşenler **paralel** çalıştırılır (her biri kendi scope'u/DbContext'i; en fazla 4 eşzamanlı) ve Faz 1'in 5 dakikalık sonuç cache'ini kullanır.
- Bir bileşenin hatası diğerlerini etkilemez.
- Override'lar tanıma uygulanır, sonra doğrulanır. Override sonrası uyumsuz hale gelen bileşen (ör. `day` grain + 5 yıllık override) `error` döner.

### 9.5 Kaydedilmiş rapor silinirse

- `GET /saved` listesindeki her rapora `usedInDashboards` (sayı) eklenir; istemci silmeden önce uyarır.
- Silme işlemi rapora bağlı bileşenleri de siler (aynı transaction) ve yanıtta `removedWidgetCount` döner.

---

## 10. Faz 3.1: Doğal dille rapor (Gemini)

> **Güncelleme (09.12.2026):** Sağlayıcı seçimi, açma/kapama, ayarlar ve rıza artık ortak AI altyapısından gelir. Gemini'ye özel kısımlar (10.2 konfigürasyonu, 10.3 şemalı yanıt modu, 10.4 ayrı onay türü) yerine [`ai-infrastructure.md` › 25](./ai-infrastructure.md#25-doğal-dille-rapor) geçerlidir. Akış, ara tanım, etiket eşleme, endpoint ve kalite takibi bu bölümde anlatıldığı gibi kalır.

Kullanıcı *"Son 6 ayda markete ve eve ne kadar harcadım, aylık göster"* yazar; sunucu bunu bir rapor tanımına çevirir ve **önizleme** olarak döner. Kullanıcı oluşturucuda görür, düzeltir, kaydeder. Otomatik kayıt yoktur.

### 10.1 Akış

```mermaid
sequenceDiagram
    participant U as İstemci
    participant API as ReportStudio API
    participant LLM as Gemini API
    participant V as Validator + Resolver

    U->>API: POST /query/interpret { text }
    API->>API: Onay, günlük sınır, metin uzunluğu kontrolü
    API->>LLM: Sistem talimatı + katalog şeması + bugünün tarihi + soru (JSON şemalı çıktı)
    LLM-->>API: Ara tanım (etiket/yer ADLARIYLA)
    API->>V: Adları kullanıcının etiketlerine/yerlerine eşle, v2 doğrulayıcıdan geçir
    V-->>API: Tanım + eşleşmeyen ifadeler
    API->>API: Tanımı çalıştır (önizleme)
    API-->>U: { definition, result, unresolved, notes }
```

### 10.2 Sağlayıcıdan bağımsız arayüz

```csharp
public interface IReportQueryInterpreter
{
    Task<InterpretedQuery> InterpretAsync(InterpretRequest request, CancellationToken ct);
}

public record InterpretRequest(string Text, string Language, DateOnly Today, string CatalogJsonSchema);

public record InterpretedQuery(
    IntermediateDefinition Definition,   // labelIds yerine labelNames, payeeKeys yerine payeeTerms
    IReadOnlyList<string> Notes);        // modelin varsayımları ("Para birimi belirtilmedi, varsayılan kullanıldı")
```

İlk uygulama: `GeminiReportQueryInterpreter`. Sağlayıcı ve model konfigürasyondan seçilir; ileride başka sağlayıcıya geçmek tek sınıf değişikliğidir.

```json
"ReportStudio": {
  "Interpreter": {
    "Provider": "Gemini",
    "Model": "<gemini model adı>",
    "TimeoutSeconds": 10,
    "DailyLimitPerUser": 20,
    "MaxTextLength": 300
  }
}
```

API anahtarı `appsettings.json`'a değil secret store'a (ortam değişkeni / mevcut gizli yapılandırma) konur.

### 10.3 Gemini çağrısı

- **Yapılandırılmış çıktı:** Gemini'nin JSON şemalı yanıt modu kullanılır (yanıt MIME türü JSON + yanıt şeması). Şema, v2 tanımının **ara biçimidir**: `labelIds` yerine `labelNames: string[]`, `payeeKeys` yerine `payeeTerms: string[]`, `currencyId` yerine `currencyCode: string?`. Böylece model hiçbir id görmez ve üretemez.
- **Sistem talimatı** (sabit, versiyonlu, kodda): katalogdaki boyut/ölçü/görselleştirme kodları ve anlamları, göreli tarih değerleri, Faz 1 etiket kuralı, "emin olmadığın alanı boş bırak ve `notes`'a yaz" talimatı, Türkçe ve İngilizce örnek soru → tanım çiftleri (8–10 adet).
- **Kullanıcı mesajı:** sadece bugünün tarihi ve kullanıcının sorusu.
- **Sıcaklık/çeşitlilik** en düşük değerde; aynı soru aynı tanımı üretmeli.
- Kesin SDK kullanımı ve şema alanlarının adları Gemini'nin güncel dokümantasyonundan alınmalı; bu doküman yalnızca sözleşmeyi tanımlar.

### 10.4 Gizlilik ve güvenlik

| Konu | Karar |
|---|---|
| Gönderilen veri | **Sadece soru metni** ve sabit katalog. Etiket adları, işlemler, tutarlar, kullanıcı kimliği gönderilmez |
| Etiket eşleme | Sunucuda: modelin döndürdüğü `labelNames` kullanıcının etiketleriyle (sistem etiketleri dahil) `tr-TR` normalize edilip eşleştirilir: tam eşleşme → içerme → Levenshtein ≤ 2. Eşleşmeyenler `unresolved` olarak döner |
| Prompt injection | Model çıktısı yalnızca şemaya uyan bir ara tanımdır; doğrulayıcıdan geçmeyen tanım reddedilir. En kötü durumda kullanıcının **kendi verisi** üzerinde geçerli bir rapor oluşur. Model hiçbir veritabanı erişimine veya araca sahip değildir |
| Açık rıza (KVKK) | Soru metni yurt dışındaki bir hizmet sağlayıcıya gönderildiği için ilk kullanımda ayrı bir onay alınır. `scripts/consents/` altındaki onay altyapısına yeni bir onay türü eklenir (`AI_REPORT_ASSISTANT`). Onay yoksa endpoint `REPORT.AI_CONSENT_REQUIRED` döner |
| Hizmet koşulları | Gemini API'nin kullanılacak katmanındaki veri kullanım koşulları (girdilerin model eğitimi için kullanılıp kullanılmadığı) yayından önce kontrol edilmeli; ücretli katman ile ücretsiz katmanın koşulları farklı olabilir |
| Loglama | Soru metni uygulama loglarına yazılmaz. Kalite takibi için `ReportInterpretLog` tablosunda 30 gün tutulur (bölüm 10.6), sonra silinir |

### 10.5 Endpoint

```http
POST /api/reports/studio/query/interpret
{ "text": "son 6 ayda markete ve eve ne kadar harcadım aylık göster", "currencyId": 1 }
```

```json
{
  "definition": { "version": 2, "measures": [{ "code": "sum", "transform": "none" }],
    "dimensions": [{ "code": "date", "grain": "month" }],
    "filters": { "currencyId": 1, "transactionTypes": [1], "labelIds": [12, 30], "labelMatch": "any" },
    "dateRange": { "type": "relative", "value": "last6Months" }, "compareTo": "none",
    "visualization": { "type": "line" } },
  "result": { "...": "ReportResult" },
  "unresolved": [],
  "notes": ["LABELS_MATCHED:market→Market,ev→Ev"],
  "remainingToday": 17
}
```

| Durum | Yanıt |
|---|---|
| Model geçerli tanım üretemedi / zaman aşımı / sağlayıcı hatası | 200, `definition: null`, `errorCode: "INTERPRET_FAILED"`. İstemci oluşturucuyu boş açar |
| Bazı etiketler eşleşmedi | 200, tanım eşleşenlerle, `unresolved: ["bahçe"]` |
| Günlük sınır | 429 + `REPORT.AI_DAILY_LIMIT` |
| Onay yok | 400 + `REPORT.AI_CONSENT_REQUIRED` |
| Metin boş / 300 karakterden uzun | 400 |

`currencyId` istemciden gelir (kullanıcının seçili para birimi); model yalnızca metinde açıkça başka bir para birimi geçerse `currencyCode` döner.

### 10.6 Kalite takibi

**`ReportInterpretLog`** (`ReportInterpretLogs`): `UserId`, `Text`, `Language`, `ProviderModel`, `PromptVersion`, `Succeeded`, `UnresolvedCount`, `LatencyMs`, `CreatedAt`, `Feedback` (`null` / `up` / `down`). Günlük sınır bu tablodan sayılır. 30 günden eski kayıtlar gece silinir.

İstemci önizlemede 👍/👎 gösterir: `POST /query/interpret/{logId}/feedback { "value": "down" }`. 👎 alan sorular sistem talimatındaki örneklerin iyileştirilmesi için kullanılır (sadece ekip içinde, 30 gün içinde).

---

## 11. Faz 3.2: Zamanlanmış rapor e-postası

Kullanıcı kaydedilmiş bir rapora "her pazartesi" veya "her ayın 1'i" e-posta aboneliği kurar.

### 11.1 Veri modeli

**`ReportSubscription`** (`ReportSubscriptions`)

| Alan | Tip | Açıklama |
|---|---|---|
| `Id`, `UserId`, `SavedReportId` | int | Rapor silinirse abonelik de silinir |
| `Frequency` | `Weekly = 1`, `Monthly = 2` | |
| `DayOfWeek` | int? | 1–7 (haftalık) |
| `DayOfMonth` | int? | 1–28 (aylık) |
| `IncludeCsv` | bool | |
| `IsActive` | bool | |
| `NextRunAt`, `LastSentAt` | datetime | |
| `UnsubscribeToken` | string | E-postadaki tek tıkla iptal linki |

Sınır: kullanıcı başına 5 abonelik.

### 11.2 Job

`ReportSubscriptionJob`: saatte bir, `NextRunAt <= now` ve `IsActive` olanları 08:00–09:00 (TR) penceresinde işler.

1. Raporu çalıştırır (göreli tarih o an çözülür: "Geçen ay" aylık abonelikte biten ayı verir).
2. Mevcut lokalize mail şablonu altyapısıyla (`MailTemplates`, Razor) e-posta üretir: rapor adı, tarih aralığı, içgörüler (bölüm 6), ilk 10 satırlık tablo, toplam satırı, "Uygulamada aç" linki. Grafik e-postaya **gömülmez** (sunucu tarafı görsel üretimi yok).
3. `IncludeCsv` ise Faz 1 CSV'si ek olarak eklenir.
4. Kullanıcının e-posta bildirim tercihi (`UserNotificationPreference`, mail kanalı) kapalıysa gönderilmez, `NextRunAt` ilerletilir.
5. `LastSentAt`, `NextRunAt` güncellenir. Hata loglanır, bir sonraki turda tekrar denenir (en fazla 3 kez, sonra o dönem atlanır).

### 11.3 Endpoint'ler

| Method | Route |
|---|---|
| `GET` | `/saved/{id}/subscriptions` |
| `POST` | `/saved/{id}/subscriptions` |
| `PUT` | `/subscriptions/{id}` |
| `DELETE` | `/subscriptions/{id}` |
| `POST` | `/subscriptions/unsubscribe/{token}` (anonim). E-postadaki link web uygulamasının `/reports/unsubscribe/{token}` sayfasını açar; sayfa bu endpoint'i çağırıp sonucu gösterir. Api projesinde view olmadığı için HTML sunucuda üretilmez |

Lokalizasyon: `ButceYonet.Mail` grubuna `ReportSubscription.*` anahtarları ve içgörü metinleri (e-postada sunucu metni gerekir; istemcideki içgörü metinleriyle aynı tutulmalı).

---

## 12. Faz 3.3: Paylaşım linki

Kaydedilmiş bir raporun salt okunur, anonim görüntülenebilen bir linki. Wrapped'daki paylaşım modeliyle aynı ilkeler ([`wrapped.md` › 5.2](./wrapped.md#52-paylaşım-ve-gizlilik)).

- `SavedReport`'a kolonlar: `ShareToken` (22 karakter base64url, unique, null = paylaşılmadı), `ShareHideAmounts` (bool, varsayılan `true`), `ShareHidePayees` (bool, varsayılan `true`), `SharedAt`.
- `POST /saved/{id}/share { hideAmounts, hidePayees }` → `{ token, url }`; `DELETE /saved/{id}/share` → linki iptal eder (token silinir).
- `GET /api/reports/studio/shared/{token}` (anonim, IP başına rate limit):
  - Raporu **sahibinin** verisiyle çalıştırır, sonucu döner.
  - `hideAmounts`: `money` kolonları her sütunun en büyük değerine göre **0–100 endeksine** çevrilir, `totals` ve referans çizgileri çıkarılır, `type` `index` olur. Grafik şekli korunur, tutarlar görünmez.
  - `hidePayees`: `payee` boyutu varsa adlar "Yer 1", "Yer 2" olur; `payeeKeys` filtresi yanıtta görünmez.
  - Etiket adları ve renkleri görünür (paylaşan bunu bilerek paylaşır; istemci paylaşım penceresinde söyler).
  - Tanımın kendisi dönmez; sadece sonuç ve rapor adı.
- Geçersiz/iptal edilmiş token → 404.

---

## 13. Veri modeli özeti ve migration'lar

| Migration | Faz | İçerik |
|---|---|---|
| `AddDashboards` | 2.7 | `Dashboards`, `DashboardWidgets`, `IsHome` filtered unique index |
| `AddReportInterpretLogs` | 3.1 | `ReportInterpretLogs`, `(UserId, CreatedAt)` index |
| `AddReportSubscriptions` | 3.2 | `ReportSubscriptions`, `UnsubscribeToken` unique |
| `AddSavedReportSharing` | 3.3 | `SavedReports`'a 4 kolon, `ShareToken` unique (null hariç) |

Faz 2.1–2.6 veri modeli değişikliği gerektirmez (tanım JSON'u v2).

---

## 14. Eklenecek ve değişecek dosyalar

| Alan | Dosyalar |
|---|---|
| Tanım v2 | `ReportDefinition` (v2 alanları), `DefinitionMigrator` (v1→v2), `ReportCatalog` (v2), `ReportDefinitionValidator` |
| Detaya inme | `Features/ReportStudio/QueryTransactions/*`, `ReportCellFilterBuilder` (saf) |
| Karşılaştırma | `ComparisonRangeResolver` (fark analizindeki resolver'la ortak), `ReportAggregator` karşılaştırma birleştirme |
| Dönüşümler | `ReportTransforms` (saf) |
| İçgörüler | `ReportInsightBuilder` (saf) |
| Filtreler | `ReportRowLoader` (`labelMatch: all`, `payeeKeys`), `Features/ReportStudio/GetPayees/*` |
| Referans çizgileri | `ReferenceLineResolver` (`IBudgetSpendingCalculator` gerekmez; `Budgets` tablosundan limit) |
| Panolar | Entity'ler, configuration'lar, `Features/ReportStudio/Dashboards/*`, `DashboardResultRunner` |
| Doğal dil | `IReportQueryInterpreter`, `GeminiReportQueryInterpreter`, `InterpreterPrompt` (versiyonlu sistem talimatı + örnekler), `LabelNameResolver` (saf), `ReportInterpretLog`, `Features/ReportStudio/Interpret/*`, onay türü script'i |
| Abonelik | Entity, `ReportSubscriptionJob`, `ReportSubscriptionTemplate.cshtml` + model, `Features/ReportStudio/Subscriptions/*` |
| Paylaşım | `Features/ReportStudio/Share/*`, `SharedResultMasker` (saf) |
| Controller | `ReportStudioController` (yeni action'lar), anonim action'lar için `[AllowAnonymous]` (`LandingController` örneği) |

---

## 15. Test planı

### Saf sınıflar

| Sınıf | Senaryolar |
|---|---|
| `ReportCellFilterBuilder` | Her boyut tipi; `null` hücre; `__other__`; `label` hücresinde iki etiketli işlem dahil |
| `ComparisonRangeResolver` | `last6Months` ↔ önceki 6 ay; `thisMonth` kısmi ↔ geçen ayın aynı günleri; `samePeriodLastYear` artık yıl |
| Karşılaştırma birleştirme | Sıralı kova eşleşmesi; sadece bir tarafta olan grup; "Diğer" şimdiki döneme göre |
| `ReportTransforms` | `share` 1 ve 2 boyut; `cumulative`; `movingAverage3` ilk 2 kova `null`; `perDay` devam eden kova |
| `ReportInsightBuilder` | Her kodun eşik altı/üstü; en fazla 3; öncelik sırası |
| `LabelNameResolver` | "market" → Market; "evim" → Ev (içerme); "markt" → Market (Levenshtein); "bahçe" → unresolved; sistem etiketi |
| `SharedResultMasker` | Endeks 0–100; totals ve referans çizgileri yok; yer adları maskeli |

### Entegrasyon

- **Detaya inme tutarlılığı:** Her hücre için `cellTotals` = rapordaki hücre değeri (rastgele 20 tanım üzerinde).
- Pano: bir bileşen hata verince diğerleri `ok`; override sonrası uyumsuz bileşen `error`.
- Rapor silinince bileşenler siliniyor, `removedWidgetCount` doğru.
- Doğal dil: Gemini istemcisi mock'lanarak geçersiz JSON, şemaya uymayan tanım, zaman aşımı → `INTERPRET_FAILED`; gerçek sağlayıcıyla 30 soruluk bir değerlendirme seti (TR/EN) yayından önce çalıştırılır ve başarı oranı kaydedilir.
- Onay yokken interpret 400; günlük 21. istek 429.
- Abonelik: e-posta tercihi kapalı kullanıcıya gönderilmiyor; "Geçen ay" aylık abonelikte doğru ay.
- Paylaşım: iptal sonrası 404; `hideAmounts` yanıtında hiçbir `money` değeri yok.

---

## 16. Açık sorular

- [ ] Gemini API'nin hangi katmanı kullanılacak ve o katmanın veri kullanım koşulları KVKK açık rıza metnine uygun mu?
- [ ] Doğal dil için günlük 20 sorgu sınırı uygun mu? (Özellik ücretsiz; maliyet bu sınırla kontrol ediliyor.)
- [ ] Zamanlanmış e-postada grafik görseli istenirse sunucu tarafı görsel üretimi (ör. headless render) ayrı bir altyapı işi olur; ilk sürümde tablo yeterli mi?
- [ ] Paylaşılan raporda etiket adlarının görünmesi kabul edilebilir mi, yoksa onlar da maskelensin mi?
- [ ] Panolar mobilde ana ekranın yerini mi alacak, yoksa ana ekranın altına mı eklenecek?
