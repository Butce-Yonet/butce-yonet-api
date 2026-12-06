# Tekrarlayan İşlem Tespiti: Web Entegrasyon Dokümanı

| | |
|---|---|
| **Hedef kitle** | Web (frontend) ekibi |
| **API sürümü** | `feature/recurring-detection` branch'i (açılacak) |
| **Base route** | `{API_BASE_URL}/api/recurringsuggestions` |
| **Kimlik doğrulama** | Diğer endpoint'lerle aynı: `Authorization: Bearer <access_token>` |
| **Durum** | Tasarım. Backend henüz yazılmadı; sözleşme bu dokümana göre uygulanacak |
| **İlgili doküman** | Backend tasarımı için [`recurring-detection.md`](./recurring-detection.md), ortak API kuralları için [`budget-limits-web-integration.md`](./budget-limits-web-integration.md) |

> Yanıt zarfı, PascalCase hata gövdeleri, sayısal enum'lar, saat dilimsiz tarihler, tutar biçimlendirme ve `ApiError` / `classifyError` yapısı bütçe dokümanıyla **aynıdır** ([bölüm 2](./budget-limits-web-integration.md#2-genel-kurallar-ve-dikkat-edilecekler), [bölüm 6](./budget-limits-web-integration.md#6-örnek-api-istemcisi)). Burada tekrar edilmez.

---

## İçindekiler

