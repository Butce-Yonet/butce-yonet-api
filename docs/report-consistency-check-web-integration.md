# Rapor Tutarlılık Kontrolü: Web Entegrasyon Dokümanı

| | |
|---|---|
| **Hedef kitle** | Web (frontend) ekibi, destek ekibi |
| **API sürümü** | `feature/report-consistency-check` branch'i (açılacak) |
| **Durum** | Tasarım. Faz 1'de web tarafında geliştirme **yok**; Faz 2 için sözleşme bu dokümanda |
| **İlgili doküman** | Backend tasarımı için [`report-consistency-check.md`](./report-consistency-check.md), ortak API kuralları için [`budget-limits-web-integration.md`](./budget-limits-web-integration.md) |

---

## İçindekiler

1. [Özet](#1-özet)
2. [Faz 1: istemciye etkileri](#2-faz-1-istemciye-etkileri)
3. [Faz 2: "Raporlarımı yeniden hesapla"](#3-faz-2-raporlarımı-yeniden-hesapla)
4. [Destek ekibi için](#4-destek-ekibi-için)
5. [Kabul / test senaryoları](#5-kabul--test-senaryoları)

---

## 1. Özet

Bütçe, kategori raporu, dönem özeti ve bütçe önerisi ekranlarındaki rakamlar sunucuda **rapor tablolarından** geliyor. Bu tablolar nadiren işlem listesiyle uyumsuz kalabiliyor (ör. etiketsiz bir işleme sonradan etiket eklendiğinde). Yeni gece job'ı bu farkları bulup düzeltiyor.

- **Faz 1:** Tamamen sunucu tarafında. Yeni endpoint, alan veya ekran yok. Web tarafında kod değişikliği gerekmiyor.
- **Faz 2 (opsiyonel):** Ayarlar sayfasına "Raporlarımı yeniden hesapla" butonu ve tek bir endpoint.

---

## 2. Faz 1: istemciye etkileri

Kod değişikliği gerekmez, ancak şu davranışları bilmek önemli:

| Davranış | Açıklama | Web tarafında yapılacak |
|---|---|---|
| Rakamlar gece değişebilir | Onarım gece 04:00 (TR) civarında çalışır. Bir kullanıcının geçmiş bir ayındaki kategori toplamı veya bütçe geçmişi ertesi sabah farklı görünebilir | Yok. Sayfa açılışındaki normal refetch yeterli |
| Değişiklik her zaman işlem listesine **yaklaşır** | Onarım raporları işlem listesinden yeniden hesaplar. Düzeltme sonrası rapor rakamı, işlemler sayfasındaki filtrelenmiş toplamla tutarlı olur | Yok |
| Onarım bildirim üretmez | Gece onarımı sonucunda bir bütçe %80'i geçse bile push gitmez. Kullanıcının bir sonraki işleminde normal değerlendirme yapılır | Yok |
| Etiketsiz işlemler raporlarda yok | Mevcut tanım gereği etiketsiz işlemler bütçe ve raporlara **girmez**. Bu bir sapma değildir, onarım da değiştirmez | Raporlar ve bütçe ekranında "Etiketsiz işlemler bu toplama dahil değildir" notu önerilir (mevcut durumda da geçerli) |

> Önceki dokümanlarda önerilen istemci cache süreleri (bütçe 30 sn, öneriler 5–10 dk) değişmiyor. Gece onarımı için ayrıca invalidate gerekmez.

---

## 3. Faz 2: "Raporlarımı yeniden hesapla"

Destek talepleri için kullanıcının kendi raporlarını yeniden hesaplatabileceği bir buton. Ürün kararı henüz verilmedi ([backend dokümanı › açık sorular](./report-consistency-check.md#15-açık-sorular)); bu bölüm verilirse uygulanacak sözleşmedir.

### 3.1 Endpoint

```http
POST /api/reports/recalculate
Authorization: Bearer <token>
```

Gövde yok.

**200 OK**

```json
{
  "data": {
    "checkedBucketCount": 812,
    "mismatchedBucketCount": 3,
    "repairedBucketCount": 3,
    "limitExceeded": false
  },
  "messages": [],
  "isSuccess": true
}
```

```ts
export interface RecalculateReportsResultDto {
  checkedBucketCount: number;     // kontrol edilen gün/etiket/para birimi kombinasyonu
  mismatchedBucketCount: number;  // farklı çıkan
  repairedBucketCount: number;    // düzeltilen
  limitExceeded: boolean;         // fark çok büyük, otomatik düzeltilmedi; destek inceleyecek
}
```

### 3.2 Hatalar

> Mevcut altyapıda iş kuralı hataları **404** ile döner; ayırt etmek için `Messages`'a bakın.

| Durum | HTTP | `Messages` | İstemci davranışı |
|---|---|---|---|
| Son 24 saatte zaten yeniden hesaplanmış | 404 | `["Raporların yakın zamanda yeniden hesaplandı."]` | Bilgi mesajı olarak göster, hata gibi değil |
| Son 15 dakikada işlem eklenmiş/değişmiş | 404 | `["Son işlemlerin henüz işleniyor. Birkaç dakika sonra tekrar dene."]` | Mesajı göster; buton aktif kalsın |
| Ağ hatası / 5xx | — | — | Genel hata, tekrar dene |

### 3.3 Ekran

Yer: **Ayarlar → Veri** bölümü. Ana ekranlarda gösterilmez; rutin kullanım için değildir.

```
Raporlarımı yeniden hesapla
Bütçe veya rapor rakamların işlem listenle uyuşmuyorsa
raporlarını işlemlerinden yeniden hesaplayabilirsin.
Günde bir kez kullanılabilir.

                                  [ Yeniden hesapla ]
```

| Sonuç | Mesaj |
|---|---|
| `mismatchedBucketCount = 0` | *"Raporların işlemlerinle tutarlı, düzeltilecek bir şey bulunmadı."* |
| `repairedBucketCount > 0`, `limitExceeded = false` | *"Raporlarında {n} düzeltme yapıldı."* |
| `limitExceeded = true` | *"Raporlarında beklenenden fazla fark bulundu. Ekibimiz inceleyecek."* |

- Butona basınca onay penceresi gerekmez (işlem güvenli ve geri alınması gereken bir şey yok).
- İstek sürerken buton yükleniyor durumunda; tipik süre 1 saniyenin altında.
- Başarılı yanıttan sonra şu sorgular **hemen** invalidate edilir: bütçe listesi ve özeti, bütçe detayları, kategori raporları, dönem özeti, bütçe önerileri.

```ts
async function recalculateReports(qc: QueryClient) {
  const result = await api.post<RecalculateReportsResultDto>('/api/reports/recalculate');
  if (result.repairedBucketCount > 0) {
    [budgetKeys.all, reportKeys.all, suggestionKeys.all].forEach(k => qc.invalidateQueries({ queryKey: k }));
  }
  return result;
}
```

---

## 4. Destek ekibi için

Kullanıcı "bütçem / raporum yanlış" dediğinde:

1. Faz 2 yayındaysa kullanıcıdan **Ayarlar → Veri → Raporlarımı yeniden hesapla**'ya basmasını isteyin.
2. Faz 2 yoksa veya `limitExceeded = true` döndüyse backend ekibine kullanıcı id'siyle iletin. Backend, `ForceUserIds` parametresiyle o kullanıcı için kontrolü elle çalıştırabilir ve `ReportConsistencyIssues` tablosundan farkları görebilir.
3. Kullanıcı etiketsiz işlemlerin toplama girmediğini soruyorsa bu mevcut davranıştır (bölüm 2, son satır); onarım bunu değiştirmez.

---

## 5. Kabul / test senaryoları

### Faz 1

- [ ] Web tarafında değişiklik olmadan tüm bütçe ve rapor ekranları önceki gibi çalışıyor
- [ ] Gece onarımından sonra sayfa açılışında güncel rakamlar görünüyor

### Faz 2

- [ ] Fark yokken "tutarlı" mesajı görünüyor
- [ ] Fark varken düzeltme sayısı gösteriliyor ve bütçe/rapor sorguları yenileniyor
- [ ] Aynı gün ikinci denemede bilgi mesajı gösteriliyor, hata gibi sunulmuyor
- [ ] İşlem ekledikten hemen sonra denemede "birkaç dakika sonra tekrar dene" mesajı görünüyor ve buton aktif kalıyor
- [ ] `limitExceeded = true` iken destek mesajı gösteriliyor
