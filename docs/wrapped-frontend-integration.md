# Bütçe Yönet Wrapped: Frontend Entegrasyon Dokümanı

| | |
|---|---|
| **Hedef kitle** | Mobil ve web (frontend) ekibi |
| **API sürümü** | `feature/wrapped` branch'i (açılacak) |
| **Base route** | `{API_BASE_URL}/api/wrapped` |
| **Kimlik doğrulama** | Diğer endpoint'lerle aynı: `Authorization: Bearer <access_token>` (`/shared/{token}` hariç) |
| **İlgili doküman** | Backend tasarımı ve gerekçeler için [`wrapped.md`](./wrapped.md) |

---

## İçindekiler

1. [Genel bakış](#1-genel-bakış)
2. [API kullanımı](#2-api-kullanımı)
3. [Kart render](#3-kart-render)
4. [Lokalizasyon ve formatlama](#4-lokalizasyon-ve-formatlama)
5. [Paylaşım](#5-paylaşım)
6. [Deep link, analitik ve QA](#6-deep-link-analitik-ve-qa)

---

## 1. Genel bakış

Mobil uygulama, backend'in 1 Ocak 2027'de ürettiği 2026 özetini kart kart, tam ekran hikaye (story) akışı olarak gösterir ve son kartı paylaşılabilir görsele çevirir. Backend sadece kod ve sayı döner; tüm metin, renk ve animasyon istemcidedir.

Kullanıcı akışı:

1. Kullanıcı bir giriş noktasından Wrapped ekranını açar.
2. Uygulama `GET /api/wrapped/2026` çağırır ve `status`'a göre ekran seçer.
3. `ready` ise kartlar sırayla gösterilir; ilk kart göründüğünde `POST /viewed` çağrılır.
4. Son kart (Persona) paylaşım butonunu gösterir.

| Giriş noktası | Ne zaman | Davranış |
| --- | --- | --- |
| Push bildirimi | 1 Ocak'tan itibaren, 11:00–21:00 dalgaları | Deep link ile doğrudan Wrapped ekranı |
| Mail | Push ile aynı sinyal | Aynı deep link (uygulama yüklü değilse store) |
| Ana sayfa banner'ı | 1–31 Ocak | `status = ready` ise görünür; görüntülendikten sonra küçülür |
| Profil / menü | 1 Ocak'tan sonra kalıcı | "2026 özetim" satırı |

Bildirim herkese aynı anda gitmez; banner, bildirimi henüz almamış kullanıcıların da özete ulaşmasını sağlar.

---

## 2. API kullanımı

Özet tek bir `GET` ile gelir ve durum her zaman `200` + `status` alanıyla bildirilir; istemci HTTP koduna değil `status`'a göre ekran seçer. Tam şema için [`wrapped.md` › API sözleşmesi](./wrapped.md#5-api-sözleşmesi).

| Metot | Yol | Auth | Ne zaman çağrılır |
| --- | --- | --- | --- |
| GET | `/api/wrapped/{year}` | JWT | Wrapped ekranı açılınca; banner görünürlüğü için ana sayfada |
| POST | `/api/wrapped/{year}/viewed` | JWT | İlk kart ekranda göründüğünde, bir kez |
| POST | `/api/wrapped/{year}/share` | JWT | Kullanıcı "Link paylaş"a basınca |
| GET | `/api/wrapped/shared/{token}` | Yok | Sadece public web paylaşım sayfası |

### 2.1 Duruma göre ekran

| Yanıt | Ekran |
| --- | --- |
| `status: ready` | Kart akışı |
| `status: notEligible` | "2027 özetin için şimdiden başla" ekranı + işlem ekle CTA |
| `status: notReady` | "Özetin hazırlanıyor" ekranı; banner gösterilmez |
| 400 | Ekran açılmaz, genel hata |
| Ağ hatası / 5xx | Tekrar dene butonu |

### 2.2 İstek ve yanıt örneği

```http
GET /api/wrapped/2026
Authorization: Bearer <token>
```

```json
{
  "year": 2026,
  "status": "ready",
  "version": 1,
  "currency": { "id": 1, "code": "TRY", "symbol": "₺" },
  "persona": "SAVER",
  "generatedAt": "2027-01-01T00:12:44Z",
  "isShared": false,
  "cards": [
    { "type": "Summary", "data": { "income": 540000, "expense": 380000, "net": 160000, "savingsRate": 0.296, "otherCurrencies": [] } },
    { "type": "TopLabel", "data": { "labelId": 12, "labelName": "Market", "amount": 121600, "share": 0.32 } },
    { "type": "Persona", "data": { "code": "SAVER" } }
  ]
}
```

### 2.3 TypeScript tipleri

```ts
type WrappedStatus = 'ready' | 'notEligible' | 'notReady';

interface WrappedResponse {
  year: number;
  status: WrappedStatus;
  version: number;
  currency: { id: number; code: string; symbol: string };
  persona: string | null;
  generatedAt: string | null; // ISO 8601, UTC
  isShared: boolean;
  cards: WrappedCard[];       // ready dışında boş dizi
}

interface WrappedCard {
  type: string;               // bilinmeyen tipler atlanır
  data: Record<string, unknown>;
}

interface WrappedShareResponse {
  token: string;
  url: string;
}
```

### 2.4 Önbellek

Snapshot dondurulmuş olduğu için `ready` yanıtı `version` ile birlikte cihazda saklanabilir; aynı yıl için tekrar açılışta önce önbellek gösterilir, arka planda yenilenir. `notReady` önbelleğe alınmaz.

---

## 3. Kart render

Kartlar `cards` dizisindeki sırayla gösterilir; istemci sıralamaz, filtrelemez, sadece bilmediği `type`'ı sessizce atlar. Bir kartın gelmemesi (örn. hedefi olmayan kullanıcıda `Goals`) normaldir.

```ts
const renderers: Record<string, (data: any) => JSX.Element> = {
  Summary: SummaryCard,
  TopLabel: TopLabelCard,
  // ...
};

const visibleCards = response.cards.filter(c => c.type in renderers);
```

| `type` | `data` alanları | Önerilen gösterim |
| --- | --- | --- |
| `Summary` | `income`, `expense`, `net`, `savingsRate`, `otherCurrencies[]` (`code`, `expense`) | Üç büyük sayı, birikim oranı halka |
| `TopLabel` | `labelId`, `labelName`, `amount`, `share` | Etiket adı + "harcamaların %32 payı" |
| `TopLabels` | `items[]` (`labelName`, `amount`, `share`) | 5 yatay bar, sıralı gelir |
| `PeakMonth` | `month`, `amount` | Ay adı + tutar |
| `LowestMonth` | `month`, `amount` | Ay adı + tutar |
| `BiggestExpense` | `name`, `amount`, `date` (ISO tarih) | İsim + tutar + tarih |
| `FavoritePlace` | `name` (küçük harf), `count`, `amount` | İlk harfi büyütülür; "84 kez" |
| `SpendingHabit` | `dayOfWeek` (1 = Pazartesi, 7 = Pazar), `share` | Gün adı |
| `Consistency` | `transactionCount`, `longestStreak`, `activeDays` | Üç sayı |
| `Goals` | `completed`, `total`, `saved` | "3 hedeften 2'si tamam" |
| `BudgetDiscipline` | `monthsWithin`, `monthsTracked` | "5 ayın 4'ünde limit içinde" |
| `Subscriptions` | `count`, `yearlyCost` | Yıllık tutar |
| `Persona` | `code` | Son kart, paylaşım butonu burada |

Tüm tutarlar üst seviyedeki `currency` cinsindendir. `labelName`, `name` kullanıcı girdisidir; uzun metinler için tek satır + üç nokta kullanılır.

### 3.1 Persona kodları

| Kod | TR | EN |
| --- | --- | --- |
| `SAVER` | Birikim Ustası | The Saver |
| `GOAL_HUNTER` | Hedef Avcısı | Goal Hunter |
| `DISCIPLINED` | Disiplin Abidesi | The Disciplined |
| `FOODIE` | Gurme | The Foodie |
| `TRAVELER` | Gezgin | The Traveler |
| `BUDGET_KEEPER` | Bütçe Bekçisi | Budget Keeper |
| `BALANCED` | Dengeli Oyuncu | The Balanced |

Bilinmeyen bir persona kodu gelirse `BALANCED` gösterilir. Persona görselleri ve renkleri tasarım ekibinden gelecek.

---

## 4. Lokalizasyon ve formatlama

Kart metinleri uygulamanın kendi çeviri dosyalarında TR ve EN olarak tutulur; backend yalnızca bildirim ve mail metinlerini lokalize eder. Dil, uygulamanın aktif dilinden alınır.

Anahtar önerisi: `wrapped.<card>.<field>`, örneğin:

```json
{
  "wrapped.summary.title": "{year} yılının özeti",
  "wrapped.topLabel.body": "{label}, harcamalarının {share} payını aldı",
  "wrapped.peakMonth.body": "{month} seni yordu",
  "wrapped.persona.SAVER.title": "Birikim Ustası",
  "wrapped.notEligible.title": "2027 özetin için şimdiden başla"
}
```

| Değer | Kaynak alan | Kural | TR örnek | EN örnek |
| --- | --- | --- | --- | --- |
| Tutar | `amount`, `income`, … | `Intl.NumberFormat(locale, { style: 'currency', currency: currency.code })`, büyük kart başlıklarında kesirsiz | 121.600 ₺ | ₺121,600 |
| Oran | `share`, `savingsRate` | ×100, tam sayıya yuvarla; TR'de % önde | %32 | 32% |
| Ay | `month` (1–12) | Lokal ay adı, örn. `toLocaleString(locale, { month: 'long' })` | Ağustos | August |
| Gün | `dayOfWeek` (ISO, 1 = Pazartesi) | Lokal gün adı; JS `getDay()` Pazar = 0 olduğu için dönüştür | Cumartesi | Saturday |
| Tarih | `date` (`YYYY-MM-DD`) | Saat dilimi dönüşümü yapma, string'den parçala | 14 Mart | March 14 |

Türkçede ek uyumu ("%32'si", "Market'e") dinamik değerlerde sorun çıkarır; cümleler eki değişkene bağlamayacak şekilde kurulmalı ("Market, harcamalarının %32 payını aldı").

---

## 5. Paylaşım

Paylaşım görseli cihazda üretilir ve varsayılan olarak tutar içermez; sadece persona, oranlar ve sayılar görünür. Backend görsel üretmez.

### 5.1 Görsel paylaşım (birincil)

1. Persona kartında "Paylaş" butonu, 1080×1920 (story) boyutunda ayrı bir paylaşım görünümü render eder; ekrandaki kartın kendisi kullanılmaz.
2. Görünüm görüntü olarak yakalanır (React Native için örn. `react-native-view-shot`) ve sistem paylaşım menüsü açılır.
3. Görselde uygulama logosu ve mağaza/landing bağlantısı bulunur.

| Alan | Varsayılan | "Tutarları göster" açık |
| --- | --- | --- |
| Persona | Görünür | Görünür |
| Birikim oranı, etiket payları | Görünür | Görünür |
| İşlem sayısı, streak, tamamlanan hedef | Görünür | Görünür |
| Gelir, gider, tutarlar | Gizli | Görünür |
| En büyük harcama ve sık gidilen yer isimleri | Gizli | Gizli |

"Tutarları göster" anahtarı her paylaşımda kapalı başlar; tercih kaydedilmez.

### 5.2 Link paylaşımı (ikincil)

- "Link paylaş" → `POST /api/wrapped/2026/share` → dönen `url` sistem paylaşım menüsüne verilir. Aynı kullanıcı için tekrar çağrı aynı linki döner.
- Public sayfa (web) `GET /api/wrapped/shared/{token}` ile beslenir; yanıt tutar ve isim içermez, bu yüzden sayfa sadece persona ve oran kartlarını gösterir.
- Geçersiz token → 404 → "Bu özet bulunamadı" + uygulamayı indir CTA.
- Sayfanın hangi domain'de sunulacağı açık soru ([`wrapped.md` › Açık sorular](./wrapped.md#72-açık-sorular)).

---

## 6. Deep link, analitik ve QA

Push ve mail aynı hedefe gider: `wrapped/2026`. Uygulama açılınca oturum yoksa önce giriş, sonra Wrapped ekranı gösterilir.

### 6.1 Deep link

| Kanal | Hedef | Not |
| --- | --- | --- |
| Push (FCM) | `data.type = "YearInReviewReady"`, `data.year = "2026"` | Bildirime tıklanınca istemci Wrapped ekranına yönlendirir |
| Mail | Uygulama deep link'i / universal link | Uygulama yüklü değilse mağazaya düşer |
| Public sayfa | "Kendi özetini gör" butonu | Aynı deep link |

FCM payload'ına `type` ve `year` alanlarının eklenmesi backend tarafında dispatch'e yapılacak bir eklemedir; mevcut sinyallerin data alanlarıyla aynı kalıpta olmalı. Uygulamanın URL şeması netleştirilmeli.

### 6.2 Analitik olayları

| Olay | Parametreler | Ne zaman |
| --- | --- | --- |
| `wrapped_opened` | `year`, `source` (`push`, `mail`, `banner`, `menu`) | Ekran açılınca |
| `wrapped_card_viewed` | `year`, `type`, `index` | Her kart görününce |
| `wrapped_completed` | `year`, `persona` | Persona kartına ulaşılınca |
| `wrapped_shared` | `year`, `method` (`image`, `link`), `amountsVisible` | Paylaşım menüsü açılınca |
| `wrapped_not_eligible_cta` | `year` | Uygun olmayan ekrandaki CTA'ya basılınca |

Olaylarda tutar veya etiket adı gönderilmez.

### 6.3 Test ve kabul senaryoları

Backend 12 Aralık'tan itibaren `Wrapped:ForceYear = 2026` ve belirli `UserIds` ile test ortamında gerçek snapshot üretir. QA hesapları bu listeye eklenmeli.

- [ ] `ready`, `notEligible`, `notReady` ekranları ayrı hesaplarla doğrulandı
- [ ] Bilinmeyen `type` içeren yanıt uygulamayı bozmuyor (mock ile)
- [ ] Eksik kartlar (hedefsiz, bütçesiz kullanıcı) akışı bozmuyor
- [ ] TR ve EN'de tutar, oran, ay ve gün formatları doğru
- [ ] Çoklu para birimli hesapta `otherCurrencies` notu görünüyor
- [ ] Paylaşım görselinde varsayılan olarak tutar yok
- [ ] Uzun etiket ve işlem isimleri kesiliyor, taşmıyor
- [ ] Push'a tıklama uygulama kapalıyken ve açıkken Wrapped'a götürüyor
- [ ] Oturum kapalıyken deep link önce girişe, sonra Wrapped'a götürüyor
- [ ] `POST /viewed` sadece bir kez çağrılıyor
- [ ] Dark mode ve küçük ekranlarda kartlar okunuyor

---

## 7. Web uygulaması (butce-yonet-web)

Web istemcisi bu dokümana göre uygulandı:

| Parça | Yer |
| --- | --- |
| Kart akışı | `/wrapped/{year}` (`src/pages/wrapped/index.vue`): dokunma/ok tuşlarıyla ileri-geri, ilk kartta `POST /viewed`, analitik olayları |
| Kart görünümü | `src/components/wrapped/WrappedCardView.vue`; bilinmeyen `type` atlanır (`WRAPPED_CARD_TYPES`) |
| Paylaşım | `WrappedShareSheet.vue`: 1080×1920 görsel Canvas ile cihazda çizilir (`src/utils/wrappedImage.js`), "Tutarları göster" her açılışta kapalı. Link paylaşımı `navigator.share`, yoksa panoya kopyalama |
| Public sayfa | `/wrapped/{token}` (`src/pages/wrapped/shared.vue`), oturum gerektirmez |
| Giriş noktaları | Ana sayfa banner'ı (Ocak, `status = ready`, görüntülendikten sonra küçülür), kullanıcı menüsünde "{yıl} özetim", push tıklaması (`data.type = YearInReviewReady` → `/wrapped/{year}?source=push`) |
| Deep link | Oturum yoksa hedef yol saklanır, girişten sonra oraya dönülür |
| İç test | `VUE_APP_WRAPPED_FORCE_YEAR=2026` menü ve banner'ı Ocak beklemeden açar (backend `Wrapped:ForceYear` ile aynı yıl) |

Public endpoint yanıtı:

```json
{ "year": 2026, "persona": "SAVER", "savingsRate": 0.67, "topLabelShares": [0.56, 0.32, 0.11],
  "transactionCount": 74, "longestStreak": 5, "activeDays": 69, "goalsCompleted": 2 }
```

Kartı olmayan alanlar `null` döner (örn. hedefi olmayan kullanıcıda `goalsCompleted`).