1. [Hızlı başlangıç](#1-hızlı-başlangıç)
2. [Kavramlar](#2-kavramlar)
3. [TypeScript tipleri](#3-typescript-tipleri)
4. [Endpoint referansı](#4-endpoint-referansı)
5. [Hata yönetimi](#5-hata-yönetimi)
6. [Ekran ve UX kılavuzu](#6-ekran-ve-ux-kılavuzu)
7. [Push bildirimi](#7-push-bildirimi)
8. [Veri tazeliği ve cache](#8-veri-tazeliği-ve-cache)
9. [Bilinen sınırlamalar](#9-bilinen-sınırlamalar)
10. [Kabul / test senaryoları](#10-kabul--test-senaryoları)

---

## 1. Hızlı başlangıç

Sunucu her gün kullanıcının elle girdiği işlemlere bakar ve düzenli tekrar edenleri **öneri** olarak hazırlar:

> *Netflix'i her ay 199 ₺ ödüyorsun. Abonelik olarak ekleyelim mi?*

Web tarafının işi bu önerileri göstermek ve kullanıcının kararını iletmek:

```http
# 1) Bekleyen önerileri al
GET /api/recurringsuggestions

# 2a) Kabul et (gövde boş olabilir; varsayılanlar öneriden gelir)
POST /api/recurringsuggestions/41/accept
{}

# 2b) ya da reddet
POST /api/recurringsuggestions/41/dismiss
```

Kabul edilen gider önerisi **abonelik**, gelir önerisi **tekrarlayan işlem** olur. Oluşan kayıt mevcut `/api/subscriptions` ve `/api/recurringtransactions` ekranlarında görünür; yeni bir liste ekranı yoktur.

---

## 2. Kavramlar

| Kavram | Açıklama |
|---|---|
| **Öneri** | Sunucunun bulduğu tekrar eden kalıp. Sadece `Pending` (bekleyen) öneriler istemciye döner |
| **Tür (`kind`)** | `1` Abonelik (giderler), `2` Tekrarlayan işlem (gelirler). Sunucu belirler, istemci değiştiremez |
| **Sıklık (`frequency`)** | Mevcut `RecurringTransactionIntervals` enum'u. Önerilerde yalnızca `1` Haftalık, `2` Aylık, `3` Yıllık gelir |
| **Güven (`confidence`)** | `2` Orta, `3` Yüksek. Düşük güvenli kalıplar hiç gönderilmez |
| **Sabit tutar (`isAmountStable`)** | Tutar her seferinde aşağı yukarı aynıysa `true` (Netflix). Faturalar gibi değişken tutarlarda `false` |
| **Sonraki tarih (`nextExpectedDate`)** | Bir sonraki ödemenin beklendiği gün. Her zaman bugünden sonradır; kabulde başlangıç tarihi olarak kullanılır |

**Neden başlangıç tarihi geçmiş olamaz:** Tekrarlayan işlem servisi, başlangıcı geçmişte kalan seriler için aradaki tüm dönemlerin işlemlerini otomatik üretir. Kullanıcı bu ayları zaten elle girdiği için geçmiş bir tarih **mükerrer işlem** oluşturur. Sunucu bunu 400 ile reddeder; formda da geçmiş tarih seçilememeli.

---

## 3. TypeScript tipleri

```ts
// CurrencyDto, UserLabelDto, ApiEnvelope<T> bütçe dokümanındakiyle aynıdır.

export enum RecurringSuggestionKind {
  Subscription = 1,
  RecurringTransaction = 2,
}

export enum RecurringFrequency {        // RecurringTransactionIntervals'ın önerilerde kullanılan kısmı
  Weekly = 1,
  Monthly = 2,
  Yearly = 3,
}

export enum TransactionType {
  Income = 0,
  Expense = 1,
}

export enum SuggestionConfidence {      // bütçe önerisiyle aynı enum
  Medium = 2,
  High = 3,
}

export interface SuggestionTransactionDto {
  id: number;
  name: string;
  amount: number;
  transactionDate: string;              // "YYYY-MM-DDT00:00:00"
}

export interface RecurringSuggestionDto {
  id: number;
  displayName: string;
  kind: RecurringSuggestionKind;
  transactionType: TransactionType;
  frequency: RecurringFrequency;
  currency: CurrencyDto;
  averageAmount: number;
  lastAmount: number;
  isAmountStable: boolean;
  occurrenceCount: number;
  firstDate: string;
  lastDate: string;
  nextExpectedDate: string;             // her zaman bugünden sonra
  confidence: SuggestionConfidence;
  labels: UserLabelDto[];
  recentTransactions: SuggestionTransactionDto[]; // en yeni en fazla 6
}

export interface AcceptRecurringSuggestionRequest {
  name?: string;
  amount?: number | null;               // abonelikte null = değişken tutar
  currencyId?: number;
  frequency?: RecurringFrequency;
  startDate?: string;                   // "YYYY-MM-DD", bugünden sonra
  labels?: number[];
}

export interface AcceptRecurringSuggestionResponse {
  suggestionId: number;
  subscriptionId: number | null;
  recurringTransactionId: number | null;
}
```

---

## 4. Endpoint referansı

| Method | Route | Açıklama |
|---|---|---|
| `GET` | [`/api/recurringsuggestions`](#41-önerileri-listele) | Bekleyen öneriler |
| `POST` | [`/api/recurringsuggestions/{id}/accept`](#42-kabul-et) | Kabul et, kayıt oluştur |
| `POST` | [`/api/recurringsuggestions/{id}/dismiss`](#43-reddet) | Reddet |

### 4.1 Önerileri listele

```http
GET /api/recurringsuggestions
```

**200 OK**

```json
{
  "data": [
    {
      "id": 41,
      "displayName": "Netflix",
      "kind": 1,
      "transactionType": 1,
      "frequency": 2,
      "currency": { "id": 1, "code": "TRY", "name": "Türk Lirası", "symbol": "₺", "isSymbolRight": true, "rank": 1 },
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
        { "id": 9812, "name": "Netflix", "amount": 199, "transactionDate": "2026-11-03T00:00:00" },
        { "id": 9433, "name": "Netflix", "amount": 199, "transactionDate": "2026-10-03T00:00:00" }
      ]
    },
    {
      "id": 44,
      "displayName": "Maaş",
      "kind": 2,
      "transactionType": 0,
      "frequency": 2,
      "currency": { "id": 1, "code": "TRY", "name": "Türk Lirası", "symbol": "₺", "isSymbolRight": true, "rank": 1 },
      "averageAmount": 85000,
      "lastAmount": 85000,
      "isAmountStable": true,
      "occurrenceCount": 11,
      "firstDate": "2026-01-15T00:00:00",
      "lastDate": "2026-11-15T00:00:00",
      "nextExpectedDate": "2026-12-15T00:00:00",
      "confidence": 3,
      "labels": [ { "id": 2, "name": "Maaş", "colorCode": "#4CAF50" } ],
      "recentTransactions": []
    }
  ],
  "messages": [],
  "isSuccess": true
}
```

**Notlar:**

- Sıralama sunucuda yapılır (güven, sonra tutar). Bu sırayı koruyun.
- Sayfalama yoktur. Öneri yoksa `data: []`.
- `labels` boş olabilir (kalıptaki işlemler etiketsizse).

### 4.2 Kabul et

```http
POST /api/recurringsuggestions/41/accept
Content-Type: application/json

{
  "name": "Netflix",
  "amount": 199,
  "frequency": 2,
  "startDate": "2026-12-03",
  "labels": [21]
}
```

Tüm alanlar opsiyoneldir; gönderilmeyen alan öneriden alınır. Kullanıcı formda hiçbir şeyi değiştirmediyse `{}` göndermek yeterli.

| Alan | Kural |
|---|---|
| `name` | Boş olamaz, en fazla 256 karakter |
| `amount` | `> 0`. Sadece abonelikte `null` gönderilebilir (değişken tutar) |
| `currencyId` | Mevcut para birimi |
| `frequency` | `1`, `2` veya `3` |
| `startDate` | `YYYY-MM-DD`, **bugünden sonra** |
| `labels` | Kullanıcının etiketi ya da sistem etiketi |

**200 OK**

```json
{
  "data": { "suggestionId": 41, "subscriptionId": 57, "recurringTransactionId": null },
  "messages": [],
  "isSuccess": true
}
```

### 4.3 Reddet

```http
POST /api/recurringsuggestions/41/dismiss
```

**200 OK**: `data: {}`. Reddedilen kalıp bir daha önerilmez.

---

## 5. Hata yönetimi

> ⚠️ Mevcut altyapıda "bulunamadı", "zaten var" ve "iş kuralı" hatalarının **üçü de 404** döner. Ayırt etmek için `Messages`'a bakın.

| Durum | HTTP | `Messages` | İstemci davranışı |
|---|---|---|---|
| Validasyon (`startDate` geçmiş, `amount <= 0`, boş isim) | 400 | FluentValidation mesajları | Form alanında göster |
| Öneri yok / başkasına ait | 404 | `["Record Not Found"]` | Öneriyi listeden kaldır, listeyi yenile |
| Öneri zaten kabul/ret edilmiş (başka sekmede, mobilde) | 404 | `["Bu öneri için zaten karar verilmiş."]` | Sessizce listeden kaldır, listeyi yenile |
| Seçilen etiket silinmiş | 404 | `["Record Not Found"]` | Etiket listesini yenile, kullanıcıya "Etiket bulunamadı" göster |

```ts
export function classifySuggestionError(e: ApiError) {
  if (e.status === 400) return 'validation';
  if (e.messages.includes('Bu öneri için zaten karar verilmiş.')) return 'alreadyDecided';
  if (e.status === 404) return 'notFound';
  return e.kind; // network, server, unauthorized ...
}
```

`alreadyDecided` ve `notFound` durumlarında hata **göstermeyin**: kullanıcı aynı kararı başka bir cihazda vermiş olabilir. Kartı kaldırıp listeyi yenilemek yeterli.

---

## 6. Ekran ve UX kılavuzu

### 6.1 Nerede gösterilir

| Yer | Gösterim |
|---|---|
| **Dashboard** | En az bir öneri varsa tek bir kart: en üstteki öneri + "{n} öneri daha" bağlantısı |
| **Abonelikler sayfası** | Listenin üstünde "Önerilen abonelikler" bölümü, `kind = 1` olanlar |
| **Tekrarlayan işlemler sayfası** | Listenin üstünde "Önerilen tekrarlayan işlemler" bölümü, `kind = 2` olanlar |
| **Push'tan gelen kullanıcı** | Öneri detayı doğrudan açılır ([bölüm 7](#7-push-bildirimi)) |

Tek bir `GET` ile tüm öneriler alınır; sayfalar kendi türüne göre filtreler.

### 6.2 Öneri kartı

```
┌──────────────────────────────────────────────────────────┐
│  Netflix                                    199 ₺ / ay   │
│  Son 6 ayda her ay ödemişsin. Abonelik olarak ekleyelim  │
│  mi? Sonraki ödeme: 3 Ara                                │
│  [Eğlence]                                               │
│                                                          │
│  ▸ Son ödemeler                                          │
│                                                          │
│                  [ Şimdi değil ]   [ Abonelik olarak ekle ] │
└──────────────────────────────────────────────────────────┘
```

| Öğe | Kaynak ve kural |
|---|---|
| Başlık | `displayName` |
| Tutar | Sabit tutar (`isAmountStable`) → `lastAmount`. Değişken → "~{averageAmount}" ve altına "Tutar her ay değişiyor" notu |
| Sıklık soneki | `/ hafta`, `/ ay`, `/ yıl` |
| Açıklama | "Son {occurrenceCount} {ayda/haftada/yılda} her {ay/hafta/yıl} ödemişsin." Gelirde "yatmış" |
| Soru | `kind = 1` → "Abonelik olarak ekleyelim mi?", `kind = 2` → "Her ay otomatik eklensin mi?" |
| Sonraki tarih | `nextExpectedDate`, sadece gün ve ay |
| Etiketler | `labels` çipleri, renkleriyle |
| Son ödemeler | Açılır bölüm: `recentTransactions` (tarih, ad, tutar). Kullanıcının tespitin doğruluğunu görmesi için |
| Ana buton | `kind = 1` → "Abonelik olarak ekle", `kind = 2` → "Otomatik ekle" |
| İkincil buton | "Şimdi değil" → reddet |

`confidence` değeri kullanıcıya **gösterilmez**. Sadece varsayılan akışı belirler (bölüm 6.3).

### 6.3 Kabul akışı

| Güven | Ana butona basınca |
|---|---|
| `3` (Yüksek) ve sabit tutar | **Doğrudan** `POST /accept {}`. Başarıda toast: *"Netflix aboneliklerine eklendi."* + "Düzenle" bağlantısı (oluşan aboneliğin düzenleme sayfasına, `subscriptionId` ile) |
| Diğer (`2` veya değişken tutar) | Önce **onay formu** açılır |

**Onay formu** (mevcut abonelik / tekrarlayan işlem formlarıyla aynı görünüm, öneriyle dolu):

| Alan | Varsayılan | Not |
|---|---|---|
| Ad | `displayName` | |
| Tutar | `lastAmount` | Abonelikte "Tutar her ay değişiyor" seçeneği → `amount: null` |
| Para birimi | `currency` | |
| Sıklık | `frequency` | Haftalık / Aylık / Yıllık |
| Başlangıç | `nextExpectedDate` | Tarih seçicide **bugün ve öncesi devre dışı** |
| Etiketler | `labels` | |

Yalnızca kullanıcının **değiştirdiği** alanları gönderin; değiştirmedikleri için sunucu varsayılanı kullanır.

**Reddetme:** "Şimdi değil" onay istemeden reddeder ve kartı kaldırır. 5 saniye "Geri al" gösterilmez çünkü reddetme sunucuda kalıcıdır; bunun yerine buton metni yeterince açık olmalı. Metin: *"Şimdi değil"*, yardım ipucu: *"Bunu bir daha önermeyeceğiz."*

### 6.4 İyimser güncelleme

Kabul ve ret sonrası kart **hemen** listeden kaldırılabilir (iyimser). İstek başarısız olursa (`validation` hariç) kart geri eklenmez; liste yenilenir ve sunucunun durumu esas alınır.

---

## 7. Push bildirimi

Yeni ve yüksek güvenli bir öneri bulunduğunda kullanıcıya haftada en fazla bir bildirim gider:

> **Bunu her ay mı ödüyorsun?**
> Netflix için her ay 199 ₺ ödeme görüyoruz. Abonelik olarak ekleyip hatırlatma alabilirsin.

FCM `data` alanı:

| Anahtar | Değer |
|---|---|
| `type` | `"RecurringPatternDetected"` |
| `suggestionId` | `"41"` |

Bildirime tıklanınca öneri kartı (veya onay formu) açılır. Öneri o arada kabul/ret edildiyse `GET` yanıtında yer almaz; bu durumda Abonelikler sayfasına yönlendirin.

---

## 8. Veri tazeliği ve cache

- Öneriler sunucuda **günde bir** üretilir. İşlem ekledikten hemen sonra yeni öneri beklemeyin; işlem sonrası invalidate gerekmez.
- İstemci `staleTime`: 5 dk.
- Kabul ve ret sonrası invalidate edilecekler:

| Aksiyon | Invalidate |
|---|---|
| Kabul, `kind = 1` | Öneriler, abonelik listesi |
| Kabul, `kind = 2` | Öneriler, tekrarlayan işlem listesi |
| Ret | Öneriler |

```ts
export const recurringSuggestionKeys = {
  all: ['recurring-suggestions'] as const,
};
```

---

## 9. Bilinen sınırlamalar

| Sınırlama | Kullanıcıya etkisi |
|---|---|
| Sadece haftalık, aylık, yıllık | İki haftada bir veya üç ayda bir ödemeler önerilmez |
| Farklı yazılan isimler ayrı sayılır ("Netflix" / "Netflx") | Bazı tekrarlar yakalanmaz |
| Kabul edilen serinin geçmiş işlemleri seriyle ilişkilendirilmez | Abonelik detayında geçmiş ödemeler görünmez; işlemler listesinde durmaya devam eder |
| Reddetme kalıcıdır | Yanlışlıkla reddedilen öneri geri getirilemez; kullanıcı aboneliği elle ekleyebilir |
| Tür değiştirilemez | Gider önerisi tekrarlayan işleme çevrilemez; kullanıcı reddedip elle oluşturabilir |

---

## 10. Kabul / test senaryoları

### Liste

- [ ] Öneri yokken dashboard kartı ve sayfa bölümleri görünmüyor
- [ ] Abonelikler sayfası sadece `kind = 1`, tekrarlayan işlemler sayfası sadece `kind = 2` gösteriyor
- [ ] Değişken tutarlı öneride "~" ve "Tutar her ay değişiyor" notu var
- [ ] "Son ödemeler" açılınca `recentTransactions` listeleniyor
- [ ] `confidence` kullanıcıya gösterilmiyor

### Kabul

- [ ] Yüksek güven + sabit tutar: tek tıkla kabul, toast ve "Düzenle" bağlantısı çalışıyor
- [ ] Orta güven: onay formu açılıyor, alanlar öneriyle dolu
- [ ] Tarih seçicide bugün ve öncesi seçilemiyor
- [ ] Sadece değiştirilen alanlar gönderiliyor
- [ ] Abonelikte "Tutar her ay değişiyor" seçilince `amount: null` gidiyor
- [ ] Kabul sonrası ilgili abonelik / tekrarlayan işlem listesinde yeni kayıt görünüyor
- [ ] Gelir önerisi kabul edildikten sonra geçmiş aylar için mükerrer işlem oluşmuyor

### Ret ve hatalar

- [ ] "Şimdi değil" kartı kaldırıyor; sayfa yenilenince geri gelmiyor
- [ ] Başka cihazda karar verilmiş öneride hata gösterilmeden kart kaldırılıyor
- [ ] Silinmiş etiketle kabul denemesinde etiket hatası gösteriliyor

### Bildirim

- [ ] Push'a tıklayınca ilgili öneri açılıyor
- [ ] Öneri artık yoksa Abonelikler sayfasına gidiliyor
