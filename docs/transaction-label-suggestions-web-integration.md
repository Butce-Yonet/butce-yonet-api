# İşlem Etiketi Önerisi: Web Entegrasyon Dokümanı

| | |
|---|---|
| **Hedef kitle** | Web (frontend) ekibi |
| **API sürümü** | `feature/ai` branch'i (açılacak) |
| **Endpoint** | `POST {API_BASE_URL}/api/transactions/label-suggestions` |
| **Kimlik doğrulama** | Diğer endpoint'lerle aynı: `Authorization: Bearer <access_token>` |
| **Durum** | Tasarım. Backend henüz yazılmadı; sözleşme bu dokümana göre uygulanacak |
| **İlgili doküman** | Backend tasarımı için [`transaction-label-suggestions.md`](./transaction-label-suggestions.md), ortak API kuralları için [`budget-limits-web-integration.md`](./budget-limits-web-integration.md) |

> Yanıt zarfı, PascalCase hata gövdeleri, sayısal enum'lar ve `ApiError` / `classifyError` yapısı bütçe dokümanıyla **aynıdır** ([bölüm 2](./budget-limits-web-integration.md#2-genel-kurallar-ve-dikkat-edilecekler), [bölüm 6](./budget-limits-web-integration.md#6-örnek-api-istemcisi)). Burada tekrar edilmez.

---

## İçindekiler

