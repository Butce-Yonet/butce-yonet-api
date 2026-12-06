# Rapor Stüdyosu (Faz 1): Web Entegrasyon Dokümanı

| | |
|---|---|
| **Hedef kitle** | Web (frontend) ekibi; mobil ekip için görüntüleme bölümü |
| **API sürümü** | `feature/report-studio` branch'i (açılacak) |
| **Base route** | `{API_BASE_URL}/api/reports/studio` |
| **Kimlik doğrulama** | Diğer endpoint'lerle aynı: `Authorization: Bearer <access_token>` |
| **Durum** | Tasarım. Backend henüz yazılmadı; sözleşme bu dokümana göre uygulanacak |
| **İlgili doküman** | Backend tasarımı ve hesaplama kuralları için [`report-studio.md`](./report-studio.md), ortak API kuralları için [`budget-limits-web-integration.md`](./budget-limits-web-integration.md) |

> Yanıt zarfı, PascalCase hata gövdeleri, tutar biçimlendirme ve `ApiError` yapısı bütçe dokümanıyla **aynıdır** ([bölüm 2](./budget-limits-web-integration.md#2-genel-kurallar-ve-dikkat-edilecekler), [bölüm 6](./budget-limits-web-integration.md#6-örnek-api-istemcisi)). Bu modülde kodlar (boyut, ölçü, görselleştirme) **string**, tarihler `YYYY-MM-DD` biçimindedir.

---

## İçindekiler

1. [Hızlı başlangıç](#1-hızlı-başlangıç)
2. [Kavramlar](#2-kavramlar)
3. [Etiket davranışı (kullanıcıya nasıl anlatılır)](#3-etiket-davranışı-kullanıcıya-nasıl-anlatılır)
4. [TypeScript tipleri](#4-typescript-tipleri)
5. [Endpoint referansı](#5-endpoint-referansı)
6. [Hata yönetimi](#6-hata-yönetimi)
7. [Ekran ve UX kılavuzu](#7-ekran-ve-ux-kılavuzu)
8. [Sonucu grafiğe çevirme](#8-sonucu-grafiğe-çevirme)
9. [Şablonlar](#9-şablonlar)
10. [CSV dışa aktarma](#10-csv-dışa-aktarma)
11. [Mobil: görüntüleme](#11-mobil-görüntüleme)
12. [Veri tazeliği ve cache](#12-veri-tazeliği-ve-cache)
13. [Kabul / test senaryoları](#13-kabul--test-senaryoları)

---

## 1. Hızlı başlangıç

Kullanıcı bir rapor **tanımı** oluşturur (ne ölçülecek, neye göre gruplanacak, hangi filtreler, hangi tarih aralığı, nasıl gösterilecek). Sunucu tanımı çalıştırıp grafiğe hazır bir tablo döner.

```http
# 1) Arayüzü kurmak için katalog ve şablonları al (uygulama açılışında bir kez)
GET /api/reports/studio/catalog
GET /api/reports/studio/templates

# 2) Kullanıcı tanımı değiştirdikçe önizleme
POST /api/reports/studio/query
{ "version": 1, "measures": ["sum"], "dimensions": [{ "code": "date", "grain": "month" }],
  "filters": { "currencyId": 1, "transactionTypes": [1] },
  "dateRange": { "type": "relative", "value": "last12Months" },
  "visualization": { "type": "line" } }

# 3) Kaydet
POST /api/reports/studio/saved
{ "name": "Aylık giderlerim", "definition": { ... } }

# 4) Kaydedilmiş raporu aç
GET /api/reports/studio/saved/42/result
```

Özellik **ücretsizdir**; plan kontrolü veya premium etiketi gösterilmez.

---

## 2. Kavramlar

| Kavram | Açıklama | Örnek |
|---|---|---|
| **Ölçü (measure)** | Ne hesaplanacak. 1–3 adet | Toplam tutar, işlem sayısı, ortalama |
| **Boyut (dimension)** | Neye göre gruplanacak. 0–2 adet | Ay, etiket, haftanın günü, yer |
| **Filtre** | Hangi işlemler dahil | Para birimi (zorunlu), işlem tipi, etiketler |
| **Tarih aralığı** | Göreli ("Son 6 ay") veya sabit (1 Mar – 30 Haz) | Göreli aralıklar her açılışta güncellenir |
| **Görselleştirme** | Çizgi, çubuk, yığılı çubuk, pasta, tablo | |
| **Diğer kovası** | Kategorik boyutta `limit`'i aşan gruplar tek satırda toplanır | `"__other__"` |

Katalogdaki adlar ve açıklamalar istemcide lokalize edilir; sunucu sadece kodları döner.

| Boyut kodu | TR | EN |
|---|---|---|
| `date` | Tarih | Date |
| `weekday` | Haftanın günü | Day of week |
| `label` | Etiket | Label |
| `transactionType` | İşlem tipi | Type |
| `payee` | Yer / açıklama | Payee |
| `goal` | Hedef | Goal |
| `labeled` | Etiket durumu | Labeled |

| Ölçü kodu | TR | EN |
|---|---|---|
| `sum` | Toplam tutar | Total |
| `count` | İşlem sayısı | Count |
| `avg` | Ortalama işlem | Average |
| `max` | En büyük işlem | Largest |
| `min` | En küçük işlem | Smallest |
| `activeDays` | İşlem olan gün | Active days |

---

## 3. Etiket davranışı (kullanıcıya nasıl anlatılır)

Bir işlem birden fazla etikete sahip olabilir. Örneğin "Mobilya mağazası, 1.000 ₺" hem **Ev** hem **Market** etiketli.

**Filtrede:**

- "Ev" seçilirse bu işlem rapora girer.
- "Market" seçilirse bu işlem rapora girer.
- İkisi birden seçilirse işlem **bir kez** sayılır (1.000 ₺, 2.000 ₺ değil).

**Etikete göre gruplamada:**

- İşlem hem Ev satırında hem Market satırında **1.000 ₺** olarak görünür.
- Bu yüzden satırların toplamı genel toplamdan büyük olabilir. Genel toplam her zaman yanıttaki `totals`'tır, satırların toplanmasıyla hesaplanmaz.
- Yanıtta `meta.multiLabelOverlap = true` ise tablonun/grafiğin altına not gösterin:

> *Birden fazla etiketi olan işlemler her etiketinde tam tutarıyla gösterilir. Bu yüzden etiketlerin toplamı genel toplamdan fazla olabilir. Genel toplam: 1.700 ₺.*

- Filtrede etiket seçiliyken etikete göre gruplanırsa **sadece seçilen etiketler** satır olarak gelir.

**Etiketsiz işlemler** varsayılan olarak dahil değildir (bütçe ve rapor ekranlarıyla aynı). "Etiketsiz işlemleri dahil et" seçeneği açılırsa etikete göre gruplamada "Etiketsiz" satırı oluşur.

---

## 4. TypeScript tipleri

```ts
// CurrencyDto, ApiEnvelope<T> bütçe dokümanındakiyle aynıdır.

export type DimensionCode = 'date' | 'weekday' | 'label' | 'transactionType' | 'payee' | 'goal' | 'labeled';
export type MeasureCode = 'sum' | 'count' | 'avg' | 'max' | 'min' | 'activeDays';
export type DateGrain = 'day' | 'week' | 'month' | 'quarter' | 'year';
export type RelativeRange =
  | 'last7Days' | 'last30Days' | 'thisMonth' | 'lastMonth'
  | 'last3Months' | 'last6Months' | 'last12Months' | 'thisYear' | 'lastYear';
export type VisualizationType = 'line' | 'bar' | 'stackedBar' | 'pie' | 'table';

export interface ReportDimension {
  code: DimensionCode;
  grain?: DateGrain;                 // sadece date için, zorunlu
}

export interface ReportFilters {
  currencyId: number;                // zorunlu
  transactionTypes?: number[];       // 0 Income, 1 Expense, 2 Saving. Boş = [0, 1]
  labelIds?: number[];               // herhangi biri
  excludeLabelIds?: number[];
  includeUnlabeled?: boolean;        // varsayılan false; labelIds doluysa yok sayılır
  goalIds?: number[];
  payeeContains?: string;            // en fazla 64
  amountMin?: number;
  amountMax?: number;
}

export type ReportDateRange =
  | { type: 'relative'; value: RelativeRange }
  | { type: 'absolute'; from: string; to: string };   // YYYY-MM-DD, dahil, en fazla 5 yıl

export interface ReportDefinition {
  version: 1;
  measures: MeasureCode[];           // 1-3
  dimensions: ReportDimension[];     // 0-2
  filters: ReportFilters;
  dateRange: ReportDateRange;
  sort?: { by: 'measure' | 'dimension'; key: string; direction: 'asc' | 'desc' };
  limit?: number;                    // 1-50, varsayılan 10; kategorik boyutlara uygulanır
  visualization: { type: VisualizationType };
}

// ---- Sonuç ----
export interface ReportColumn {
  key: string;                       // boyut veya ölçü kodu
  kind: 'dimension' | 'measure';
  type: 'date' | 'weekday' | 'label' | 'transactionType' | 'payee' | 'goal' | 'bool' | 'money' | 'number';
  grain?: DateGrain;
}

export type ReportCell = string | number | boolean | null;   // "__other__" = Diğer

export interface ReportResult {
  columns: ReportColumn[];
  rows: Record<string, ReportCell>[];
  totals: Partial<Record<MeasureCode, number | null>>;
  lookups: {
    labels: Record<string, { name: string; colorCode: string }>;
    goals: Record<string, { name: string }>;
    payees: Record<string, { displayName: string }>;
  };
  meta: {
    currency: CurrencyDto;
    from: string;
    to: string;
    transactionCount: number;
    multiLabelOverlap: boolean;
    unlabeledExcludedCount: number;
    truncated: boolean;
    warnings: ('PIE_OVERLAP' | 'MISSING_LABEL' | 'MISSING_GOAL' | 'TRUNCATED' | string)[];
  };
}

// ---- Kaydedilmiş rapor ----
export interface SavedReportListItem {
  id: number;
  name: string;
  description: string | null;
  visualizationType: VisualizationType;
  templateCode: string | null;
  updateTime: string;
  lastRunAt: string | null;
}

export interface SavedReport extends SavedReportListItem {
  definition: ReportDefinition;
}

export interface SaveReportRequest {
  name: string;                      // 1-128
  description?: string;              // en fazla 512
  definition: ReportDefinition;
  templateCode?: string;
}

// ---- Katalog ----
export interface ReportCatalog {
  version: number;
  dimensions: { code: DimensionCode; grains?: DateGrain[]; categorical: boolean }[];
  measures: { code: MeasureCode; type: 'money' | 'number' }[];
  relativeRanges: RelativeRange[];
  limits: { maxMeasures: number; maxDimensions: number; maxLimit: number; maxRangeYears: number; maxSavedReports: number };
  incompatibleDimensions: [DimensionCode, DimensionCode][];   // örn. [["date","weekday"]]
  visualizations: {
    type: VisualizationType;
    minDimensions: number;
    maxDimensions: number;
    maxMeasures: number;
    firstDimension?: DimensionCode;          // line → "date"
    allowedMeasures?: MeasureCode[];         // pie, stackedBar → ["sum","count"]
    categoricalOnly?: boolean;               // pie
  }[];
}
```

---

## 5. Endpoint referansı

| Method | Route | Açıklama |
|---|---|---|
| `GET` | `/catalog` | Katalog |
| `GET` | `/templates` | Şablonlar (`{ code, definition }[]`) |
| `POST` | `/query` | Tanımı çalıştır (gövde: `ReportDefinition`) → `ReportResult` |
| `POST` | `/query/export?delimiter=semicolon` | Tanımı CSV indir (gövde: `ReportDefinition`) |
| `GET` | `/saved` | `SavedReportListItem[]`, en son güncellenen önce |
| `GET` | `/saved/{id}` | `SavedReport` |
| `POST` | `/saved` | `SaveReportRequest` → `{ id }` |
| `PUT` | `/saved/{id}` | `SaveReportRequest` → `{}` |
| `DELETE` | `/saved/{id}` | `{}` |
| `GET` | `/saved/{id}/result` | `ReportResult` |
| `GET` | `/saved/{id}/export?delimiter=semicolon` | CSV |

Tam yanıt örneği backend dokümanında: [`report-studio.md` › 9.1](./report-studio.md#91-sonuç-reportresultdto).

---

## 6. Hata yönetimi

### 6.1 Tanım hataları (400)

`Messages` makine tarafından okunabilir kodlar içerir. Arayüz bu hataları **önceden engellemeli** (katalog kurallarıyla); 400 normalde sadece istemci hatasında görülür.

| Kod | Gösterilecek yer |
|---|---|
| `REPORT.MEASURE_REQUIRED` | Ölçü seçici |
| `REPORT.TOO_MANY_DIMENSIONS`, `REPORT.TOO_MANY_MEASURES` | İlgili seçici |
| `REPORT.UNKNOWN_DIMENSION:{code}` / `REPORT.UNKNOWN_MEASURE:{code}` | Genel hata (katalog güncel değil → katalogu yenile) |
| `REPORT.INVALID_COMBINATION:{a}+{b}` | Boyut seçici |
| `REPORT.VISUALIZATION_INCOMPATIBLE:{type}` | Görselleştirme seçici |
| `REPORT.CURRENCY_REQUIRED` | Para birimi filtresi |
| `REPORT.DATE_RANGE_TOO_WIDE`, `REPORT.TOO_MANY_BUCKETS` | Tarih seçici: "Bu aralık için daha büyük bir zaman birimi seç (ör. gün yerine ay)" |
| `REPORT.UNSUPPORTED_VERSION` | Genel hata |

```ts
export function parseReportErrors(e: ApiError) {
  return e.messages
    .filter(m => m.startsWith('REPORT.'))
    .map(m => { const [code, arg] = m.split(':'); return { code, arg }; });
}
```

### 6.2 Diğer hatalar

| Durum | HTTP | `Messages` | Davranış |
|---|---|---|---|
| Kaydedilmiş rapor yok / başkasına ait | 404 | `["Record Not Found"]` | Listeye dön, listeyi yenile |
| 50 rapor sınırı | 404 ⚠️ | `["Kaydedilmiş rapor sınırına ulaştın."]` | Kaydet penceresinde mesaj + "Eski raporlarından birini sil" |
| Çok sık istek | 429 | — | Önizlemeyi sessizce bir sonraki değişikliğe bırak |
| Ağ / 5xx | — | — | Önizleme alanında "Tekrar dene" |

> ⚠️ İş kuralı hataları mevcut altyapıda 404 ile döner; mesajdan ayırt edin.

---

## 7. Ekran ve UX kılavuzu

### 7.1 Sayfalar

| Sayfa | İçerik |
|---|---|
| **Raporlarım** (`/reports/studio`) | Kaydedilmiş raporlar listesi + "Yeni rapor" + şablon galerisi |
| **Rapor oluşturucu** (`/reports/studio/new`, `/reports/studio/{id}/edit`) | Solda yapılandırma paneli, sağda canlı önizleme |
| **Rapor görüntüleme** (`/reports/studio/{id}`) | Sadece sonuç; "Düzenle", "CSV indir", "Kopyala" |

### 7.2 Raporlarım

- Boş durum: *"Kendi raporlarını oluştur. Bir şablonla başlayabilirsin."* + şablon kartları.
- Liste: ad, açıklama, görselleştirme ikonu, son güncellenme.
- Kart menüsü: Aç, Düzenle, Kopyala (tanımı alıp yeni rapor olarak oluşturucuda açar), Sil (onaylı).
- 50 rapora ulaşıldıysa "Yeni rapor" butonu yerine bilgi metni.

### 7.3 Oluşturucu: yapılandırma paneli

Yukarıdan aşağıya, sade bir dille:

```
Ne görmek istiyorsun?        [Toplam tutar ▾] [+ ölçü]
Neye göre?                   [Ay ▾] [Etiket ▾] [x]
Hangi işlemler?
   Tip:        (●) Giderler  ( ) Gelirler  ( ) Hepsi  ( ) Birikimler
   Etiketler:  [Ev ×] [Market ×]  [+ etiket]
   Hariç:      [+ etiket]
   [ ] Etiketsiz işlemleri dahil et
   Para birimi: [TRY ▾]
   ▸ Daha fazla filtre (tutar aralığı, yer, hedef)
Ne zaman?                    [Son 6 ay ▾]  veya  [tarih aralığı]
Nasıl gösterilsin?           [📈] [📊] [▤] [◔] [⊞]
Kaç grup?                    [10 ▾]  (kategorik boyut varsa)
```

| Kural | Detay |
|---|---|
| Katalogdan kurulum | Seçenekler, sınırlar ve uyumsuzluklar `GET /catalog`'dan. Kodda sabit liste tutmayın |
| Uyumsuz seçenekler | Devre dışı + ipucu. Ör. "Haftanın günü" seçiliyken "Tarih" pasif; 2 boyut seçiliyken pasta pasif ("Pasta grafik tek gruplama ile çalışır") |
| Tarih boyutu | Seçilince grain seçici görünür (Gün, Hafta, Ay, Çeyrek, Yıl). Aralık uzadıkça "Gün" pasifleşir (2.000 kova sınırı) |
| Görselleştirme otomatiği | Kullanıcı görselleştirmeyi elle seçmediyse: tarih boyutu → çizgi; 2 boyut → yığılı çubuk; 1 kategorik → çubuk; boyut yok → tablo |
| İşlem tipi | Varsayılan "Giderler" (`[1]`). "Hepsi" = `[0, 1]`; birikim ayrı seçenek |
| Etiket seçimi | `GET /api/UserLabels` (sistem etiketleri dahil) |
| Para birimi | Varsayılan: kullanıcının en çok kullandığı / `rank` en küçük |

### 7.4 Canlı önizleme

- Her değişiklikte **500 ms debounce** ile `POST /query`. Önceki istek iptal edilir (`AbortController`).
- Önizleme alanı: başlıkta özet cümle ("Son 6 ayda, giderler, Ev veya Market etiketli"), grafik, altında tablo görünümüne geçiş.
- Önizleme sırasında eski sonuç soluk gösterilir; boş ekran gösterilmez.
- `meta.transactionCount = 0` → "Bu filtrelere uyan işlem yok."

### 7.5 Notlar ve uyarılar

Grafiğin altında, ilgili koşulda gösterilir:

| Koşul | Not |
|---|---|
| `meta.multiLabelOverlap` | Bölüm 3'teki çok etiket notu + genel toplam |
| `meta.unlabeledExcludedCount > 0` | "{n} etiketsiz işlem dahil değil. [Dahil et]" (filtreyi açar) |
| `warnings` içinde `PIE_OVERLAP` | "Bazı işlemler birden fazla etikette sayıldığı için pasta grafik yanıltıcı olabilir. [Çubuk grafiğe geç]" |
| `MISSING_LABEL` / `MISSING_GOAL` | "Bu rapordaki bazı etiketler/hedefler silinmiş; rapor kalanlarla gösteriliyor." |
| `truncated` | "Sonuç çok büyük olduğu için ilk 50.000 işlem kullanıldı. Tarih aralığını daraltmayı dene." |

### 7.6 Kaydetme

- "Kaydet" → ad (zorunlu, varsayılan önizleme özet cümlesi) ve açıklama.
- Düzenleme modunda "Kaydet" `PUT`, "Farklı kaydet" `POST`.
- Kaydedilmemiş değişiklik varken sayfadan çıkışta onay.

---

## 8. Sonucu grafiğe çevirme

Sonuç düz bir tablodur (`rows`). Grafik kütüphanesine göre (ör. Recharts, ECharts) dönüştürülür.

### 8.1 Değerlerin gösterimi

| Kolon `type` | Hücre değeri | Gösterim |
|---|---|---|
| `date` (`grain: month`) | `"2026-06-01"` | "Haz 2026" |
| `date` (`week`) | Haftanın Pazartesi'si | "1–7 Haz" |
| `date` (`quarter`) | Çeyreğin ilk günü | "2026 Ç2" / "Q2 2026" |
| `weekday` | 1–7 | Lokal gün adı (1 = Pazartesi; JS `getDay()` ile karıştırmayın) |
| `label` | id, `null`, `"__other__"` | `lookups.labels[id].name` + renk; `null` → "Etiketsiz"; `"__other__"` → "Diğer" |
| `payee` | normalize anahtar | `lookups.payees[key].displayName` |
| `goal` | id, `null` | `lookups.goals[id].name`; `null` → "Hedefsiz" |
| `transactionType` | 0, 1, 2 | Gelir, Gider, Birikim |
| `bool` | true/false | Etiketli / Etiketsiz |
| `money` | number | Para birimi biçimlendirme ([bütçe 8.6](./budget-limits-web-integration.md#86-tutar-biçimlendirme)) |
| `number` | number | Tam sayı |

Tarih string'lerini `new Date()` ile UTC'ye çevirip geri formatlamayın; gün kayabilir. String'den parçalayın.

### 8.2 İki boyutlu sonucu seriye çevirme

```ts
/** İlk boyut x ekseni, ikinci boyut seriler (stackedBar / çok serili çizgi). */
export function toSeries(result: ReportResult, measure: MeasureCode) {
  const [xCol, seriesCol] = result.columns.filter(c => c.kind === 'dimension');
  const xs = [...new Set(result.rows.map(r => String(r[xCol.key])))];
  const seriesKeys = [...new Set(result.rows.map(r => String(r[seriesCol.key])))];
  const data = xs.map(x => {
    const point: Record<string, number | string> = { x };
    for (const s of seriesKeys) {
      const row = result.rows.find(r => String(r[xCol.key]) === x && String(r[seriesCol.key]) === s);
      point[s] = (row?.[measure] as number) ?? 0;
    }
    return point;
  });
  return { data, seriesKeys };   // ad ve renk: lookups üzerinden
}
```

### 8.3 Görsel kurallar

- Etiket serilerinde `colorCode` kullanın; "Diğer" ve "Etiketsiz" nötr gri.
- 2 ölçü seçiliyse ve birimleri farklıysa (`money` + `number`) çift y ekseni kullanın veya tabloya düşün.
- Yığılı çubukta toplam etiketi **gösterilmez** (çok etiketli işlemlerde yanıltıcı olur); toplam `totals`'tan grafiğin üstünde ayrı yazılır.
- Pasta yalnızca `PIE_OVERLAP` uyarısı yoksa önerilmeli.
- Tablo görünümünün son satırı "Toplam" = `totals`.

---

## 9. Şablonlar

`GET /templates` şablon kodları ve tanımlarını döner. Ad ve açıklamalar istemcide:

| Kod | TR ad | TR açıklama |
|---|---|---|
| `MONTHLY_EXPENSE_TREND` | Aylık gider trendi | Son 12 ayda her ay ne kadar harcadın |
| `LABEL_DISTRIBUTION` | Etiketlere göre dağılım | Bu ay paran hangi etiketlere gitti |
| `LABEL_MONTHLY` | Etiket bazında aylık | Etiketlerin son 6 aydaki değişimi |
| `TOP_PAYEES` | En çok harcadığım yerler | Son 3 ayda en çok para bıraktığın 10 yer |
| `WEEKDAY_PATTERN` | Haftanın günlerine göre | Hangi günler daha çok harcıyorsun |
| `INCOME_VS_EXPENSE` | Gelir ve gider | Son 12 ayda gelir ve gider karşılaştırması |
| `AVERAGE_TICKET` | Ortalama işlem tutarı | İşlem başına ortalama harcaman nasıl değişti |
| `GOAL_CONTRIBUTIONS` | Hedef katkıları | Bu yıl hangi hedefe ne kadar biriktirdin |

Şablona tıklanınca oluşturucu, şablon tanımı ve kullanıcının varsayılan `currencyId`'siyle açılır (şablonda `currencyId` boştur). Kaydedilirse `templateCode` gönderilir.

---

## 10. CSV dışa aktarma

```ts
async function downloadCsv(definition: ReportDefinition, fileFallback: string) {
  const res = await fetch(`${API}/api/reports/studio/query/export?delimiter=semicolon`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    body: JSON.stringify(definition),
  });
  if (!res.ok) throw await toApiError(res);           // hata gövdesi normal JSON zarfı
  const blob = await res.blob();
  const name = /filename="?([^"]+)"?/.exec(res.headers.get('Content-Disposition') ?? '')?.[1] ?? fileFallback;
  const a = Object.assign(document.createElement('a'), { href: URL.createObjectURL(blob), download: name });
  a.click();
  URL.revokeObjectURL(a.href);
}
```

- Projedeki ilk dosya dönen endpoint; başarılı yanıt **zarfsızdır** (`text/csv`). Hata yanıtları yine JSON zarftır.
- `delimiter`: `semicolon` (varsayılan; Türkçe Excel) veya `comma`. Kullanıcı dili TR ise `semicolon` gönderin.
- Kaydedilmiş rapor için `GET /saved/{id}/export`.

---

## 11. Mobil: görüntüleme

Faz 1'de rapor **oluşturma** sadece web'de. Mobil uygulama:

- "Raporlarım" listesini (`GET /saved`) ve rapor görüntülemeyi (`GET /saved/{id}/result`) gösterir.
- Görselleştirme tipini aynen uygular; dar ekranda 2 boyutlu raporlar tablo yerine yatay kaydırılabilir grafik.
- "Düzenle" yerine: *"Raporları web'de düzenleyebilirsin."*
- CSV indirme mobilde paylaşım menüsüyle (opsiyonel).

---

## 12. Veri tazeliği ve cache

- Sunucu sonuçları **5 dakika** cache'ler (aynı tanım + aynı çözülmüş tarih aralığı).
- İstemci:

```ts
export const studioKeys = {
  catalog: ['studio', 'catalog'] as const,          // staleTime: 24 saat
  templates: ['studio', 'templates'] as const,      // staleTime: 24 saat
  saved: ['studio', 'saved'] as const,              // liste
  savedOne: (id: number) => ['studio', 'saved', id] as const,
  result: (id: number) => ['studio', 'saved', id, 'result'] as const,   // staleTime: 1 dk
};
```

- Kaydet / güncelle / sil sonrası `saved` ve ilgili `savedOne`, `result` invalidate.
- İşlem eklendikten sonra rapor görüntüleme sayfası en geç 5 dakika içinde güncel veriyi gösterir; ekstra invalidate gerekmez. Kullanıcı "Yenile" butonuyla da tetikleyebilir (aynı tanım 5 dk cache'te olduğu için "Yenile" sunucu tarafında yeni sonuç üretmeyebilir; bu kabul edilebilir).
- Önizleme (`/query`) sorguları cache'lenmez (React Query `gcTime: 0`), sadece son istek tutulur.

---

## 13. Kabul / test senaryoları

### Etiket davranışı (ürün kararı)

- [ ] Ev ve Market etiketli 1.000 ₺'lik işlem: sadece "Ev" filtresiyle raporda var
- [ ] Aynı işlem: sadece "Market" filtresiyle raporda var
- [ ] İkisi birden seçiliyken toplam 1.000 ₺ (2.000 değil), işlem sayısı 1
- [ ] Etikete göre gruplamada işlem hem Ev hem Market satırında 1.000 ₺; altta çok etiket notu ve doğru genel toplam
- [ ] "Ev" filtresi + etikete göre gruplama: sadece Ev satırı

### Oluşturucu

- [ ] Arayüz seçenekleri katalogdan geliyor; uyumsuz seçenekler pasif ve açıklamalı
- [ ] Değişiklikte 500 ms sonra tek önizleme isteği, önceki istek iptal
- [ ] Görselleştirme otomatik seçimi doğru; kullanıcı elle seçince otomatik değişmiyor
- [ ] Uzun aralıkta "Gün" grain'i pasif
- [ ] Sonuç yokken "Bu filtrelere uyan işlem yok"
- [ ] Etiketsiz uyarısındaki "Dahil et" filtreyi açıyor ve önizleme yenileniyor
- [ ] `PIE_OVERLAP` uyarısında "Çubuk grafiğe geç" çalışıyor

### Kaydetme ve liste

- [ ] Kaydet → listede görünüyor; "Farklı kaydet" yeni kayıt oluşturuyor
- [ ] 50 sınırında kaydetme mesajı (404 + mesaj) doğru gösteriliyor
- [ ] Kaydedilmiş "Bu ay" raporu bir sonraki ay yeni ayı gösteriyor
- [ ] Silinmiş etiket içeren rapor açılıyor, uyarı görünüyor
- [ ] Kopyala, tanımı yeni raporda açıyor

### Gösterim

- [ ] Haftanın günü Pazartesi'den başlıyor
- [ ] Tarih etiketleri grain'e göre doğru ve gün kayması yok
- [ ] "Diğer" ve "Etiketsiz" gri
- [ ] Tablo görünümünde son satır `totals`

### CSV

- [ ] TR kullanıcıda `;` ayraçlı, Excel'de Türkçe karakterler ve ondalıklar doğru açılıyor
- [ ] Dosya adı sunucudan geliyor
- [ ] Hata durumunda JSON hata mesajı gösteriliyor

### Mobil

- [ ] Liste ve görüntüleme çalışıyor; düzenleme yerine web yönlendirmesi
