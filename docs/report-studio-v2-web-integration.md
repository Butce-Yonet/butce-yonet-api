# Rapor Stüdyosu (Faz 2–3): Web Entegrasyon Dokümanı

| | |
|---|---|
| **Hedef kitle** | Web (frontend) ekibi; mobil ekip için pano ve görüntüleme bölümleri |
| **API sürümü** | `feature/report-studio-v2` branch'i (Faz 1'den sonra) |
| **Base route** | `{API_BASE_URL}/api/reports/studio` |
| **Durum** | Tasarım. Backend henüz yazılmadı; sözleşme bu dokümana göre uygulanacak |
| **İlgili doküman** | Faz 1 entegrasyonu için [`report-studio-web-integration.md`](./report-studio-web-integration.md) (bu doküman onun üzerine kurulur), backend için [`report-studio-v2.md`](./report-studio-v2.md) |

> Faz 1 dokümanındaki tüm kurallar (zarf, hata kodları, etiket davranışı, sonuç biçimi, cache) geçerlidir. Burada yalnızca **eklenenler** anlatılır.

---

## İçindekiler

1. [Özet](#1-özet)
2. [Tanım sürümü 2 ve tip değişiklikleri](#2-tanım-sürümü-2-ve-tip-değişiklikleri)
3. [Detaya inme](#3-detaya-inme)
4. [Karşılaştırma](#4-karşılaştırma)
5. [Hesaplanmış ölçüler](#5-hesaplanmış-ölçüler)
6. [Otomatik içgörüler](#6-otomatik-içgörüler)
7. [Gelişmiş filtreler ve grafikten filtreleme](#7-gelişmiş-filtreler-ve-grafikten-filtreleme)
8. [Referans çizgileri](#8-referans-çizgileri)
9. [Panolar](#9-panolar)
10. [Doğal dille rapor](#10-doğal-dille-rapor)
11. [Zamanlanmış rapor e-postası](#11-zamanlanmış-rapor-e-postası)
12. [Paylaşım linki](#12-paylaşım-linki)
13. [Mobilde rapor oluşturma](#13-mobilde-rapor-oluşturma)
14. [Cache anahtarları](#14-cache-anahtarları)
15. [Kabul / test senaryoları](#15-kabul--test-senaryoları)

---

## 1. Özet

| Özellik | Kullanıcı ne görür | Faz |
|---|---|---|
| Detaya inme | Grafikte bir çubuğa tıklayınca o tutarı oluşturan işlemler | 2 |
| Karşılaştırma | "Geçen yılla karşılaştır": önceki dönem kesik çizgi, fark ve yüzde | 2 |
| Hesaplanmış ölçüler | Pay (%), kümülatif toplam, 3 aylık hareketli ortalama, günlük ortalama | 2 |
| Otomatik içgörüler | Grafiğin üstünde 1–3 cümle: "En yüksek ay Ağustos…" | 2 |
| Gelişmiş filtreler | "Hepsini taşıyan" etiket eşleşmesi, yer seçimi, grafikten filtre ekleme | 2 |
| Referans çizgileri | Ortalama, bütçe limiti, kendi hedef değeri | 2 |
| Panolar | Raporlardan oluşan ızgara, ana ekran panosu | 2 |
| Doğal dille rapor | "Son 6 ayda markete ne kadar harcadım?" yaz, rapor oluşsun | 3 |
| Zamanlanmış e-posta | Raporu her hafta/ay e-postayla al | 3 |
| Paylaşım linki | Raporu tutarlar gizli şekilde paylaş | 3 |
| Mobilde oluşturma | Adım adım basit oluşturucu | 3 |

Hepsi **ücretsiz**. Doğal dille rapor günlük 20 kullanımla sınırlıdır (maliyet koruması); kullanıcıya kalan hak gösterilir.

---

## 2. Tanım sürümü 2 ve tip değişiklikleri

Kaydedilmiş raporlar sunucudan her zaman `version: 2` olarak gelir (eski kayıtlar sunucuda yükseltilir). İstemci **her zaman v2 gönderir**.

```ts
export type MeasureTransform = 'none' | 'share' | 'cumulative' | 'movingAverage3' | 'perDay';
export type CompareTo = 'none' | 'previousPeriod' | 'samePeriodLastYear';

export interface ReportMeasureV2 {
  code: MeasureCode;
  transform: MeasureTransform;     // varsayılan 'none'
}

export type ReferenceLineDef =
  | { type: 'average' }
  | { type: 'budget' }
  | { type: 'target'; value: number; label?: string };

export interface ReportFiltersV2 extends ReportFilters {
  labelMatch?: 'any' | 'all';      // varsayılan 'any'
  payeeKeys?: string[];
}

export interface ReportDefinitionV2 extends Omit<ReportDefinition, 'version' | 'measures' | 'filters'> {
  version: 2;
  measures: ReportMeasureV2[];     // 1-3
  filters: ReportFiltersV2;
  compareTo?: CompareTo;           // varsayılan 'none'
  referenceLines?: ReferenceLineDef[];
}

// ---- Sonuç eklentileri ----
export interface ReportColumnV2 extends Omit<ReportColumn, 'kind' | 'type'> {
  kind: 'dimension' | 'measure' | 'comparison';
  type: ReportColumn['type'] | 'percent' | 'index';   // index: paylaşımda maskelenmiş tutar
  of?: string;                     // comparison kolonunun ait olduğu ölçü
  transform?: MeasureTransform;
}

export interface ReportInsight {
  code: 'PEAK' | 'TREND' | 'TOP_SHARE' | 'CONCENTRATION' | 'WEEKEND' | 'COMPARE_UP' | 'COMPARE_DOWN' | 'NEW_GROUP' | string;
  params: Record<string, string | number>;
}

export interface ResolvedReferenceLine {
  type: 'average' | 'budget' | 'target';
  value: number;
  budgetId?: number;
  labelId?: number;
  label?: string;
}

export interface ReportResultV2 extends Omit<ReportResult, 'columns'> {
  columns: ReportColumnV2[];
  insights: ReportInsight[];
  referenceLines: ResolvedReferenceLine[];
  meta: ReportResult['meta'] & {
    comparisonFrom?: string;
    comparisonTo?: string;
  };
}
```

**Kolon anahtarları:**

| Kolon | Anahtar |
|---|---|
| Ölçü (`transform: none`) | `sum` |
| Dönüşümlü ölçü | `sum:cumulative` |
| Karşılaştırma | `sum__prev`, `sum__delta`, `sum__deltaPct` |
| `date` satırında karşılaştırma kovası | `__prevDate` |

Yeni uyarı kodları (`meta.warnings`): `SHARE_OVERLAP`, `ALL_MATCH_SAME_ROWS`, `BUDGET_PERIOD_MISALIGNED`. Bilinmeyen uyarılar gösterilmez.

---

## 3. Detaya inme

### 3.1 Etkileşim

- Grafikte nokta/çubuk/dilim veya tablo satırı tıklanınca sağdan bir **çekmece** (drawer) açılır.
- Başlık hücreyi anlatır: "Haziran 2026 · Market · 4.630 ₺ · 37 işlem".
- Liste: tarih, ad, etiket çipleri, tutar. Varsayılan sıralama tutara göre azalan; sıralama seçici var.
- Sayfa sonuna gelince sonraki sayfa yüklenir (sayfa başına 20).
- İşleme tıklanınca mevcut işlem detayı/düzenleme açılır. Düzenleme sonrası çekmece hemen yenilenir (detay listesi cache'lenmez). Rapor sonucu sunucuda 5 dakika cache'lendiği için grafik en geç 5 dakika içinde güncellenir; kullanıcıya "Rapor birkaç dakika içinde güncellenir" ipucu gösterilir.

### 3.2 İstek

```ts
async function fetchCellTransactions(def: ReportDefinitionV2, row: Record<string, ReportCell>, page = 1) {
  const dims = def.dimensions.map(d => d.code);
  const cell = Object.fromEntries(dims.map(k => [k, row[k] ?? null]));
  return api.post<CellTransactionsResult>('/api/reports/studio/query/transactions', {
    definition: def, cell, page, pageSize: 20, sort: 'amountDesc',
  });
}

export interface CellTransactionsResult {
  items: {
    id: number; name: string; amount: number; transactionDate: string;
    transactionType: number; labels: { id: number; name: string; colorCode: string }[]; goalId: number | null;
  }[];
  page: number;
  pageSize: number;
  totalCount: number;
  cellTotals: Partial<Record<MeasureCode, number>>;
}
```

- Toplam satırı / grafik başlığı tıklanınca `cell: {}` gönderilir (raporun tüm işlemleri).
- Pano bileşeninden açılırken **override uygulanmış** tanım gönderilmeli (pano yanıtı bunu `effectiveDefinition` olarak verir, bkz. 9.3).
- Etiket satırından açılan listede çok etiketli işlemler diğer etiketleriyle birlikte görünür; bu beklenen davranıştır.

---

## 4. Karşılaştırma

### 4.1 Oluşturucuda

"Karşılaştır" seçici: Yok / Önceki dönemle / Geçen yılla.

- Pasta seçiliyken pasif ("Karşılaştırma pasta grafikle kullanılamaz").
- En fazla 2 ölçüyle kullanılabilir; 3. ölçü seçiliyken pasif.

### 4.2 Gösterim

| Görsel | Karşılaştırma gösterimi |
|---|---|
| Çizgi | Önceki dönem aynı renkte **kesik çizgi**; tooltip'te iki değer, fark ve yüzde. Önceki dönemin tarihi `__prevDate`'ten ("Haz 2025") |
| Çubuk | Gruplu çubuk: önceki dönem açık ton, şimdiki koyu ton |
| Yığılı çubuk | Karşılaştırma yalnızca tooltip ve tabloda; grafik değişmez |
| Tablo | Her ölçü için "Önceki", "Fark", "Fark %" kolonları; fark rengi: giderde artış kırmızı, azalış yeşil (gelirde tersi) |

Başlık özeti `totals`'tan: "Geçen yılın aynı dönemine göre 6.300 ₺ fazla (+%8,3)". Devam eden dönemde "aynı günlerine göre" ifadesi eklenir (fark analizi dokümanıyla aynı kural).

`sum__deltaPct = null` → "Yeni" rozeti (önceki dönemde yoktu).

---

## 5. Hesaplanmış ölçüler

Oluşturucuda her ölçünün yanında "Göster:" seçici:

| `transform` | TR etiket | Ne zaman aktif |
|---|---|---|
| `none` | Değer | Her zaman |
| `share` | Pay (%) | `sum`/`count` ve en az 1 boyut |
| `cumulative` | Kümülatif | İlk boyut tarih, `sum`/`count` |
| `movingAverage3` | 3 dönemlik ortalama | İlk boyut tarih |
| `perDay` | Günlük ortalama | Tarih boyutu, `sum`/`count` |

- Aynı ölçü iki kez eklenebilir (ör. "Toplam" + "Toplam · 3 dönemlik ortalama"); çizgi grafikte ikincisi ince çizgiyle gösterilir.
- `percent` kolonları "%46,2" biçiminde. `share` ile etiket boyutunda `SHARE_OVERLAP` uyarısı gelirse not: *"Birden fazla etiketi olan işlemler nedeniyle paylar toplamı %100'ü aşabilir."*
- `movingAverage3` ilk iki kovada `null` → çizgi o noktalarda çizilmez.

---

## 6. Otomatik içgörüler

Grafiğin üstünde, en fazla 3 kısa satır. Sunucu kod ve parametre döner; metinler istemcide:

| Kod | TR şablon |
|---|---|
| `PEAK` | "En yüksek {bucket}: {value}, ortalamanın %{aboveAvgPct} üstünde." |
| `TREND` | `up`: "Her {grain} ortalama %{pctPerBucket} artış var." / `down`: "… azalış var." |
| `TOP_SHARE` | "{key} toplamın %{sharePct}'ini oluşturuyor." |
| `CONCENTRATION` | "Harcamanın %{sharePct}'i yalnızca {count} yerde." |
| `WEEKEND` | "Harcamanın %{sharePct}'i hafta sonu." |
| `COMPARE_UP` / `COMPARE_DOWN` | "Önceki döneme göre %{deltaPct} {fazla/az}; en çok {topKey} değişti ({topDelta})." |
| `NEW_GROUP` | "{key} bu dönem ilk kez listede: {value}." |

- `bucket` bir tarih kovası başlangıcıdır; kolonun grain'ine göre biçimlendirin ("Ağustos 2026").
- `key` boyut değeridir; adı `lookups`'tan.
- Türkçe ek uyumu için yüzdeleri ek almayan kalıplarla yazın (ör. "Market: toplamın %46'sı" yerine yukarıdaki gibi sabit ekli cümleler; gerekirse "payı %46" kalıbı).
- Bilinmeyen kod atlanır. İçgörü yoksa alan gizlenir.
- Kullanıcı içgörüleri kapatabilir (rapor başına, yerel tercih; tanıma yazılmaz).

---

## 7. Gelişmiş filtreler ve grafikten filtreleme

### 7.1 Etiket eşleşmesi

Etiket filtresinde iki veya daha fazla etiket seçilince bir seçenek belirir:

- (●) **Herhangi biri** (varsayılan): "Ev **veya** Market etiketli işlemler"
- ( ) **Hepsi**: "Hem Ev **hem** Market etiketli işlemler"

`ALL_MATCH_SAME_ROWS` uyarısı gelirse (Hepsi + etikete göre gruplama): *"'Hepsi' seçiliyken her etiket satırı aynı işlemleri gösterir."*

### 7.2 Yer seçimi

"Yer" filtresi çoklu seçimli bir arama kutusu:

```http
GET /api/reports/studio/payees?q=mig&currencyId=1&limit=10
→ [{ "key": "migros", "displayName": "Migros", "count": 84 }]
```

Seçilenler `filters.payeeKeys` olarak gönderilir; çiplerde `displayName` gösterilir. Arama 300 ms debounce.

### 7.3 Grafikten filtre ekleme

Detaya inme çekmecesinin üstünde "Bu değere filtrele" butonu: hücrenin kategorik boyut değerlerini filtreye ekler (`label` → `labelIds`, `payee` → `payeeKeys`, `goal` → `goalIds`, `transactionType` → `transactionTypes`) ve oluşturucuyu günceller. `date` hücresi tarih aralığını o kovaya daraltır (`absolute`).

---

## 8. Referans çizgileri

Oluşturucuda "Çizgi ekle" menüsü: Ortalama / Bütçe limiti / Hedef değer.

| Tip | Aktif olma koşulu (katalogdan) | Gösterim |
|---|---|---|
| Ortalama | En az 1 boyut | Gri kesik yatay çizgi, sağda "Ort. 13.733 ₺" |
| Bütçe limiti | Aylık tarih boyutu, giderler, toplam tutar, tek etiket veya etiketsiz filtre | Kırmızı kesik çizgi, "Market bütçesi 5.000 ₺". Aşan çubuklar vurgulanır |
| Hedef değer | En az 1 boyut | Kullanıcının girdiği değer ve etiket |

- Sunucu koşul sağlanmadığında bütçe çizgisini **döndürmez**; istemci "Bu rapor için uygun bir bütçe bulunamadı" ipucu gösterir.
- `BUDGET_PERIOD_MISALIGNED` uyarısında: *"Bütçen ayın {periodStartDay}'inde başlıyor; aylık kovalarla tam örtüşmeyebilir."* (`periodStartDay` bütçe API'sinden.)
- Bütçe çizgisi **bugünkü limiti** gösterir; geçmiş aylarda limit farklıydıysa yansımaz (bilinen sınırlama, tooltip'te belirtilir).

---

## 9. Panolar

### 9.1 Sayfalar

| Sayfa | İçerik |
|---|---|
| **Panolarım** (`/reports/dashboards`) | Pano listesi, "Yeni pano", ana pano rozeti |
| **Pano görünümü** (`/reports/dashboards/{id}`) | Izgara; üstte pano düzeyinde tarih ve para birimi seçicileri |
| **Düzenleme modu** | Sürükle-bırak, yeniden boyutlandırma, bileşen ekle/çıkar |
| **Ana ekran** | Ana pano varsa dashboard'un üst bölümünde ilk 4 bileşen + "Panoyu aç" |

### 9.2 Tipler

```ts
export interface DashboardWidget {
  id?: number;                    // yeni bileşende yok
  savedReportId: number;
  x: number; y: number; w: number; h: number;   // 12 kolon; w 3-12, h 2-8
  titleOverride?: string | null;
  visualizationOverride?: VisualizationType | null;
  sortOrder: number;              // mobil liste sırası
}

export interface Dashboard {
  id: number;
  name: string;
  isHome: boolean;
  dateRangeOverride: ReportDateRange | null;
  currencyIdOverride: number | null;
  widgets: (DashboardWidget & { reportName: string; definition: ReportDefinitionV2 })[];
}

export interface DashboardResults {
  dashboardId: number;
  results: (
    | { widgetId: number; status: 'ok'; result: ReportResultV2; effectiveDefinition: ReportDefinitionV2 }
    | { widgetId: number; status: 'error'; errorCode: string }
  )[];
}
```

### 9.3 Akış

```http
GET  /api/reports/studio/dashboards/3            # düzen + tanımlar
GET  /api/reports/studio/dashboards/3/results    # tüm bileşen sonuçları, tek istek
PUT  /api/reports/studio/dashboards/3            # ad, override'lar, isHome, TÜM bileşen listesi
```

- Pano açılınca iki istek **paralel** atılır; ızgara düzen gelir gelmez iskelet (skeleton) bileşenlerle çizilir, sonuçlar gelince dolar.
- Bileşen `status: 'error'` ise kart içinde hata durumu: `REPORT.MISSING_REPORT` → "Bu rapor silinmiş. [Kaldır]"; doğrulama kodları → "Pano tarih aralığı bu raporla uyumlu değil." + "Raporu aç".
- Pano düzeyinde tarih veya para birimi değişince `PUT` ile override kaydedilir ve `results` yeniden çekilir. Sunucu override'ı panodan okuduğu için ilk sürümde "sadece bu oturum için" değiştirme yoktur; her değişiklik kaydedilir.
- Düzenleme modunda değişiklikler yerelde tutulur, "Kaydet" ile tek `PUT` gider. Bileşen listesi **bütün** olarak gönderilir; listede olmayan silinir.
- Sınırlar: 10 pano, pano başına 12 bileşen (katalogdaki `limits`'ten okunur).
- `isHome: true` gönderilen pano ana pano olur; sunucu diğerini otomatik olarak `false` yapar.

### 9.4 Kaydedilmiş rapor silme

`GET /saved` her rapor için `usedInDashboards` döner. Sıfırdan büyükse silme onayında: *"Bu rapor {n} panoda kullanılıyor; panolardan da kaldırılacak."* Yanıttaki `removedWidgetCount` ile panolar sorgusu invalidate edilir.

### 9.5 Izgara kütüphanesi

Herhangi bir 12 kolonlu sürükle-bırak ızgara kütüphanesi (ör. react-grid-layout) uygundur. Sunucu yalnızca `x, y, w, h` saklar; çakışma çözümü istemcide yapılır. 768 px altında ızgara yerine `sortOrder`'a göre tek kolon liste.

---

## 10. Doğal dille rapor

### 10.1 Giriş noktası

Raporlarım sayfasının ve oluşturucunun üstünde bir arama kutusu:

```
┌─────────────────────────────────────────────────────────────┐
│ ✦  Ne görmek istiyorsun? "son 6 ayda markete ne kadar..."  │
└─────────────────────────────────────────────────────────────┘
   Örnekler: Hafta sonu mu daha çok harcıyorum? · En çok harcadığım 10 yer
   Bugün 17 hakkın kaldı
```

- Örnek sorular tıklanabilir ve kutuyu doldurur.
- En fazla 300 karakter.

### 10.2 İlk kullanım onayı

Soru metni bir yapay zekâ hizmet sağlayıcısına (Google Gemini) gönderildiği için ilk kullanımda onay penceresi gösterilir. Onay metni ve kaydı mevcut kullanıcı onayları altyapısıyla yapılır (onay türü `AI_REPORT_ASSISTANT`). Pencere şunları açıkça söylemeli:

- Sadece yazdığın soru gönderilir; işlemlerin, tutarların ve etiketlerin gönderilmez.
- Soru 30 gün saklanır ve sonra silinir.
- Onayı ayarlardan geri çekebilirsin.

Onay yoksa endpoint `400` + `REPORT.AI_CONSENT_REQUIRED` döner; istemci onay penceresini açar.

### 10.3 İstek ve yanıt

```http
POST /api/reports/studio/query/interpret
{ "text": "son 6 ayda markete ve eve ne kadar harcadım aylık göster", "currencyId": 1 }
```

```ts
export interface InterpretResponse {
  logId: number;                          // geri bildirim için
  definition: ReportDefinitionV2 | null;  // null = anlaşılamadı
  result: ReportResultV2 | null;
  unresolved: string[];                   // eşleşmeyen etiket/yer ifadeleri
  notes: string[];                        // kodlu notlar, ör. "LABELS_MATCHED:market→Market"
  errorCode?: 'INTERPRET_FAILED';
  remainingToday: number;
}
```

### 10.4 Akış ve gösterim

1. Gönderince kutunun altında "Raporun hazırlanıyor…" (tipik 2–4 sn; zaman aşımı 10 sn).
2. Başarılıysa oluşturucu **dolu olarak** açılır, önizleme yanıttaki `result`'la hemen çizilir (ek istek yok).
3. Üstte bir bilgi şeridi: *"Sorunu şöyle anladım: Son 6 ay · Giderler · Market veya Ev · Aylık"* (tanımdan istemci üretir) + 👍 / 👎.
4. `unresolved` doluysa: *"'bahçe' adında bir etiket bulamadım."* + etiket seçiciyi aç.
5. `definition: null` → *"Bunu rapora çeviremedim. Oluşturucuyla kendin kurabilirsin."* + boş oluşturucu.
6. Kullanıcı düzeltir ve normal şekilde kaydeder. **Otomatik kayıt yoktur.**

`notes` kodları kullanıcıya doğrudan gösterilmez; yalnızca bilinen kodlar şeride çevrilir (`LABELS_MATCHED`, `DEFAULT_CURRENCY`, `DEFAULT_DATE_RANGE`). Bilinmeyen kodlar yok sayılır.

### 10.5 Hatalar

| Durum | HTTP | Davranış |
|---|---|---|
| Onay yok | 400 `REPORT.AI_CONSENT_REQUIRED` | Onay penceresi |
| Günlük sınır | 429 `REPORT.AI_DAILY_LIMIT` | "Bugünkü hakkın bitti, yarın tekrar dene." Kutu pasif, oluşturucu kullanılabilir |
| Boş / çok uzun metin | 400 | Kutu altında doğrulama mesajı |
| Anlaşılamadı / sağlayıcı hatası | 200, `errorCode: INTERPRET_FAILED` | 10.4 adım 5 |

### 10.6 Geri bildirim

```http
POST /api/reports/studio/query/interpret/{logId}/feedback
{ "value": "up" }   // veya "down"
```

Bir kez gönderilir; sonra butonlar teşekkür metnine dönüşür.

---

## 11. Zamanlanmış rapor e-postası

### 11.1 Arayüz

Rapor görüntüleme sayfasında "E-postayla al" butonu → pencere:

```
Sıklık:   (●) Her hafta  [Pazartesi ▾]    ( ) Her ay  [1 ▾]
[✓] CSV dosyasını ekle
E-postalar 08:00 civarında gönderilir.
                                   [İptal] [Kaydet]
```

- Rapor başına birden fazla abonelik olabilir; toplam 5 sınırı (`limits`'ten).
- Kullanıcının e-posta bildirimleri kapalıysa pencerede uyarı: *"E-posta bildirimlerin kapalı; açmadan e-posta gönderilmez."* + ayarlar bağlantısı.
- Göreli tarih aralıkları gönderim anında çözülür; aylık abonelikte "Geçen ay" aralığı önerilir (pencerede ipucu).

### 11.2 Endpoint'ler

| Method | Route | Gövde |
|---|---|---|
| `GET` | `/saved/{id}/subscriptions` | |
| `POST` | `/saved/{id}/subscriptions` | `{ frequency: 1 \| 2, dayOfWeek?, dayOfMonth?, includeCsv }` |
| `PUT` | `/subscriptions/{id}` | aynı + `isActive` |
| `DELETE` | `/subscriptions/{id}` | |
| `POST` | `/subscriptions/unsubscribe/{token}` | anonim |

### 11.3 E-postadan iptal sayfası

E-postadaki "Aboneliği iptal et" linki web uygulamasında `/reports/unsubscribe/{token}` sayfasını açar. Sayfa **oturum gerektirmez**, açılınca `POST /subscriptions/unsubscribe/{token}` çağırır ve sonucu gösterir: *"Bu rapor için e-posta almayacaksın."* Geçersiz token → *"Bu bağlantı geçersiz veya zaten kullanılmış."*

---

## 12. Paylaşım linki

### 12.1 Paylaşma

Rapor görüntüleme sayfasında "Paylaş" → pencere:

```
[✓] Tutarları gizle (grafik şekli korunur, değerler 0–100 endeksine çevrilir)
[✓] Yer adlarını gizle
Etiket adların görünür olacak.
                     [Link oluştur]   →   https://…/r/k7Qx…   [Kopyala] [Paylaşımı kapat]
```

```http
POST   /api/reports/studio/saved/{id}/share   { "hideAmounts": true, "hidePayees": true }  → { token, url }
DELETE /api/reports/studio/saved/{id}/share
```

Ayarlar değişirse aynı `POST` tekrar çağrılır (token değişmez).

### 12.2 Public sayfa

- Web uygulamasında oturumsuz açılan `/r/{token}` sayfası `GET /api/reports/studio/shared/{token}` çağırır.
- Yanıt `{ reportName, result }`; tanım dönmez. Oluşturucu, detaya inme ve dışa aktarma **yok**.
- `type: 'index'` kolonlar "Endeks" olarak, birimsiz gösterilir; toplam satırı ve referans çizgileri gelmez.
- Maskeli yer adları ("Yer 1") olduğu gibi gösterilir.
- 404 → "Bu rapor bulunamadı veya paylaşımı kapatılmış." + uygulamayı tanıtan CTA.
- Sayfa arama motorlarına kapalı olmalı (`noindex`).

---

## 13. Mobilde rapor oluşturma

Faz 1'de mobil yalnızca görüntülüyordu. Faz 3'te adım adım basit oluşturucu:

1. **Ne?** — Toplam tutar / İşlem sayısı / Ortalama (tek ölçü)
2. **Neye göre?** — Aylara / Etiketlere / Yerlere / Haftanın günlerine / Gruplama yok (tek boyut)
3. **Hangi işlemler?** — Tip, etiketler, para birimi
4. **Ne zaman?** — Göreli aralıklar
5. **Önizleme ve kaydet** — Görselleştirme otomatik (Faz 1 kuralı), değiştirilebilir

- Aynı API ve aynı v2 tanımı kullanılır; mobilde oluşturulan rapor web'de tam oluşturucuyla düzenlenebilir.
- Web'de oluşturulmuş **2 boyutlu veya dönüşümlü** bir rapor mobilde düzenlenmek istenirse: *"Bu rapor gelişmiş ayarlar içeriyor; web'de düzenleyebilirsin."*
- Doğal dil kutusu mobilde oluşturucunun ilk ekranında yer alır; mobilde rapor kurmanın en kolay yolu odur.

---

## 14. Cache anahtarları

Faz 1 anahtarlarına ek olarak:

```ts
export const studioV2Keys = {
  cell: (defHash: string, cell: Record<string, ReportCell>) => ['studio', 'cell', defHash, cell] as const,     // staleTime 1 dk
  payees: (q: string, currencyId: number) => ['studio', 'payees', q, currencyId] as const,                     // staleTime 10 dk
  dashboards: ['studio', 'dashboards'] as const,
  dashboard: (id: number) => ['studio', 'dashboards', id] as const,
  dashboardResults: (id: number) => ['studio', 'dashboards', id, 'results'] as const,                         // staleTime 1 dk
  home: ['studio', 'dashboards', 'home'] as const,
  subscriptions: (reportId: number) => ['studio', 'saved', reportId, 'subscriptions'] as const,
};
```

| Aksiyon | Invalidate |
|---|---|
| Rapor kaydet/güncelle | `saved`, `savedOne`, `result`, **tüm `dashboardResults`** (rapor birden fazla panoda olabilir) |
| Rapor sil | `saved`, `dashboards`, tüm `dashboard` ve `dashboardResults`, `home` |
| Pano kaydet | `dashboard(id)`, `dashboardResults(id)`, `dashboards`, `home` |
| Detaya inme çekmecesinden işlem düzenle | `cell`, ilgili `result` / `dashboardResults` (sunucu sonuç cache'i en fazla 5 dk eski kalabilir; kullanıcıya "Rapor birkaç dakika içinde güncellenir" ipucu) |

`defHash`: tanımın anahtarları sıralanmış JSON'unun kısa hash'i (istemcide).

---

## 15. Kabul / test senaryoları

### Detaya inme

- [ ] Çubuğa tıklayınca çekmece açılıyor; başlıktaki toplam çubuğun değeriyle aynı
- [ ] "Diğer" çubuğu ilk N dışındaki grupların işlemlerini listeliyor
- [ ] Etiket satırından açılan listede iki etiketli işlem diğer etiketiyle görünüyor
- [ ] "Bu değere filtrele" filtreyi ekliyor ve oluşturucu güncelleniyor
- [ ] Pano bileşeninden açılınca pano override'ları uygulanmış işlemler geliyor

### Karşılaştırma ve hesaplanmış ölçüler

- [ ] Çizgide önceki dönem kesik çizgi; tooltip'te fark ve yüzde
- [ ] Pasta seçiliyken karşılaştırma pasif
- [ ] Devam eden dönemde başlıkta "aynı günlerine göre"
- [ ] Kümülatif çizgi monoton artıyor; 3 dönemlik ortalama ilk iki noktada boş
- [ ] Etiket payında `SHARE_OVERLAP` notu

### İçgörüler ve referans çizgileri

- [ ] İçgörüler doğru TR/EN metinle, en fazla 3
- [ ] Bütçe çizgisi tek etiket filtresinde görünüyor, iki etikette görünmüyor ve ipucu veriyor
- [ ] Bütçeyi aşan çubuklar vurgulanıyor

### Panolar

- [ ] Düzen ve sonuçlar paralel yükleniyor; iskelet önce görünüyor
- [ ] Bir bileşen hata verince diğerleri çalışıyor
- [ ] Pano tarih override'ı tüm bileşenlere uygulanıyor
- [ ] Ana pano dashboard'da ilk 4 bileşenle görünüyor
- [ ] Panoda kullanılan raporu silerken uyarı çıkıyor, panolar güncelleniyor
- [ ] 768 px altında tek kolon liste

### Doğal dil

- [ ] İlk kullanımda onay penceresi; onaysız istek atılmıyor
- [ ] Başarılı yanıtta oluşturucu dolu, önizleme ek istek olmadan çiziliyor
- [ ] Eşleşmeyen etiket uyarısı ve etiket seçici
- [ ] Anlaşılamayan soruda boş oluşturucu ve açıklama
- [ ] 20. sorgudan sonra kutu pasif, kalan hak 0
- [ ] 👍/👎 bir kez gönderiliyor

### E-posta ve paylaşım

- [ ] Abonelik oluşturma, düzenleme, silme; e-posta tercihi kapalıyken uyarı
- [ ] E-postadaki iptal linki oturumsuz çalışıyor
- [ ] Paylaşılan sayfada tutar, toplam ve referans çizgisi yok; yer adları maskeli
- [ ] Paylaşım kapatılınca link 404

### Mobil

- [ ] 5 adımlı oluşturucuyla rapor oluşturulup web'de açılabiliyor
- [ ] Gelişmiş rapor mobilde düzenlenmek istenince web yönlendirmesi