1. [Hızlı başlangıç](#1-hızlı-başlangıç)
2. [Kavramlar](#2-kavramlar)
3. [TypeScript tipleri](#3-typescript-tipleri)
4. [Endpoint referansı](#4-endpoint-referansı)
5. [Hata yönetimi](#5-hata-yönetimi)
6. [Ekran ve UX kılavuzu](#6-ekran-ve-ux-kılavuzu)
7. [İstek zamanlaması](#7-istek-zamanlaması)
8. [Bilinen sınırlamalar](#8-bilinen-sınırlamalar)
9. [Kabul / test senaryoları](#9-kabul--test-senaryoları)

---

## 1. Hızlı başlangıç

Kullanıcı işlem formuna ad yazarken sunucudan etiket önerisi alınır ve etiket seçicide gösterilir:

> İşlem adı: **Migros** → Önerilen: **[Market]**

```http
POST /api/transactions/label-suggestions
{ "name": "Migros", "transactionType": 1 }
```

```json
{
  "data": {
    "source": 1,
    "suggestions": [
      { "label": { "id": 3, "name": "Market", "colorCode": "#4CAF50" }, "confidence": 0.9 }
    ]
  },
  "messages": [],
  "isSuccess": true
}
```

Kullanıcı öneriye dokunursa etiket seçilir. Kayıt mevcut `POST /api/transactions` ile, seçilen etiket id'leri `labels` alanında gönderilerek yapılır. **Kayıt akışında hiçbir şey değişmiyor.**

---

## 2. Kavramlar

| Kavram | Açıklama |
|---|---|
| **Öneri** | Kullanıcının mevcut etiketlerinden biri. Sunucu yeni etiket önermez, sadece kullanıcının görebildiği etiketlerden seçer |
| **Kaynak (`source`)** | `0` Öneri yok, `1` Kullanıcının geçmişi (bu adla daha önce böyle etiketlemiş), `2` AI |
| **Güven (`confidence`)** | 0–1 arası. Sadece sıralama ve görsel vurgu için. Kullanıcıya sayı olarak **gösterilmez** |
| **Otomatik atama** | Yok. Öneri, kullanıcı dokunana kadar seçilmiş sayılmaz |

Sunucu AI hatası, kota, timeout gibi durumlarda hata değil **boş liste** döner. Web tarafının bu durumları ayırt etmesine gerek yok.

---

## 3. TypeScript tipleri

```ts
// UserLabelDto, ApiEnvelope<T> bütçe dokümanındakiyle aynıdır.

export enum LabelSuggestionSource {
  None = 0,
  History = 1,
  Ai = 2,
}

export enum SuggestibleTransactionType {   // TransactionTypes'ın bu formda kullanılan kısmı
  Income = 0,
  Expense = 1,
}

export interface LabelSuggestionRequest {
  name: string;                            // 1–100 karakter, kullanıcının yazdığı haliyle
  transactionType: SuggestibleTransactionType;
}

export interface LabelSuggestionDto {
  label: UserLabelDto;
  confidence: number;                      // 0–1
}

export interface LabelSuggestionsDto {
  source: LabelSuggestionSource;
  suggestions: LabelSuggestionDto[];       // güvene göre sıralı, en fazla 3, boş olabilir
}
```

---

## 4. Endpoint referansı

### 4.1 Etiket önerisi al

```http
POST /api/transactions/label-suggestions
Content-Type: application/json

{
  "name": "MIGROS SANAL POS 3421",
  "transactionType": 1
}
```

| Alan | Tip | Zorunlu | Kural |
|---|---|---|---|
| `name` | string | Evet | 1–100 karakter. Kırpmayın, kullanıcının yazdığı gibi gönderin; normalizasyonu sunucu yapar |
| `transactionType` | number | Evet | `0` Gelir, `1` Gider. `2` (Birikim) 400 döner |

**200 — öneri var (AI):**

```json
{
  "data": {
    "source": 2,
    "suggestions": [
      { "label": { "id": 3, "name": "Market", "colorCode": "#4CAF50" }, "confidence": 0.93 },
      { "label": { "id": 9, "name": "Ev", "colorCode": "#795548" }, "confidence": 0.64 }
    ]
  },
  "messages": [],
  "isSuccess": true
}
```

**200 — öneri yok:**

```json
{
  "data": { "source": 0, "suggestions": [] },
  "messages": [],
  "isSuccess": true
}
```

Beklenen süre: geçmiş ve önbellekten gelen cevaplarda < 100 ms, canlı AI çağrısında genelde 0,5–2 sn, en fazla ~3 sn (sunucu tarafı timeout).

---

## 5. Hata yönetimi

| Durum | HTTP | İstemci davranışı |
|---|---|---|
| Validasyon (`name` boş veya > 100 karakter, `transactionType = 2`) | 400 | **Sessizce yoksay.** Form zaten kendi validasyonunu gösteriyor |
| Oturum düştü | 401 | Mevcut genel 401 akışı |
| Ağ hatası, 5xx | — | Sessizce yoksay, öneri alanını gizle |
| İstek iptal edildi (`AbortError`) | — | Yoksay ([7](#7-istek-zamanlaması)) |

Bu özellik yardımcıdır: **hiçbir hata kullanıcıya gösterilmez** ve formun kaydedilmesini engellemez.

Bütçe dokümanındaki `request` yardımcısı ([bölüm 6](./budget-limits-web-integration.md#6-örnek-api-istemcisi)) `BASE` yerine `/api/transactions` köküyle kullanılır:

```ts
export async function fetchLabelSuggestions(
  req: LabelSuggestionRequest,
  signal: AbortSignal,
): Promise<LabelSuggestionDto[]> {
  try {
    const data = await request<LabelSuggestionsDto>('/label-suggestions', {
      method: 'POST',
      body: JSON.stringify(req),
      signal,
    });
    return data?.suggestions ?? [];
  } catch {
    return []; // 400, 5xx, ağ hatası ve AbortError: hepsi sessizce yoksayılır
  }
}
```

---

## 6. Ekran ve UX kılavuzu

### 6.1 Nerede gösterilir

| Yer | Gösterim |
|---|---|
| **İşlem ekleme formu** | Etiket seçicinin hemen üstünde "Önerilen" satırı |
| **İşlem düzenleme formu** | Sadece işlemin **hiç etiketi yoksa** ve kullanıcı adı değiştirirse |
| **Çok satırlı işlem girişi** | Her satır için ayrı istek; satırın etiket hücresinde küçük öneri çipleri |

Etiketi zaten seçilmiş bir işlem için öneri gösterilmez.

### 6.2 Öneri satırı

```
İşlem adı   [ MIGROS SANAL POS 3421        ]

Önerilen:   ( ✦ Market )  ( ✦ Ev )
Etiketler   [ Etiket seç...              ▾ ]
```

| Öğe | Kural |
|---|---|
| Çip | Etiketin adı ve rengi (`colorCode`), mevcut etiket çipleriyle aynı bileşen, kesikli kenarlık veya hafif saydam arka plan ile "henüz seçilmedi" görünümü |
| İkon | `source = 2` (AI) ise küçük bir ✦ ikonu. `source = 1` ise ikon yok (kullanıcının kendi geçmişi) |
| İpucu (tooltip) | `source = 1`: *"Daha önce bu adla böyle etiketlemiştin."* `source = 2`: *"İşlem adına göre önerildi."* |
| Sıra | Gelen sırayla (güvene göre sıralı) |
| Dokunma | Etiket seçilir, çip öneri satırından kalkar ve seçili etiketler arasında görünür |
| Öneri yoksa | Satır hiç gösterilmez (yer kaplamaz, "öneri yok" yazmaz) |

### 6.3 Kurallar

- Öneri **önceden seçili gelmez**. Kullanıcı dokunmadan kaydederse işlem etiketsiz kaydedilir (bugünkü davranış).
- Kullanıcı etiketi kendisi seçerse öneri satırı kapanır.
- Kullanıcı bir öneriyi seçip sonra kaldırırsa, o öneri aynı form oturumunda tekrar gösterilmez.
- Yükleniyor durumu için spinner gösterilmez. Cevap gelince satır yumuşak bir geçişle belirir. Cevap gelmeden kullanıcı kaydederse sorun yok.
- Klavye: öneri çipleri Tab ile erişilebilir olmalı, Enter/Space ile seçilir.

---

## 7. İstek zamanlaması

| Kural | Değer | Neden |
|---|---|---|
| Debounce | 400 ms | Her tuş vuruşunda istek atmamak için |
| Minimum uzunluk | Kırpılmış ad en az 3 karakter | Daha kısa adlar anlamlı öneri üretmez |
| Önceki isteği iptal et | `AbortController` | Eski isteğin cevabı yenisinin üstüne yazılmasın |
| Bayat cevabı at | Cevap geldiğinde ad değişmişse cevabı kullanma | İptal edilemeyen durumlar için ek güvence |
| İstemci önbelleği | Form oturumu boyunca `(name.trim().toLowerCase(), transactionType)` → cevap | Kullanıcı silip yeniden yazınca tekrar istek atmamak için |
| Tetikleyiciler | Ad değişince ve işlem tipi (gelir/gider) değişince | Tip, öneriyi etkiler |
| Tetiklememe | Etiket zaten seçiliyse | Gereksiz istek |

```ts
function useLabelSuggestions(name: string, type: SuggestibleTransactionType, hasLabels: boolean) {
  const [suggestions, setSuggestions] = useState<LabelSuggestionDto[]>([]);
  const cache = useRef(new Map<string, LabelSuggestionDto[]>());

  useEffect(() => {
    const trimmed = name.trim();
    if (hasLabels || trimmed.length < 3) { setSuggestions([]); return; }

    const key = `${type}:${trimmed.toLocaleLowerCase('tr-TR')}`;
    const cached = cache.current.get(key);
    if (cached) { setSuggestions(cached); return; }

    const controller = new AbortController();
    const timer = setTimeout(async () => {
      const result = await fetchLabelSuggestions({ name: trimmed, transactionType: type }, controller.signal);
      if (controller.signal.aborted) return;
      cache.current.set(key, result);
      setSuggestions(result);
    }, 400);

    return () => { clearTimeout(timer); controller.abort(); };
  }, [name, type, hasLabels]);

  return suggestions;
}
```

---

## 8. Bilinen sınırlamalar

| Sınırlama | Etki |
|---|---|
| Sadece kullanıcının mevcut etiketleri önerilir | Uygun etiket yoksa öneri gelmez. "Yeni etiket oluştur" önerisi yok |
| AI katmanı kullanıcının açık rızasına bağlı | Rıza vermemiş kullanıcılar sadece geçmişe dayalı öneri görür. Rıza ekranı ayrıca tasarlanacak ([backend › 9](./transaction-label-suggestions.md#9-gizlilik-ve-kvkk)) |
| Kullanıcı başına günlük AI limiti var | Çok fazla yeni ad giren kullanıcı gün içinde bir noktadan sonra sadece geçmişe dayalı öneri alır |
| Kabul / ret ölçülmüyor | Şimdilik istemciden ek alan gönderilmiyor |

---

## 9. Kabul / test senaryoları

### Öneri

- [ ] "Migros" yazınca 400 ms sonra tek istek atılıyor, *Market* önerisi görünüyor.
- [ ] Hızlı yazarken ("M", "Mi", "Mig", "Migr"...) sadece son ad için istek tamamlanıyor, önceki istekler iptal ediliyor.
- [ ] 2 karakterlik adda istek atılmıyor.
- [ ] Gelir/gider değiştirilince yeni istek atılıyor.
- [ ] Ad silinip aynı ad tekrar yazılınca istek atılmıyor (istemci önbelleği).
- [ ] AI kaynaklı öneride ✦ ikonu ve doğru tooltip görünüyor, geçmiş kaynaklıda ikon yok.

### Seçim ve kayıt

- [ ] Öneriye dokununca etiket seçiliyor ve `POST /api/transactions` isteğinin `labels` alanında gidiyor.
- [ ] Öneriye dokunmadan kaydedilen işlem etiketsiz kaydediliyor.
- [ ] Etiket elle seçildiğinde öneri satırı kapanıyor.
- [ ] Seçilip kaldırılan öneri aynı formda tekrar çıkmıyor.
- [ ] Etiketi olan bir işlemi düzenlerken öneri isteği atılmıyor.

### Hatalar

- [ ] Endpoint 500 dönünce form normal çalışıyor, hata mesajı gösterilmiyor.
- [ ] Ağ kapalıyken form normal çalışıyor.
- [ ] Cevap 3 sn gecikirken kullanıcı kaydedebiliyor; geç gelen cevap kapanmış forma uygulanmıyor.
