# Finansal Sağlık Skoru: Web Entegrasyon Dokümanı

| | |
|---|---|
| **Hedef kitle** | Web (frontend) ekibi |
| **API sürümü** | `main` |
| **Base route** | `{API_BASE_URL}/api/reports/financial-health` |
| **Kimlik doğrulama** | Diğer endpoint'lerle aynı: `Authorization: Bearer <access_token>` |
| **Durum** | Uygulandı (backend ve web). Web'deki farklar için [bölüm 11](#11-web-uygulaması-notları) |
| **İlgili doküman** | Backend tasarımı ve formüller için [`financial-health-score.md`](./financial-health-score.md), ortak API kuralları için [`budget-limits-web-integration.md`](./budget-limits-web-integration.md) |

> Yanıt zarfı, PascalCase hata gövdeleri, saat dilimsiz tarihler, tutar biçimlendirme ve `ApiError` yapısı bütçe dokümanıyla **aynıdır** ([bölüm 2](./budget-limits-web-integration.md#2-genel-kurallar-ve-dikkat-edilecekler), [bölüm 6](./budget-limits-web-integration.md#6-örnek-api-istemcisi)). Bu endpoint'te `status`, `band` ve bileşen/öneri kodları **string** olarak gelir.

---

## İçindekiler

1. [Hızlı başlangıç](#1-hızlı-başlangıç)
2. [Kavramlar](#2-kavramlar)
3. [TypeScript tipleri](#3-typescript-tipleri)
4. [Endpoint referansı](#4-endpoint-referansı)
5. [Hata yönetimi](#5-hata-yönetimi)
6. [Ekran ve UX kılavuzu](#6-ekran-ve-ux-kılavuzu)
7. [Metinler ve lokalizasyon](#7-metinler-ve-lokalizasyon)
8. [Push bildirimi](#8-push-bildirimi)
9. [Veri tazeliği ve cache](#9-veri-tazeliği-ve-cache)
10. [Kabul / test senaryoları](#10-kabul--test-senaryoları)
11. [Web uygulaması notları](#11-web-uygulaması-notları)

---

## 1. Hızlı başlangıç

Her ayın başında sunucu, biten ay için 0–100 arası bir skor hesaplar. Web tarafı bunu göstermekten sorumludur; **hiçbir hesaplama istemcide yapılmaz**.

```http
GET /api/reports/financial-health
```

```
Ekim skorun   74  (+10)   İyi
En çok bütçe uyumun iyileşti.
```

Skor ay içinde değişmez. Kasım'da açan kullanıcı Ekim skorunu görür; Kasım skoru 1 Aralık'ta hazırlanır.

---

## 2. Kavramlar

| Kavram | Açıklama |
|---|---|
| **Dönem (`period`)** | Skorun değerlendirdiği ay. `"2026-10-01T00:00:00"` = Ekim 2026 |
| **Bant (`band`)** | `AT_RISK` (0–39), `DEVELOPING` (40–59), `GOOD` (60–79), `EXCELLENT` (80–100). Renk ve etiket buradan seçilir; eşikleri istemcide tekrar hesaplamayın |
| **Bileşen** | Skoru oluşturan 5 parça. Her biri 0–100 puan ve bir ağırlık taşır |
| **Kullanılamaz bileşen** | Verisi olmayan bileşen (`available: false`), ör. bütçesi olmayan kullanıcıda bütçe uyumu. Skoru düşürmez, hesaptan çıkar |
| **Öneri (`actions`)** | Skoru artırmak için en fazla 3 somut adım, öncelik sırasıyla |
| **En büyük etken (`topMover`)** | Geçen aya göre puanı en çok değişen bileşen |

**Bileşenler:**

| Kod | Ad | Ağırlık | `rawValue` birimi |
|---|---|---|---|
| `SAVINGS_RATE` | Birikim oranı | 30 | Oran (0,14 = %14); negatif olabilir |
| `BUDGET_ADHERENCE` | Bütçe uyumu | 20 | Oran (0–1) |
| `SAVINGS_CUSHION` | Birikim yastığı | 20 | Ay sayısı (2,1 = 2,1 aylık gider) |
| `CASH_FLOW` | Nakit akışı | 15 | Son 3 ayda pozitif geçen ay sayısı (0–3) |
| `TRACKING` | Takip düzeni | 15 | Oran (0–1) |

---

## 3. TypeScript tipleri

```ts
// CurrencyDto ve ApiEnvelope<T> bütçe dokümanındakiyle aynıdır.

export type FinancialHealthStatus = 'scored' | 'insufficientData' | 'notAvailable';
export type FinancialHealthBand = 'AT_RISK' | 'DEVELOPING' | 'GOOD' | 'EXCELLENT';
export type FinancialHealthComponentCode =
  | 'SAVINGS_RATE' | 'BUDGET_ADHERENCE' | 'SAVINGS_CUSHION' | 'CASH_FLOW' | 'TRACKING';
export type FinancialHealthActionCode =
  | 'ADD_INCOME' | 'BUDGET_EXCEEDED' | 'LABEL_TRANSACTIONS' | 'BUILD_CUSHION'
  | 'CREATE_BUDGET' | 'NEGATIVE_MONTHS' | 'TRACK_MORE';

export interface FinancialHealthComponentDto {
  code: FinancialHealthComponentCode | string;  // bilinmeyen kodlar atlanır
  available: boolean;
  rawValue: number | null;                      // available=false ise null
  score: number | null;                         // 0–100, 1 ondalık
  weight: number;
  detail: Record<string, number> | null;
}

export interface FinancialHealthActionDto {
  code: FinancialHealthActionCode | string;     // bilinmeyen kodlar atlanır
  params: Record<string, number>;
}

export interface FinancialHealthHistoryItemDto {
  period: string;
  status: 'scored' | 'insufficientData';
  score: number | null;
}

export interface FinancialHealthDto {
  status: FinancialHealthStatus;
  period: string | null;                        // notAvailable'da null
  currency: CurrencyDto | null;
  score: number | null;
  band: FinancialHealthBand | null;
  previousScore: number | null;
  scoreChange: number | null;
  topMover: { code: FinancialHealthComponentCode; change: number } | null;
  components: FinancialHealthComponentDto[];
  actions: FinancialHealthActionDto[];
  history: FinancialHealthHistoryItemDto[];     // eskiden yeniye, en fazla 12
  calculationVersion: number | null;
  calculatedAt: string | null;                  // ISO 8601, UTC ("Z" ile biter)
}
```

> `calculatedAt` diğer tarihlerden farklı olarak bir **an**dır ve UTC'dir. Diğer tüm tarih alanları saat dilimsiz takvim günüdür.

---

## 4. Endpoint referansı

| Method | Route | Açıklama |
|---|---|---|
| `GET` | [`/api/reports/financial-health`](#41-skoru-getir) | Son skor ve geçmiş |
| `GET` | `/api/reports/financial-health?period=YYYY-MM` | Belirli bir ayın skoru |
| `POST` | [`/api/reports/financial-health/viewed`](#42-görüldü-işaretle) | Son skoru görüldü işaretle |

### 4.1 Skoru getir

```http
GET /api/reports/financial-health
GET /api/reports/financial-health?period=2026-09
```

| Query | Tip | Zorunlu | Açıklama |
|---|---|---|---|
| `period` | string | Hayır | `YYYY-MM`. Verilmezse en son hesaplanan ay. Gelecek ay → 400 |

**200 OK** (`status: scored`)

```json
{
  "data": {
    "status": "scored",
    "period": "2026-10-01T00:00:00",
    "currency": { "id": 1, "code": "TRY", "name": "Türk Lirası", "symbol": "₺", "isSymbolRight": true, "rank": 1 },
    "score": 74,
    "band": "GOOD",
    "previousScore": 64,
    "scoreChange": 10,
    "topMover": { "code": "BUDGET_ADHERENCE", "change": 37.5 },
    "components": [
      { "code": "SAVINGS_RATE", "available": true, "rawValue": 0.14, "score": 70, "weight": 30, "detail": null },
      { "code": "BUDGET_ADHERENCE", "available": true, "rawValue": 0.875, "score": 87.5, "weight": 20, "detail": { "budgetCount": 4, "withinCount": 3, "slightlyOverCount": 1, "overCount": 0 } },
      { "code": "SAVINGS_CUSHION", "available": true, "rawValue": 2.1, "score": 35, "weight": 20, "detail": null },
      { "code": "CASH_FLOW", "available": true, "rawValue": 3, "score": 100, "weight": 15, "detail": null },
      { "code": "TRACKING", "available": true, "rawValue": 0.92, "score": 92, "weight": 15, "detail": { "activeDays": 18, "unlabeledExpenseCount": 4, "expenseCount": 50 } }
    ],
    "actions": [
      { "code": "BUILD_CUSHION", "params": { "targetAmount": 98000 } }
    ],
    "history": [
      { "period": "2026-08-01T00:00:00", "status": "scored", "score": 58 },
      { "period": "2026-09-01T00:00:00", "status": "scored", "score": 64 },
      { "period": "2026-10-01T00:00:00", "status": "scored", "score": 74 }
    ],
    "calculationVersion": 1,
    "calculatedAt": "2026-11-01T03:12:09Z"
  },
  "messages": [],
  "isSuccess": true
}
```

**Diğer durumlar** (her zaman 200):

| `status` | Ne zaman | Dolu alanlar |
|---|---|---|
| `insufficientData` | Ay için yeterli veri yok (ör. gelir de bütçe de yok) | `period`, `currency`, `components` (kullanılabilirlik bilgisi için), `actions` (ör. `ADD_INCOME`), `history` |
| `notAvailable` | Hiç kayıt yok: yeni kullanıcı veya ilk hesaplama henüz yapılmadı | Sadece `status`; listeler boş |

### 4.2 Görüldü işaretle

```http
POST /api/reports/financial-health/viewed
```

Skor ekranı (veya kart) ilk kez görüntülendiğinde **bir kez** çağrılır. Gövde yok, yanıt `data: {}`. Tekrarlanan çağrılar zararsızdır.

---

## 5. Hata yönetimi

| Durum | HTTP | İstemci davranışı |
|---|---|---|
| `period` biçimi hatalı veya gelecek ay | 400 | Geliştirici hatası; varsayılan (son skor) isteğine düş |
| Token yok / süresi dolmuş | 401 | Normal oturum akışı |
| Ağ hatası / 5xx | — | Dashboard kartını gizle; skor sayfasında "Tekrar dene" |

Skor yardımcı bir özelliktir; hata dashboard'u bozmamalı.

---

## 6. Ekran ve UX kılavuzu

### 6.1 Dashboard kartı

```
┌──────────────────────────────────────────┐
│  Finansal sağlık · Ekim                  │
│                                          │
│      74      ▲ 10                        │
│     İyi                                  │
│                                          │
│  En çok bütçe uyumun iyileşti.           │
│                              Detaylar ›  │
└──────────────────────────────────────────┘
```

| Durum | Kart |
|---|---|
| `scored` | Skor, bant etiketi ve rengi, değişim oku, `topMover` cümlesi |
| `scored`, `previousScore = null` | Değişim yerine "İlk skorun" rozeti |
| `insufficientData` | *"Bu ay skorun için yeterli veri yok."* + ilk önerinin metni ve aksiyonu |
| `notAvailable` | Kart **gösterilmez** |

- Skor sayısı büyük ve bant rengiyle; bant etiketi altında.
- Değişim: `scoreChange > 0` yeşil ▲, `< 0` kırmızı ▼, `0` gri "değişmedi".
- `topMover` cümlesi: `change > 0` → "En çok {bileşen} iyileşti.", `< 0` → "En çok {bileşen} geriledi."
- Kart ilk göründüğünde `POST /viewed`.

### 6.2 Skor sayfası

Üstten alta:

1. **Başlık:** "Ekim 2026 finansal sağlık skorun", skor, bant, değişim.
2. **Geçmiş grafiği:** `history` için çizgi grafik (x: ay, y: 0–100). Arka planda bant aralıkları açık renkli yatay şeritler olarak. `insufficientData` aylar çizgide **boşluk** olarak gösterilir, sıfır olarak değil. Tek nokta varsa grafik yerine "Gelecek ay trendini görmeye başlayacaksın."
3. **Bileşenler:** Her bileşen için bir satır (bkz. 6.3), API'nin döndüğü sırada.
4. **Öneriler:** `actions` listesi, her biri bir aksiyon butonuyla (bkz. 7.3).
5. **Dipnot:** *"Skorun {currency.code} işlemlerine göre hesaplanır. Etiketsiz işlemler gelir-gider toplamlarına dahil değildir."* ve "Nasıl hesaplanıyor?" bağlantısı (açılır açıklama, bölüm 7.4).

Ay seçici (önceki aylar) `history`'deki aylarla sınırlıdır; seçim `?period=` ile yeni istek atar.

### 6.3 Bileşen satırı

```
Birikim oranı                         70 / 100
Gelirinin %14'ünü biriktirdin. Hedef: %20.
████████████████████░░░░░░░░
```

| Durum | Gösterim |
|---|---|
| `available: true` | Ad, puan, ilerleme çubuğu, açıklama cümlesi (bölüm 7.2) |
| `available: false` | Gri satır, puan yerine "Hesaplanmadı", nedeni ve aksiyonu (bölüm 7.2) |

Ağırlıkları kullanıcıya **göstermeyin**; "Nasıl hesaplanıyor?" açıklamasında genel olarak anlatılır.

### 6.4 Bant renkleri

| Bant | Etiket (TR) | Etiket (EN) | Renk önerisi |
|---|---|---|---|
| `AT_RISK` | Dikkat | At risk | Kırmızı |
| `DEVELOPING` | Gelişiyor | Developing | Turuncu |
| `GOOD` | İyi | Good | Yeşil |
| `EXCELLENT` | Çok iyi | Excellent | Koyu yeşil |

Renk tek başına anlam taşımasın; bant etiketi her zaman metin olarak da görünür.

---

## 7. Metinler ve lokalizasyon

Backend yalnızca kod ve sayı döner; tüm metinler istemcide TR ve EN olarak tutulur.

### 7.1 Bileşen adları

| Kod | TR | EN |
|---|---|---|
| `SAVINGS_RATE` | Birikim oranı | Savings rate |
| `BUDGET_ADHERENCE` | Bütçe uyumu | Budget adherence |
| `SAVINGS_CUSHION` | Birikim yastığı | Savings cushion |
| `CASH_FLOW` | Nakit akışı | Cash flow |
| `TRACKING` | Takip düzeni | Tracking habit |

### 7.2 Bileşen açıklamaları

| Kod | `available: true` | `available: false` |
|---|---|---|
| `SAVINGS_RATE` | "Gelirinin %{rawValue×100}'ünü biriktirdin. Hedef: %20." Negatifse: "Son 3 ayda gelirinden fazla harcadın." | "Son 3 ayda gelir girmedin." + [Gelir ekle] |
| `BUDGET_ADHERENCE` | "{budgetCount} bütçenden {withinCount} tanesinde limit içinde kaldın." | "Henüz bütçen yok." + [Bütçe oluştur] |
| `SAVINGS_CUSHION` | "Birikimlerin {rawValue} aylık giderini karşılıyor. Hedef: 6 ay." | "Son 3 ayda gider girmedin." |
| `CASH_FLOW` | "Son 3 ayın {rawValue} tanesini artıda kapattın." | "Son 3 ayda gelir girmedin." + [Gelir ekle] |
| `TRACKING` | "{activeDays} gün işlem girdin, giderlerinin %{etiketli oran} kadarı etiketli." | — (her zaman kullanılabilir) |

- Oranları tam sayıya yuvarlayın (`0,14` → `%14`). Ay sayısını 1 ondalıkla gösterin (`2,1`).
- Türkçe ek uyumu için "%14'ünü" gibi ekleri dinamik sayıya bağlamaktan kaçının; gerekirse "Birikim oranın: %14 (hedef %20)" kalıbını kullanın.

### 7.3 Öneriler

| Kod | Metin (TR) | Aksiyon |
|---|---|---|
| `ADD_INCOME` | "Gelirlerini de girersen skorun daha doğru hesaplanır." | İşlem ekle (gelir seçili) |
| `BUDGET_EXCEEDED` | "Geçen ay {count} bütçen aşıldı." | Bütçeler sayfası |
| `LABEL_TRANSACTIONS` | "{count} giderin etiketsiz; bunlar toplamlarına dahil değil." | İşlemler sayfası, etiketsiz filtresiyle |
| `BUILD_CUSHION` | "3 aylık giderin kadar ({targetAmount}) birikim yastığı hedefle." | Hedef oluştur (tutar dolu) |
| `CREATE_BUDGET` | "Bir aylık bütçe oluşturarak harcamalarını kontrol et." | Bütçe oluştur |
| `NEGATIVE_MONTHS` | "Son 3 ayın {count} tanesini ekside kapattın." | Fark analizi ekranı ([`spending-change-analysis-web-integration.md`](./spending-change-analysis-web-integration.md)) |
| `TRACK_MORE` | "Geçen ay {activeDays} gün işlem girdin; düzenli girmek skorunu doğru tutar." | İşlem ekle |

Bilinmeyen öneri kodu gelirse atlanır.

### 7.4 "Nasıl hesaplanıyor?" metni

> Skorun beş parçadan oluşur: birikim oranı, bütçe uyumu, birikim yastığı, nakit akışı ve takip düzeni. Her ayın başında, biten ay için hesaplanır. Verisi olmayan bir parça (örneğin hiç bütçen yoksa bütçe uyumu) skorunu düşürmez, hesaba katılmaz. Skor yalnızca {currency.code} işlemlerine bakar.

---

## 8. Push bildirimi

Her ayın 1'inden itibaren (Ocak'ta 2'sinden), 11:00–21:00 arası dalgalar halinde:

> **Ekim finansal sağlık skorun: 74**
> Geçen aya göre +10 puan. Detaylara göz at.

FCM `data`:

| Anahtar | Değer |
|---|---|
| `type` | `"FinancialHealthScoreReady"` |
| `period` | `"2026-10"` |

Tıklanınca skor sayfası `?period=2026-10` ile açılır.

---

## 9. Veri tazeliği ve cache

- Skor ayda bir değişir. İstemci `staleTime`: 1 saat.
- İşlem, bütçe veya hedef değişiklikleri skoru **etkilemez** (bir sonraki ayın hesabına girer); invalidate gerekmez.
- Sorgu anahtarı `period` içermeli:

```ts
export const financialHealthKeys = {
  all: ['financial-health'] as const,
  byPeriod: (period?: string) => [...financialHealthKeys.all, period ?? 'latest'] as const,
};
```

- Ayın 1'inde kullanıcı uygulamayı açık tutuyorsa yeni skor sayfa yenilemesiyle gelir; ek bir mekanizma gerekmez.

---

## 10. Kabul / test senaryoları

### Durumlar

- [ ] `scored`: kart ve sayfa doğru skor, bant ve değişimle görünüyor
- [ ] İlk skor (`previousScore = null`): "İlk skorun" rozeti, değişim oku yok
- [ ] `insufficientData`: kartta açıklama ve ilk öneri; sayfada bileşen kullanılabilirliği görünüyor
- [ ] `notAvailable`: dashboard kartı görünmüyor

### Bileşenler ve öneriler

- [ ] `available: false` bileşen gri, "Hesaplanmadı" ve doğru aksiyonla görünüyor
- [ ] Negatif birikim oranında "gelirinden fazla harcadın" metni çıkıyor
- [ ] Her öneri doğru sayfaya gidiyor; `LABEL_TRANSACTIONS` etiketsiz filtresini açıyor
- [ ] `BUILD_CUSHION` hedef formunu tutar dolu açıyor
- [ ] Bilinmeyen bileşen ve öneri kodları sessizce atlanıyor

### Geçmiş

- [ ] `insufficientData` aylar grafikte boşluk, sıfır değil
- [ ] Tek aylık geçmişte grafik yerine bilgi metni
- [ ] Ay seçici sadece `history`'deki ayları sunuyor; seçim doğru `?period=` isteğini atıyor

### Diğer

- [ ] `POST /viewed` ilk görüntülemede bir kez atılıyor
- [ ] TR ve EN metinler, oran ve ay formatları doğru
- [ ] Bant rengi metin etiketiyle birlikte gösteriliyor
- [ ] Push'a tıklayınca ilgili ayın skor sayfası açılıyor

---

## 11. Web uygulaması notları

| Konu | Uygulama |
|---|---|
| Dosyalar | `services/financialHealth.service.js`, `utils/financialHealth.js`, `components/financialHealth/` (`FinancialHealthCard`, `ScoreChange`), `pages/financial-health/index.vue` |
| Rota ve menü | `/financial-health?period=YYYY-MM`, kenar menüde "Finansal Sağlık" (mobilde "Daha fazla" altında). Dashboard kartı dönem özetinin altında |
| Cache | Web'de React Query yok; servis yanıtları dönem başına 1 saat bellekte tutar |
| `/viewed` | Kart ya da sayfa skoru gösterdiğinde, aynı oturumda ay başına bir kez (`sessionStorage`) |
| Hatalı `period` (400) | Sayfa `?period`'u kaldırıp son skora düşer |
| Öneri aksiyonları | `ADD_INCOME` gelir seçili işlem formu, `TRACK_MORE` işlem formu, `BUDGET_EXCEEDED` bütçeler sayfası, `CREATE_BUDGET` bütçe formu, `BUILD_CUSHION` hedef formu (ad "Birikim yastığı", tutar ve para birimi dolu), `LABEL_TRANSACTIONS` işlemler sayfası (`?unlabeled=1&type=1&start&end`, o ayın etiketsiz giderleri) |
| `NEGATIVE_MONTHS` | Raporlar → "Ne değişti?" sekmesi (`/reports?tab=change&period={skorun ayı}&currencyId`) |
| Bileşen açıklamaları | Türkçe ek sorununu önlemek için oran "Son 3 ayda birikim oranın: %14 (hedef %20)." kalıbıyla gösterilir |
| Grafik | Chart.js çizgi grafik, arka planda bant şeritleri; `insufficientData` aylar boşluk. İkiden az skorlu ay varsa grafik yerine bilgi metni |
| İşlemler sayfası | Yeni "Etiketsiz işlemler" filtresi (yalnızca URL ile açılır, çip olarak görünür ve temizlenebilir) |
