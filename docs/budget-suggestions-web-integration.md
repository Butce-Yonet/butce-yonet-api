# Bütçe Önerisi: Web Entegrasyon Dokümanı

| | |
|---|---|
| **Hedef kitle** | Web (frontend) ekibi |
| **API sürümü** | `feature/budget-suggestions` branch'i (açılacak) |
| **Base route** | `{API_BASE_URL}/api/budgets/suggestions` |
| **Kimlik doğrulama** | Diğer endpoint'lerle aynı: `Authorization: Bearer <access_token>` |
| **Durum** | Tasarım. Backend henüz yazılmadı; sözleşme bu dokümana göre uygulanacak |
| **İlgili doküman** | Backend tasarımı için [`budget-suggestions.md`](./budget-suggestions.md), bütçe API'si ve ortak kurallar için [`budget-limits-web-integration.md`](./budget-limits-web-integration.md) |

> Bu doküman yalnızca öneri endpoint'ini ve onu kullanan ekranları anlatır. Yanıt zarfı, PascalCase hata gövdeleri, sayısal enum'lar, saat dilimsiz tarihler ve tutar biçimlendirme kuralları bütçe dokümanıyla **aynıdır** ([bölüm 2](./budget-limits-web-integration.md#2-genel-kurallar-ve-dikkat-edilecekler)). Burada tekrar edilmez.

---

## İçindekiler

1. [Hızlı başlangıç](#1-hızlı-başlangıç)
2. [Öneri nasıl hesaplanır](#2-öneri-nasıl-hesaplanır)
3. [TypeScript tipleri](#3-typescript-tipleri)
4. [Endpoint referansı](#4-endpoint-referansı)
5. [Hata yönetimi](#5-hata-yönetimi)
6. [Ekran ve UX kılavuzu](#6-ekran-ve-ux-kılavuzu)
7. [Veri tazeliği ve cache](#7-veri-tazeliği-ve-cache)
8. [Bilinen sınırlamalar](#8-bilinen-sınırlamalar)
9. [Kabul / test senaryoları](#9-kabul--test-senaryoları)

---

## 1. Hızlı başlangıç

**Ne işe yarar:** Kullanıcı bütçe oluştururken limiti tahmin etmek zorunda kalmaz. Sunucu, son tamamlanmış dönemlerdeki gerçek harcamaya bakıp her etiket ve genel bütçe için bir limit önerir:

> *Son 3 ayda Market'e ortalama 4.427 ₺ harcadın. **4.700 ₺** öneriyoruz.*

**Kavramlar:**

- **Öneri (`suggestedAmount`)**: Ortalama harcamanın %5 üstü, yuvarlanmış. Kullanıcıyı ilk hafta uyarıya düşürmeyecek gerçekçi limit.
- **Tasarruf önerisi (`savingAmount`)**: Ortalamanın %10 altı, yuvarlanmış. Harcamasını azaltmak isteyen kullanıcı için.
- **Güven (`confidence`)**: Önerinin ne kadar güvenilir olduğu. Az veri veya çok dalgalı harcamada düşüktür.
- Öneriler **bilgi amaçlıdır**; bütçe yine mevcut `POST /api/budgets` ile oluşturulur. Yeni bir "oluştur" endpoint'i yoktur.

**En kısa akış:**

```http
# 1) Kullanıcı form'da para birimini seçti → önerileri al
GET /api/budgets/suggestions?currencyId=1

# 2) Kullanıcı Market'i seçti → yanıttaki Market önerisiyle limit alanını doldur

# 3) Kaydet (mevcut endpoint)
POST /api/budgets
{ "userLabelId": 12, "amount": 4700, "currencyId": 1, "periodStartDay": 1 }
```

---

## 2. Öneri nasıl hesaplanır

Kurallar sunucudadır; istemci hesaplama yapmaz. Bu bölüm, kullanıcıya gösterilecek açıklama metinlerini doğru yazabilmeniz için var.

1. **Analiz edilen dönemler:** Aktif dönem **hariç**, son `periodCount` tamamlanmış dönem (varsayılan 3). Dönemler `periodStartDay`'e göre kesilir; kural bütçe dönemleriyle aynıdır.
2. **Kapsanan dönemler:** Kullanıcının uygulamadaki ilk kaydından (gelir veya gider) **önce başlayan** dönemler sayılmaz. Uygulamayı 6 hafta önce kullanmaya başlayan biri için 3 dönem istense bile 1 dönem kapsanır. Böylece "henüz uygulamayı kullanmıyordum" ayları ortalamayı düşürmez.
3. **Ortalama:** Kapsanan dönemlerin harcama ortalaması. O etikete hiç harcama yapılmayan dönem `0` olarak ortalamaya **girer**.
4. **Öneri:** `ortalama × 1,05`, aşağıdaki adıma **yukarı** yuvarlanır.
5. **Tasarruf önerisi:** `ortalama × 0,90`, aynı adıma **aşağı** yuvarlanır. Sonuç `0` olursa `null` döner.
6. **Güven:**

| `confidence` | Koşul |
|---|---|
| `3` (High) | En az 3 kapsanan dönem ve dalgalanma (değişim katsayısı) ≤ 0,35 |
| `2` (Medium) | En az 2 kapsanan dönem ve dalgalanma ≤ 0,75 |
| `1` (Low) | Diğer her durum (1 dönem veya çok dalgalı harcama) |

**Yuvarlama adımı** (ortalamaya göre):

| Ortalama | Adım | Örnek: ortalama → öneri |
|---|---|---|
| < 1.000 | 50 | 612 → 650 |
| 1.000 – 9.999 | 100 | 4.427 → 4.700 |
| 10.000 – 99.999 | 500 | 13.650 → 14.500 |
| ≥ 100.000 | 1.000 | 128.300 → 135.000 |

**Hangi kalemler döner:**

- Seçilen para biriminde, analiz edilen dönemlerde **en az bir gideri olan** her etiket.
- **Genel bütçe** önerisi (tüm giderler), en az bir gider varsa.
- Sadece gelir içeren etiketler dönmez.

---

## 3. TypeScript tipleri

```ts
// CurrencyDto, UserLabelDto ve ApiEnvelope<T> bütçe dokümanındakiyle aynıdır.

export enum SuggestionConfidence {
  Low = 1,
  Medium = 2,
  High = 3,
}

export interface SuggestionPeriodDto {
  periodStart: string;   // "YYYY-MM-DDT00:00:00"
  periodEnd: string;     // dahil
  spentAmount: number;
}

export interface ExistingBudgetRefDto {
  id: number;
  amount: number;        // bugünkü limit
}

export interface BudgetSuggestionItemDto {
  label: UserLabelDto | null;      // genel öneride null
  isGeneral: boolean;
  averageAmount: number;           // kapsanan dönemlerin ortalaması
  minAmount: number;
  maxAmount: number;
  suggestedAmount: number;
  savingAmount: number | null;
  confidence: SuggestionConfidence;
  history: SuggestionPeriodDto[];  // kapsanan dönemler, eskiden yeniye
  existingBudget: ExistingBudgetRefDto | null; // aynı kapsam + para biriminde bütçe varsa
}

export interface BudgetSuggestionsDto {
  currency: CurrencyDto;
  periodStartDay: number;
  requestedPeriodCount: number;    // istenen dönem sayısı
  coveredPeriodCount: number;      // veri olan dönem sayısı (0..requested)
  items: BudgetSuggestionItemDto[];
}

export interface GetBudgetSuggestionsParams {
  currencyId: number;              // zorunlu
  periodStartDay?: number;         // 1-28, varsayılan 1
  periodCount?: number;            // 1-6, varsayılan 3
}
```

---

## 4. Endpoint referansı

| Method | Route | Açıklama |
|---|---|---|
| `GET` | [`/api/budgets/suggestions`](#41-önerileri-getir) | Bir para birimi için genel ve etiket bazlı bütçe önerileri |

### 4.1 Önerileri getir

```http
GET /api/budgets/suggestions?currencyId=1&periodStartDay=1&periodCount=3
```

| Query | Tip | Zorunlu | Açıklama |
|---|---|---|---|
| `currencyId` | number | Evet | `> 0`, mevcut bir para birimi |
| `periodStartDay` | number | Hayır | 1–28, varsayılan `1`. Formda seçilen başlangıç günüyle **aynı** gönderin |
| `periodCount` | number | Hayır | 1–6, varsayılan `3`. Analiz edilecek tamamlanmış dönem sayısı |

**200 OK** (bugün 18 Kasım 2026, `periodStartDay = 1`: Ağustos, Eylül, Ekim analiz edilir)

```json
{
  "data": {
    "currency": { "id": 1, "code": "TRY", "name": "Türk Lirası", "symbol": "₺", "isSymbolRight": true, "rank": 1 },
    "periodStartDay": 1,
    "requestedPeriodCount": 3,
    "coveredPeriodCount": 3,
    "items": [
      {
        "label": null,
        "isGeneral": true,
        "averageAmount": 13650,
        "minAmount": 12950,
        "maxAmount": 14800,
        "suggestedAmount": 14500,
        "savingAmount": 12000,
        "confidence": 3,
        "history": [
          { "periodStart": "2026-08-01T00:00:00", "periodEnd": "2026-08-31T00:00:00", "spentAmount": 13200 },
          { "periodStart": "2026-09-01T00:00:00", "periodEnd": "2026-09-30T00:00:00", "spentAmount": 14800 },
          { "periodStart": "2026-10-01T00:00:00", "periodEnd": "2026-10-31T00:00:00", "spentAmount": 12950 }
        ],
        "existingBudget": { "id": 3, "amount": 20000 }
      },
      {
        "label": { "id": 12, "name": "Market", "colorCode": "#4CAF50" },
        "isGeneral": false,
        "averageAmount": 4426.67,
        "minAmount": 3980,
        "maxAmount": 4890,
        "suggestedAmount": 4700,
        "savingAmount": 3900,
        "confidence": 3,
        "history": [
          { "periodStart": "2026-08-01T00:00:00", "periodEnd": "2026-08-31T00:00:00", "spentAmount": 3980 },
          { "periodStart": "2026-09-01T00:00:00", "periodEnd": "2026-09-30T00:00:00", "spentAmount": 4410 },
          { "periodStart": "2026-10-01T00:00:00", "periodEnd": "2026-10-31T00:00:00", "spentAmount": 4890 }
        ],
        "existingBudget": { "id": 7, "amount": 5000 }
      },
      {
        "label": { "id": 18, "name": "Seyahat", "colorCode": "#2196F3" },
        "isGeneral": false,
        "averageAmount": 2000,
        "minAmount": 0,
        "maxAmount": 6000,
        "suggestedAmount": 2100,
        "savingAmount": 1800,
        "confidence": 1,
        "history": [
          { "periodStart": "2026-08-01T00:00:00", "periodEnd": "2026-08-31T00:00:00", "spentAmount": 6000 },
          { "periodStart": "2026-09-01T00:00:00", "periodEnd": "2026-09-30T00:00:00", "spentAmount": 0 },
          { "periodStart": "2026-10-01T00:00:00", "periodEnd": "2026-10-31T00:00:00", "spentAmount": 0 }
        ],
        "existingBudget": null
      }
    ]
  },
  "messages": [],
  "isSuccess": true
}
```

**Notlar:**

- **Sıralama sunucuda yapılır:** önce genel öneri, sonra `averageAmount`'a göre azalan. Bu sırayı koruyun.
- **Veri yoksa** (`coveredPeriodCount = 0`, örneğin ilk ayındaki kullanıcı) `items: []` döner. Bu bir hata değildir; formda öneri alanını gizleyin.
- `history` sadece **kapsanan** dönemleri içerir. `coveredPeriodCount < requestedPeriodCount` ise eleman sayısı da azdır.
- `existingBudget` doluysa o kapsam ve para birimi için zaten bütçe vardır. Yeni bütçe **oluşturulamaz** (sunucu `Record Already Exists` döner); sadece düzenleme akışında kullanın ([bölüm 6.3](#63-düzenleme-formu-limit-uyumu)).
- Tutarlar en fazla 2 ondalık içerir. `averageAmount` küsuratlı olabilir; `suggestedAmount` ve `savingAmount` her zaman yuvarlanmış tam değerdir.

---

## 5. Hata yönetimi

Bütçe dokümanındaki sınıflandırma ve `normalizeEnvelope` aynen kullanılır ([bölüm 5](./budget-limits-web-integration.md#5-hata-yönetimi), [bölüm 6](./budget-limits-web-integration.md#6-örnek-api-istemcisi)).

| Durum | HTTP | `Messages` | İstemci davranışı |
|---|---|---|---|
| `currencyId` eksik / `<= 0`, `periodStartDay` 1–28 dışında, `periodCount` 1–6 dışında | 400 | FluentValidation mesajları | Geliştirici hatası; öneri alanını gizle, logla |
| Para birimi bulunamadı | 404 | `["Record Not Found"]` | Öneri alanını gizle |
| Token yok / süresi dolmuş | 401 | boş | Normal oturum akışı |
| Ağ hatası / 5xx | — | — | Öneri alanını sessizce gizle; form çalışmaya devam etsin |

> Öneri **yardımcı** bir özelliktir. Endpoint hata verirse kullanıcı bütçeyi yine elle oluşturabilmeli; hata mesajı göstermeyin, formu engellemeyin.

---

## 6. Ekran ve UX kılavuzu

Öneri üç yerde kullanılır.

### 6.1 Oluşturma formu: limit alanını doldurma

Bütçe dokümanındaki form ([bölüm 8.3](./budget-limits-web-integration.md#83-oluşturma--düzenleme-formu)) aynen kalır; sadece "Aylık limit" alanının altına öneri bloğu eklenir.

**Ne zaman istek atılır:** Para birimi seçildiğinde ve dönem başlangıç günü değiştiğinde. Kapsam (etiket) değişince **yeni istek atılmaz**; aynı yanıttan ilgili kalem seçilir.

```ts
function findSuggestion(dto: BudgetSuggestionsDto, userLabelId: number | null) {
  return dto.items.find(i =>
    userLabelId == null ? i.isGeneral : i.label?.id === userLabelId) ?? null;
}
```

**Gösterim:**

```
Aylık limit   [ 4.700 ₺          ]

Son 3 ayda ortalama 4.427 ₺ harcadın (3.980 ₺ – 4.890 ₺).
[ Önerilen 4.700 ₺ ]  [ Tasarruf 3.900 ₺ ]
```

| Kural | Detay |
|---|---|
| Otomatik doldurma | Limit alanı **boşsa** ve kullanıcı henüz yazmadıysa `suggestedAmount` ile doldurulur. Kullanıcı bir değer yazdıysa üzerine **yazılmaz** |
| Çipler | "Önerilen" ve "Tasarruf" çiplerine basınca alan o değerle dolar. `savingAmount` `null` ise tasarruf çipi gösterilmez |
| Dönem sayısı metni | "Son {coveredPeriodCount} ayda". `coveredPeriodCount = 1` ise "Geçen ay" |
| Düşük güven (`1`) | Metne ek: *"Harcaman aydan aya çok değişiyor, öneriyi kontrol et."* Otomatik doldurma **yapılmaz**, sadece çipler gösterilir |
| Orta güven (`2`) | Normal gösterim, otomatik doldurma yapılır |
| Kalem yoksa | (Etikete hiç harcama yok veya `items: []`) Öneri bloğu tamamen gizlenir |
| `existingBudget` dolu | Bu kapsam zaten form'da devre dışıdır (bütçe dokümanı kuralı); öneri gösterilmez |

Ortalamayı **tam sayıya** yuvarlayarak gösterin (`4.426,67` değil `4.427`).

### 6.2 Boş durum: önerilen bütçeler

Kullanıcının hiç bütçesi yoksa ([bütçe dokümanı bölüm 8.1](./budget-limits-web-integration.md#81-bütçe-listesi)) boş durum ekranında önerileri listeleyip tek seferde oluşturma imkânı verin.

**Akış:**

1. Para birimi: kullanıcının en çok kullandığı para birimi (yoksa `rank` en küçük olan). `GET /api/budgets/suggestions?currencyId=…`
2. `existingBudget === null` olan ilk **5** kalemi listele (genel + 4 etiket). Her satırda etiket rengi/adı, `suggestedAmount` (düzenlenebilir) ve bir onay kutusu.
3. Varsayılan seçim: `confidence >= 2` olanlar seçili, `1` olanlar seçili değil.
4. "Seçilenleri oluştur" → her seçili kalem için **sırayla** `POST /api/budgets`.

```ts
async function createSelected(
  currencyId: number, periodStartDay: number,
  rows: { userLabelId: number | null; amount: number }[],
) {
  const results = [];
  for (const r of rows) {                       // sırayla: hata takibi kolay, sunucuyu zorlamaz
    try {
      await api.createBudget({ userLabelId: r.userLabelId, amount: r.amount, currencyId, periodStartDay });
      results.push({ ...r, ok: true });
    } catch (e) {
      // ApiError ve kind değerleri bütçe dokümanı bölüm 5.3 / 6'dakiyle aynı
      const ok = e instanceof ApiError && e.kind === 'alreadyExists'; // zaten varsa başarılı say
      results.push({ ...r, ok });
    }
  }
  return results;
}
```

- Toplu oluşturma endpoint'i **yoktur**; kısmi başarı mümkündür. Bittiğinde "4 bütçe oluşturuldu, 1 bütçe oluşturulamadı" gibi bir özet gösterin ve listeyi yenileyin.
- Genel ve etiket bütçeleri birlikte oluşturuluyorsa etiket önerilerinin toplamı genel öneriyi geçebilir ([bölüm 8](#8-bilinen-sınırlamalar)). Bu normaldir; uyarı göstermeyin.

### 6.3 Düzenleme formu: limit uyumu

Mevcut bir bütçeyi düzenlerken aynı yanıttaki `existingBudget.id === budget.id` olan kalem kullanılır. Limit, gerçek harcamaya göre çok düşük veya çok yüksekse tek satırlık bir ipucu gösterin:

| Koşul | Mesaj | Aksiyon |
|---|---|---|
| `amount < averageAmount × 0,9` | *"Son 3 ayda ortalama 6.200 ₺ harcadın; bu limit her ay aşılıyor olabilir."* | "6.500 ₺ yap" çipi (`suggestedAmount`) |
| `amount > averageAmount × 1,5` | *"Son 3 ayda ortalama 2.100 ₺ harcadın; limitin oldukça yüksek."* | "2.300 ₺ yap" çipi |
| Diğer | Gösterme | — |

`confidence = 1` ise bu ipucu **gösterilmez**.

---

## 7. Veri tazeliği ve cache

- Öneriler yalnızca **tamamlanmış** dönemlere bakar; aktif dönemdeki yeni işlemler sonucu değiştirmez. Bu yüzden bütçe dokümanındaki "işlem sonrası gecikmeli invalidate" kuralı burada **gerekmez**.
- Sonuç ancak dönem değiştiğinde (ör. ayın 1'i) veya kullanıcı geçmiş tarihli bir işlem girdiğinde/sildiğinde değişir.
- İstemci tarafında `staleTime: 10 dk` yeterlidir. Sorgu anahtarına `currencyId`, `periodStartDay` ve `periodCount` girmeli:

```ts
export const suggestionKeys = {
  all: ['budget-suggestions'] as const,
  list: (p: GetBudgetSuggestionsParams) => [...suggestionKeys.all, p] as const,
};
```

- Bütçe oluşturma, güncelleme ve silme sonrasında `existingBudget` alanları değiştiği için `suggestionKeys.all` **hemen** invalidate edilir.
- Sunucu tarafında cache yoktur.

---

## 8. Bilinen sınırlamalar

| Sınırlama | Açıklama |
|---|---|
| Çok etiketli işlemler | Birden fazla etiketi olan bir işlem her etiketin önerisine tam tutarla girer. Etiket önerilerinin toplamı genel öneriyi geçebilir. Genel öneri bu durumdan etkilenmez (bütçe hesabıyla aynı kaynak) |
| Kur çevirisi yok | Sadece seçilen para birimindeki giderler dikkate alınır. Aynı etikete USD ve TRY harcayan kullanıcı iki ayrı öneri görür |
| Mevsimsellik | Son 1–6 dönemin ortalaması kullanılır; Aralık gibi yüksek harcamalı ayları ayrıca tahmin etmez |
| Tek seferlik büyük harcama | Ortalamayı yukarı çeker (yukarıdaki Seyahat örneği). Güven skoru bu durumda düşer; istemci otomatik doldurma yapmaz |
| Limit geçmişi yok | Düzenleme ipucu bugünkü limitle karşılaştırır; geçmişte farklı limitlerin olduğunu bilmez |

---

## 9. Kabul / test senaryoları

### Öneri içeriği

- [ ] 3 aydır aktif kullanıcıda `coveredPeriodCount = 3`, `history` 3 eleman, aktif dönem dahil değil
- [ ] 6 haftalık kullanıcıda `periodCount=3` istense de `coveredPeriodCount = 1`, metin "Geçen ay"
- [ ] İlk ayındaki kullanıcıda `items: []`, formda öneri bloğu yok, form normal çalışıyor
- [ ] Sadece gelir içeren etiket listede yok
- [ ] `periodStartDay = 15` ile dönemler 15'inden 14'üne kesiliyor
- [ ] Genel öneri her zaman ilk sırada

### Form

- [ ] Para birimi seçilince tek istek atılıyor; etiket değişince yeni istek atılmıyor
- [ ] Boş limit alanı öneriyle doluyor; kullanıcının yazdığı değer ezilmiyor
- [ ] `confidence = 1` iken otomatik doldurma yok, uyarı metni var
- [ ] `savingAmount = null` iken tasarruf çipi yok
- [ ] Endpoint 5xx döndüğünde form hata göstermeden çalışıyor

### Boş durum ve toplu oluşturma

- [ ] Sadece `existingBudget === null` kalemler listeleniyor, en fazla 5
- [ ] Düşük güvenli kalemler varsayılan olarak seçili değil
- [ ] Kalemlerden biri zaten varsa (`Record Already Exists`) akış durmuyor, başarılı sayılıyor
- [ ] İşlem sonunda bütçe listesi ve öneri sorgusu yenileniyor

### Düzenleme

- [ ] Limit ortalamanın %90'ının altındaysa "aşılıyor olabilir" ipucu ve çip görünüyor
- [ ] Limit ortalamanın 1,5 katının üstündeyse "oldukça yüksek" ipucu görünüyor
- [ ] Çipe basınca alan güncelleniyor, kaydetmeden önce `PUT` atılmıyor
