# Harcama Fark Analizi: Web Entegrasyon Dokümanı

| | |
|---|---|
| **Hedef kitle** | Web (frontend) ekibi |
| **API sürümü** | `main` |
| **Base route** | `{API_BASE_URL}/api/reports/spending-change` |
| **Kimlik doğrulama** | Diğer endpoint'lerle aynı: `Authorization: Bearer <access_token>` |
| **Durum** | Uygulandı (backend ve web). Web'deki farklar için [bölüm 12](#12-web-uygulaması-notları) |
| **İlgili doküman** | Backend tasarımı için [`spending-change-analysis.md`](./spending-change-analysis.md), ortak API kuralları için [`budget-limits-web-integration.md`](./budget-limits-web-integration.md) |

> Yanıt zarfı, PascalCase hata gövdeleri, saat dilimsiz tarihler, tutar biçimlendirme ve `ApiError` yapısı bütçe dokümanıyla **aynıdır** ([bölüm 2](./budget-limits-web-integration.md#2-genel-kurallar-ve-dikkat-edilecekler), [bölüm 6](./budget-limits-web-integration.md#6-örnek-api-istemcisi)). Bu endpoint'te `compareTo` ve `changeType` **string** olarak gelir.

---

## İçindekiler

1. [Hızlı başlangıç](#1-hızlı-başlangıç)
2. [Kavramlar](#2-kavramlar)
3. [TypeScript tipleri](#3-typescript-tipleri)
4. [Endpoint referansı](#4-endpoint-referansı)
5. [Hata yönetimi](#5-hata-yönetimi)
6. [Şelale grafiği](#6-şelale-grafiği)
7. [Ekran ve UX kılavuzu](#7-ekran-ve-ux-kılavuzu)
8. [Metinler ve formatlama](#8-metinler-ve-formatlama)
9. [Veri tazeliği ve cache](#9-veri-tazeliği-ve-cache)
10. [Mevcut category-spending ekranıyla ilişkisi](#10-mevcut-category-spending-ekranıyla-ilişkisi)
11. [Kabul / test senaryoları](#11-kabul--test-senaryoları)
12. [Web uygulaması notları](#12-web-uygulaması-notları)

---

## 1. Hızlı başlangıç

```http
GET /api/reports/spending-change?currencyId=1
```

Bu tek istek, ekranın tamamı için yeterli veriyi döner:

> Bu ay geçen ayın aynı günlerine göre **3.200 ₺ fazla** harcadın.
> Market +1.800 · Ulaşım +1.100 · Seyahat +900 (yeni) · Spor −500 · Eğlence −400

Tüm hesaplamalar (dönemler, farklar, yüzdeler, sıralama) sunucudadır. İstemci yalnızca gösterir.

---

## 2. Kavramlar

| Kavram | Açıklama |
|---|---|
| **Şimdiki dönem (`current`)** | İncelenen ay (veya `periodStartDay`'e göre kesilen dönem) |
| **Karşılaştırma (`comparison`)** | Neyle kıyaslandığı: önceki dönem, geçen yılın aynı dönemi veya son 3 dönemin ortalaması |
| **Kısmi dönem (`isPartial`)** | Şimdiki dönem bugünü içeriyorsa `true`. Bu durumda karşılaştırma da **aynı gün sayısıyla** yapılır (1–18 Kasım ile 1–18 Ekim). Ekranda mutlaka belirtilmeli |
| **Köprü** | `previousTotal + etiket farkları + diğer etiketler + düzeltme = currentTotal`. Şelale grafiğinin verisi |
| **Çok etiketli işlem düzeltmesi (`multiLabelAdjustment`)** | Birden fazla etiketi olan işlemler her etiketinde tam tutarla sayıldığı için etiket farklarının toplamı toplam farktan sapabilir. Bu alan farkı kapatır. 0 ise gösterilmez |
| **Değişim tipi (`changeType`)** | `increased`, `decreased`, `new` (önceden yoktu), `gone` (bu dönem hiç yok), `unchanged` |
| **Etkenler (`drivers`)** | En çok artan 3 etiket için o artışa yol açan en büyük işlemler |

---

## 3. TypeScript tipleri

```ts
// CurrencyDto ve ApiEnvelope<T> bütçe dokümanındakiyle aynıdır.

export type CompareTo = 'previousPeriod' | 'samePeriodLastYear' | 'threeMonthAverage';
export type ChangeType = 'increased' | 'decreased' | 'new' | 'gone' | 'unchanged';

export interface DateRangeDto {
  startDate: string;          // "YYYY-MM-DDT00:00:00"
  endDate: string;            // dahil
}

export interface ChangeLabelDto {
  id: number;
  name: string;
  colorCode: string;
  isDeleted: boolean;         // silinmiş etiketin geçmiş harcaması
}

export interface SpendingChangeItemDto {
  label: ChangeLabelDto;
  previousAmount: number;
  currentAmount: number;
  delta: number;              // current - previous; negatif olabilir
  deltaPercent: number | null; // previous = 0 ise null
  changeType: ChangeType | string; // bilinmeyen değer 'unchanged' gibi ele alınır
}

export interface OtherLabelsDto {
  count: number;
  previousAmount: number;
  currentAmount: number;
  delta: number;
}

export interface DriverTransactionDto {
  id: number;
  name: string;
  amount: number;
  transactionDate: string;
}

export interface SpendingChangeDriverDto {
  labelId: number;
  transactions: DriverTransactionDto[]; // en fazla 3
}

export interface AmountChangeDto {
  previousAmount: number;
  currentAmount: number;
  delta: number;
}

export interface SpendingChangeReportDto {
  currency: CurrencyDto;
  compareTo: CompareTo;
  current: DateRangeDto;
  comparison: DateRangeDto;   // threeMonthAverage'da en eski dönemin başı – en yeninin sonu
  isPartial: boolean;
  daysCompared: number;
  previousTotal: number;
  currentTotal: number;
  totalDelta: number;
  totalDeltaPercent: number | null;
  items: SpendingChangeItemDto[];   // |delta| azalan, en fazla topN
  otherLabels: OtherLabelsDto | null;
  multiLabelAdjustment: number;
  drivers: SpendingChangeDriverDto[];
  income: AmountChangeDto;
  net: AmountChangeDto;
  unlabeledExpenseCount: number;
}

export interface SpendingChangeParams {
  currencyId: number;               // zorunlu
  period?: string;                  // "YYYY-MM", varsayılan: bu dönem
  periodStartDay?: number;          // 1-28, varsayılan 1
  compareTo?: CompareTo;            // varsayılan previousPeriod
  topN?: number;                    // 1-20, varsayılan 8
}
```

---

## 4. Endpoint referansı

```http
GET /api/reports/spending-change?currencyId=1&period=2026-11&compareTo=previousPeriod&topN=8
```

| Query | Tip | Zorunlu | Varsayılan | Kural |
|---|---|---|---|---|
| `currencyId` | number | Evet | | Mevcut para birimi |
| `period` | string | Hayır | Bugünü içeren dönem | `YYYY-MM`, gelecek olamaz |
| `periodStartDay` | number | Hayır | 1 | 1–28. Kullanıcının genel bütçesi varsa onun `periodStartDay`'ini gönderin; böylece analiz bütçe dönemiyle aynı olur |
| `compareTo` | string | Hayır | `previousPeriod` | `previousPeriod`, `samePeriodLastYear`, `threeMonthAverage` |
| `topN` | number | Hayır | 8 | 1–20. Mobil/dar ekranda 5 önerilir |

**200 OK**

```json
{
  "data": {
    "currency": { "id": 1, "code": "TRY", "name": "Türk Lirası", "symbol": "₺", "isSymbolRight": true, "rank": 1 },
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
  },
  "messages": [],
  "isSuccess": true
}
```

**Notlar:**

- `items` sırası sunucudan gelir (mutlak farka göre). Koruyun.
- `otherLabels` yoksa `null`.
- İki dönemde de gider yoksa `items: []`, toplamlar 0 (hata değil).
- `drivers` bir etiket için boş olabilir (ör. işlemler başka para birimindeyse).

---

## 5. Hata yönetimi

| Durum | HTTP | İstemci davranışı |
|---|---|---|
| Parametre hatası (gelecek ay, geçersiz `compareTo`, `currencyId` yok) | 400 | Geliştirici hatası; varsayılan parametrelerle tekrar dene |
| Para birimi bulunamadı | 404 (`["Record Not Found"]`) | Para birimi listesini yenile, ilk para birimine düş |
| Token yok / süresi dolmuş | 401 | Normal oturum akışı |
| Ağ hatası / 5xx | — | "Tekrar dene" |

---

## 6. Şelale grafiği

Köprü verisi doğrudan şelale (waterfall) grafiğine çevrilir. Çubuklar soldan sağa:

| Sıra | Çubuk | Değer | Tür |
|---|---|---|---|
| 1 | "Ekim 1–18" | `previousTotal` | Toplam (zeminden) |
| 2…k | Her `items` elemanı, API sırasıyla | `delta` | Artış (yukarı) / azalış (aşağı) |
| k+1 | "Diğer {count} etiket" | `otherLabels.delta` | `otherLabels` null veya delta 0 ise **atla** |
| k+2 | "Çok etiketli işlemler" | `multiLabelAdjustment` | \|değer\| < 0,01 ise **atla** |
| son | "Kasım 1–18" | `currentTotal` | Toplam (zeminden) |

```ts
type Bar = { key: string; label: string; start: number; end: number; kind: 'total' | 'up' | 'down' };

export function toWaterfall(r: SpendingChangeReportDto, fmtRange: (d: DateRangeDto) => string): Bar[] {
  const bars: Bar[] = [{ key: 'prev', label: fmtRange(r.comparison), start: 0, end: r.previousTotal, kind: 'total' }];
  let level = r.previousTotal;
  const step = (key: string, label: string, delta: number) => {
    if (Math.abs(delta) < 0.01) return;
    bars.push({ key, label, start: level, end: level + delta, kind: delta > 0 ? 'up' : 'down' });
    level += delta;
  };
  r.items.forEach(i => step(`l${i.label.id}`, i.label.name, i.delta));
  if (r.otherLabels) step('other', `Diğer ${r.otherLabels.count} etiket`, r.otherLabels.delta);
  step('multi', 'Çok etiketli işlemler', r.multiLabelAdjustment);
  bars.push({ key: 'cur', label: fmtRange(r.current), start: 0, end: r.currentTotal, kind: 'total' });
  return bars;
}
```

> Son `level` değeri `currentTotal`'a eşit olmalıdır (kuruş yuvarlaması dışında). Değilse veri hatasıdır; grafiği yine çizin ama bir hata loglayın.

**Görsel kurallar:**

- **Renk anlamı ters:** Giderde artış kötü, azalış iyi. Artış çubukları kırmızı tonunda, azalış yeşil tonunda; toplam çubukları nötr gri. Etiket renkleri (`colorCode`) çubukta değil, eksen etiketinin yanındaki küçük noktada kullanılır.
- Her çubuğun üstünde işaretli tutar: `+1.800 ₺`, `−500 ₺`.
- "Çok etiketli işlemler" çubuğu kesik çizgili veya açık renkli olsun; yanında bilgi ikonu ve açıklama (bölüm 8.3).
- Çok dar ekranda (< 480 px) şelale yerine **yatay sıralı liste** (bölüm 7.3) gösterilir.

---

## 7. Ekran ve UX kılavuzu

### 7.1 Nerede

| Yer | Gösterim |
|---|---|
| **Raporlar → "Ne değişti?"** sekmesi | Tam ekran: başlık, kontroller, şelale, liste, gelir/net özeti |
| **Dashboard** | Tek satırlık özet kartı: *"Bu ay geçen aya göre 3.200 ₺ fazla harcadın"* + en büyük artan etiket. Tıklanınca tam ekran |
| **Finansal sağlık skoru** | `NEGATIVE_MONTHS` önerisinin aksiyonu bu ekranı açar ([`financial-health-score-web-integration.md` › 7.3](./financial-health-score-web-integration.md#73-öneriler)) |

### 7.2 Üst kısım

```
Ne değişti?                          [Kasım 2026 ▾] [Geçen ayla ▾] [TRY ▾]

Kasım 1–18'de, Ekim'in aynı günlerine göre
3.200 ₺ fazla harcadın (+%21,6)
18.000 ₺  ←  14.800 ₺
```

| Kontrol | Seçenekler |
|---|---|
| Dönem | `history` benzeri son 12 ay; varsayılan bu ay |
| Karşılaştırma | "Geçen ayla", "Geçen yılın aynı ayıyla", "Son 3 ay ortalamasıyla" |
| Para birimi | Kullanıcının kullandığı para birimleri (`rank` sırasıyla) |

**Başlık cümlesi kuralları:**

| Durum | Cümle |
|---|---|
| `totalDelta > 0` | "{fark} fazla harcadın" |
| `totalDelta < 0` | "{fark} az harcadın" (yeşil) |
| \|`totalDelta`\| < 0,01 | "Aynı tutarda harcadın" |
| `isPartial` | Başına "{dönem gün aralığı}'de, {karşılaştırma}'in aynı günlerine göre" |
| `threeMonthAverage` | "son 3 ayın ortalamasına göre" |
| `previousTotal = 0` | Yüzde gösterme (`totalDeltaPercent = null`) |

### 7.3 Etiket listesi

Şelalenin altında (dar ekranda yerine):

```
● Market        4.100 ₺ → 5.900 ₺     +1.800 ₺  (+%43,9)   ›
● Ulaşım        1.900 ₺ → 3.000 ₺     +1.100 ₺  (+%57,9)   ›
● Seyahat           — → 900 ₺           +900 ₺   Yeni       ›
● Spor            500 ₺ → —             −500 ₺   Bu ay yok
● Eğlence       1.600 ₺ → 1.200 ₺       −400 ₺  (−%25)
  Diğer 4 etiket                        +250 ₺
```

| Kural | Detay |
|---|---|
| `changeType = new` | Önceki tutar "—", yüzde yerine "Yeni" rozeti |
| `changeType = gone` | Şimdiki tutar "—", "Bu ay yok" |
| `label.isDeleted` | Adın yanında "(silinmiş)", gri; tıklanamaz |
| `›` | `drivers`'ta karşılığı olan satırlar açılabilir (bölüm 7.4) |
| Satıra tıklama | İşlemler sayfası, o etiket ve şimdiki dönem filtresiyle |

### 7.4 Etkenler

`drivers`'taki bir etiketin satırı açılınca:

```
● Market   +1.800 ₺
    En büyük harcamalar:
    9 Kas   Migros            1.450 ₺
    16 Kas  Carrefour           980 ₺
    3 Kas   A101                640 ₺
```

İşleme tıklanınca işlem detayı açılır. Bu liste artışın **tamamını** açıklamaz; başlığı "En büyük harcamalar" olarak tutun, "Artışın nedeni" demeyin.

### 7.5 Alt bilgiler

- **Gelir ve net:** Küçük bir özet satırı: "Gelir: 85.000 ₺ (değişmedi) · Net: 67.000 ₺ (−3.200 ₺)". `isPartial` iken bu satır soluk gösterilir ve "Gelirler genelde ay başında girildiği için ay ortasında net karşılaştırması yanıltıcı olabilir" ipucu eklenir.
- **Etiketsiz giderler:** `unlabeledExpenseCount > 0` ise: "{n} etiketsiz giderin bu analize dahil değil. [Etiketle]" → işlemler sayfası, etiketsiz filtresiyle.

### 7.6 Boş durumlar

| Durum | Gösterim |
|---|---|
| İki dönemde de gider yok | "Bu dönemlerde karşılaştırılacak harcama yok." |
| Sadece önceki dönemde yok (`previousTotal = 0`) | Başlık: "Ekim'de harcama kaydın yok; Kasım'da {tutar} harcadın." Şelale yerine sadece liste |
| `threeMonthAverage`, kullanıcı 3 aydan yeni | Normal gösterilir; ortalama boş aylar 0 sayılarak hesaplanmıştır. Seçicide bu seçeneğin altına "Son 3 ayın tamamında kaydın yoksa ortalama düşük çıkar" notu |

---

## 8. Metinler ve formatlama

### 8.1 Tutar ve yüzde

- Tutarlar bütçe dokümanındaki biçimlendirme kuralıyla ([bölüm 8.6](./budget-limits-web-integration.md#86-tutar-biçimlendirme)); farklar her zaman işaretli: `+1.800 ₺`, `−500 ₺` (eksi için `−` U+2212 kullanılabilir).
- Yüzdeler 1 ondalık: `+%43,9` (TR), `+43.9%` (EN).
- `deltaPercent = null` → yüzde gösterilmez.

### 8.2 Dönem etiketleri

| Durum | TR | EN |
|---|---|---|
| Tam ay, `periodStartDay = 1` | "Ekim" / "Ekim 2025" (yıl farklıysa) | "October" |
| Kısmi | "Kasım 1–18" | "Nov 1–18" |
| `periodStartDay ≠ 1` | "15 Eki – 14 Kas" | "Oct 15 – Nov 14" |
| `threeMonthAverage` | "Son 3 ay ort." | "3-month avg." |

### 8.3 Çok etiketli düzeltme açıklaması

> Bazı işlemlerinin birden fazla etiketi var. Bu işlemler her etiketinde ayrı ayrı göründüğü için etiket farklarının toplamı toplam farktan biraz sapar. Bu çubuk o farkı kapatır.

---

## 9. Veri tazeliği ve cache

- Rapor tabloları işlem sonrası arka planda güncellenir (bütçe dokümanı [bölüm 7](./budget-limits-web-integration.md#7-veri-tazeliği-ve-cache-stratejisi)). Bu ekran için gecikmeli invalidate gerekmez; sunucu zaten 15 dk cache'liyor.
- İstemci `staleTime`: 5 dk. Sorgu anahtarı tüm parametreleri içermeli:

```ts
export const spendingChangeKeys = {
  all: ['spending-change'] as const,
  query: (p: SpendingChangeParams) => [...spendingChangeKeys.all, p] as const,
};
```

- Kullanıcı işlem ekleyip bu ekrana dönerse rakam en geç 15 dakika içinde güncellenir. Bu gecikme kabul edilebilir; ekranda "Son güncelleme" bilgisi gerekmez.

---

## 10. Mevcut category-spending ekranıyla ilişkisi

`GET /api/reports/category-spending` ("En çok neye harcıyorum") **değişmiyor** ve kendi ekranında kullanılmaya devam eder. İki rapor arasında şu farklar var; kullanıcıya aynı ekranda gösterilmemeleri önerilir:

| | category-spending | spending-change |
|---|---|---|
| Soru | "Param nereye gidiyor?" (dağılım) | "Ne değişti?" (fark) |
| Önceki dönem | Aynı gün sayısı kadar geriye (Kasım için 2–31 Ekim) | Takvim ayı / bütçe dönemi (1–31 Ekim) |
| Para birimi verilmezse | Tümü toplanır | Zorunlu |

Bu yüzden iki ekranda Ekim'e ait "önceki dönem" rakamları **farklı** görünebilir. Ürün kararı verilirse `category-spending` da takvim ayına çevrilebilir ([backend açık sorular](./spending-change-analysis.md#11-bilinen-sınırlamalar-ve-açık-sorular)).

---

## 11. Kabul / test senaryoları

### Veri ve hesap

- [ ] Ay ortasında varsayılan istek: başlık "aynı günlerine göre" diyor, `daysCompared` doğru
- [ ] Geçmiş bir ay seçilince tam dönem karşılaştırması, "aynı günler" ifadesi yok
- [ ] Şelalenin son seviyesi `currentTotal`'a eşit
- [ ] `multiLabelAdjustment = 0` iken düzeltme çubuğu yok
- [ ] `otherLabels = null` iken "Diğer" çubuğu yok

### Liste

- [ ] `new` satırında "—" ve "Yeni", `gone` satırında "Bu ay yok"
- [ ] Silinmiş etiket gri ve "(silinmiş)", tıklanamıyor
- [ ] Satıra tıklayınca işlemler sayfası doğru etiket ve dönemle açılıyor
- [ ] `drivers` olan satırlar açılıyor, en fazla 3 işlem gösteriyor

### Kontroller

- [ ] Karşılaştırma seçeneği değişince yeni istek atılıyor, başlık cümlesi değişiyor
- [ ] Para birimi değişince yeni istek
- [ ] Genel bütçesi 15'inde başlayan kullanıcıda `periodStartDay=15` gönderiliyor, dönem etiketleri "15 Eki – 14 Kas" biçiminde

### Diğer

- [ ] Giderde artış kırmızı, azalış yeşil
- [ ] `unlabeledExpenseCount > 0` iken etiketsiz uyarısı ve "Etiketle" bağlantısı
- [ ] Dar ekranda şelale yerine liste
- [ ] Kısmi dönemde gelir/net satırı soluk ve ipuçlu
- [ ] TR ve EN tutar, yüzde ve dönem formatları doğru

---

## 12. Web uygulaması notları

| Konu | Uygulama |
|---|---|
| Dosyalar | `services/spendingChange.service.js`, `utils/spendingChange.js` (`toWaterfall`, dönem etiketleri, işaretli tutar/yüzde), `components/reports/spendingChange/` (`SpendingChangeReport`, `SpendingChangeCard`) |
| Yer | Raporlar sayfasında "Genel bakış / Ne değişti?" sekmeleri (`/reports?tab=change`). Seçimler URL'de: `period`, `compareTo`, `currencyId`. Dashboard kartı finansal sağlık kartının altında |
| Cache | Web'de React Query yok; servis yanıtları parametre setine göre 5 dk bellekte tutar |
| Para birimi | URL'de yoksa `rank = 1` olan (yoksa TRY) para birimi. 404'te para birimi listesi yenilenip varsayılana dönülür |
| `periodStartDay` | Seçili para biriminin genel bütçesi varsa onun başlangıç günü, yoksa 1 |
| `topN` | 600 px altında 5, üstünde 8. Dashboard kartı 5 |
| Başlık cümlesi | Türkçe ek uyumu sorunu olmasın diye bağlam satırı "{dönem}, geçen ayın aynı günleriyle karşılaştırıldı" / "{dönem}, {karşılaştırma} ile karşılaştırıldı" kalıbında. `previousTotal = 0` iken "Karşılaştırılan dönemde harcama kaydın yok; bu dönemde {tutar} harcadın." |
| `gone` rozeti | Dönem ay olmayabileceği için "Bu ay yok" yerine "Bu dönem yok" |
| Şelale | Chart.js yüzen çubuklar. Farklar toplamların yanında ince kalmasın diye y ekseni fark çubuklarının çevresinden başlar (toplam çubukları kesik; üstlerindeki etiket gerçek tutar). Etiket rengi eksen etiketinin üstünde nokta. Köprü kapanmazsa konsola hata yazılır |
| Çok etiketli düzeltme | Şelalede kesik çizgili açık çubuk; listede ayrı satır ve altında bölüm 8.3 açıklaması |
| Etkenler | Satırdaki ok ile açılır; işleme tıklayınca işlem `GET /transactions/{id}` ile okunup düzenleme penceresi açılır |
| Satıra tıklama | `/transactions?type=1&start&end&currencyId&labelIds={id}`. Etiketsiz bağlantısı aynı filtrelerle `unlabeled=1` |
| 400 | `period`/`compareTo` URL'den kaldırılıp varsayılanla tekrar istenir |
| Finansal sağlık | `NEGATIVE_MONTHS` önerisi bu sekmeyi skorun ayı ve para birimiyle açar |
