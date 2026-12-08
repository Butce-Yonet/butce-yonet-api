# Rapor Tutarlılık Kontrolü: Backend Geliştirme Dokümanı

| | |
|---|---|
| **Branch** | `main` |
| **Tarih** | 18.11.2026 |
| **Kapsam** | Rapor tablolarının işlem tablosuyla tutarlılığını gece kontrol eden, farkları kaydeden ve isteğe bağlı olarak kullanıcı bazında onaran job |
| **Durum** | Uygulandı (Faz 1 ve Faz 2). Migration ve parametre script'i henüz hiçbir ortamda uygulanmadı. Uygulamadaki farklar için [bölüm 16](#16-uygulama-notları) |
| **İlgili doküman** | İstemciye etkileri için [`report-consistency-check-web-integration.md`](./report-consistency-check-web-integration.md), rapor tablolarının rolü için [`budget-limits.md` › 3](./budget-limits.md#3-temel-tasarım-fikri) |

---

## İçindekiler

1. [Özet](#1-özet)
2. [Neden gerekli: mevcut kodda bulunan sapma kaynakları](#2-neden-gerekli-mevcut-kodda-bulunan-sapma-kaynakları)
3. [Ürün ve operasyon kararları](#3-ürün-ve-operasyon-kararları)
4. [Mimari](#4-mimari)
5. [Beklenen toplamın tanımı](#5-beklenen-toplamın-tanımı)
6. [Veri modeli](#6-veri-modeli)
7. [ReportConsistencyCheckJob](#7-reportconsistencycheckjob)
8. [Onarım](#8-onarım)
9. [İzleme ve alarm](#9-izleme-ve-alarm)
10. [Faz 2: kullanıcı tetiklemeli yeniden hesaplama](#10-faz-2-kullanıcı-tetiklemeli-yeniden-hesaplama)
11. [Kök neden düzeltmeleri (ayrı iş)](#11-kök-neden-düzeltmeleri-ayrı-iş)
12. [Eklenecek ve değişecek dosyalar](#12-eklenecek-ve-değişecek-dosyalar)
13. [Test planı](#13-test-planı)
14. [Yayına alma adımları](#14-yayına-alma-adımları)
15. [Açık sorular](#15-açık-sorular)
16. [Uygulama notları](#16-uygulama-notları)

---

## 1. Özet

Bütçeler, kategori raporları, dönem özeti, bütçe önerisi ve Wrapped'ın hepsi harcamayı işlem tablosundan değil **rapor tablolarından** (`CategorizedTransactionReportV2`, `NonCategorizedTransactionReport`) okuyor. Bu tablolar her işlem olayında `+delta` / `−delta` ile güncelleniyor. Bir olay kaçarsa, iki kez işlenirse veya iki güncelleme çakışırsa rapor sessizce yanlış kalıyor ve bunu fark edecek bir mekanizma yok.

Bu feature:

- Her gece kullanıcı bazında, işlem tablosundan hesaplanan **beklenen** toplamları rapor tablolarındaki **gerçek** toplamlarla karşılaştırır.
- Farkları bir tabloya kaydeder ve loglar.
- Onarım modu açıksa farklı çıkan günleri o kullanıcı için yeniden hesaplar.

Kullanıcıya görünen yeni bir ekran yok. Etkisi, yanlış kalmış rakamların düzelmesi.

---

## 2. Neden gerekli: mevcut kodda bulunan sapma kaynakları

Kod incelemesinde rapor tablolarını işlem tablosundan **ayırabilecek** şu yollar görüldü. Bu doküman bunları düzeltmez ([bölüm 11](#11-kök-neden-düzeltmeleri-ayrı-iş)); kontrol job'ı bunların gerçekte ne kadar sapma ürettiğini ölçecek.

| # | Kaynak | Yer | Sonuç |
|---|---|---|---|
| 1 | Etiketsiz bir işleme sonradan etiket eklenirse güncelleme consumer'ı çıkıyor (`if (!OldTransaction.IsMatched) return;`) | `TransactionUpdatedDomainEventConsumer` | İşlem hiçbir rapora girmiyor; bütçe ve raporlarda **eksik** görünür |
| 2 | Etiketli işlemin tüm etiketleri kaldırılırsa `SyncNonCategorizedAsync(new, +amount)` yine çalışıyor | aynı | İşlem artık `IsMatched = false` ama genel raporda kalıyor; `Recalculate*` job'ı çalışınca rakam **değişir** |
| 3 | Rapor güncellemesi oku-değiştir-yaz (`report.Amount += delta`), eşzamanlılık kontrolü yok | `TransactionReportSyncService` | Aynı gün/etiket/para birimine düşen iki eşzamanlı işlemden birinin katkısı **kaybolabilir** |
| 4 | Rapor tablolarında bucket için unique index yok | `EntityTypeConfiguration` | Eşzamanlı ilk yazımda aynı bucket için **iki satır** oluşabilir (okuma tarafı topladığı için tutar doğru kalır, ama 3. maddeyi büyütür) |
| 5 | Consumer exception sonrası MassTransit retry | Tüm transaction consumer'ları | Senkron tamamlanıp `IsProceed` kaydedilmeden hata olursa delta **iki kez** uygulanır (bütçe dokümanı 8.2'de not edilen risk) |
| 6 | Mevcut `Recalculate*` job'ları belirli bir tarih aralığını **tüm kullanıcılar için** silip baştan yazıyor | `RecalculateCategorizedTransactionReport` vb. | Doğru ama kaba bir araç: tek kullanıcının sorunu için herkesin satırı yeniden yazılıyor ve job sadece açılışta, parametreyle çalışıyor |

---

## 3. Ürün ve operasyon kararları

| Konu | Karar |
|---|---|
| Çalışma zamanı | Her gece, TR saatiyle 04:00 (trafiğin en düşük olduğu saat) |
| Kapsam | Son 48 saatte işlemi değişen kullanıcılar + diğer kullanıcıların her gece 1/30'u (herkes ayda en az bir kez kontrol edilir) |
| Mod | `ReportOnly` (varsayılan) ve `AutoRepair`. İlk 2 hafta `ReportOnly` |
| Onarım birimi | Kullanıcı + defter + gün (bucket); sadece farklı çıkan günler |
| Yan etki | Onarım bütçe bildirimi **tetiklemez** |
| Saklama | Kontrol kayıtları 90 gün |
| HTTP endpoint | Faz 1'de yok. Projede admin rolü bulunmadığı için sonuçlar DB ve loglardan izlenir |

---

## 4. Mimari

```mermaid
flowchart TD
    J[ReportConsistencyCheckJob<br/><i>gece 04:00 TR</i>] --> P[Kullanıcı seçimi<br/><i>son 48 saat + günlük dilim</i>]
    P --> C[ReportConsistencyChecker<br/><i>kullanıcı başına</i>]
    C --> T[(TransactionsV2 +<br/>TransactionLabelsV2)]
    C --> R1[(CategorizedTransactionReportV2)]
    C --> R2[(NonCategorizedTransactionReport)]
    C --> D[ReportDiffCalculator<br/><i>saf: beklenen vs gerçek</i>]
    D --> I[(ReportConsistencyIssues)]
    C -- AutoRepair --> RP[ReportRepairService<br/><i>bucket bazında yeniden yaz</i>]
    RP --> R1
    RP --> R2
    J --> RUN[(ReportConsistencyRuns)]
```

Beklenen toplamları üreten mantık, mevcut `Recalculate*` job'larıyla **aynı kuralı** kullanmalı. Bu yüzden o kural `ReportExpectationBuilder` adlı saf bir sınıfa çıkarılır; hem yeni job hem eski `Recalculate*` job'ları onu kullanır ([bölüm 12](#12-eklenecek-ve-değişecek-dosyalar)).

---

## 5. Beklenen toplamın tanımı

Mevcut `Recalculate*` job'larındaki tanım esas alınır:

| Rapor | Bucket anahtarı | İşlem kümesi | Tutar |
|---|---|---|---|
| `NonCategorizedTransactionReport` | `NotebookV2Id, TransactionType, CurrencyId, Term` | `IsMatched && !IsDeleted` | `Σ Amount` |
| `CategorizedTransactionReportV2` | `NotebookV2Id, UserLabelId, TransactionType, CurrencyId, Term` | `IsMatched && !IsDeleted`, her **silinmemiş** etiket için bir kez | `Σ Amount` |

- `Term = TransactionDate.Date` (günlük bucket).
- Gerçek taraf: aynı anahtarla gruplanmış rapor satırlarının `Σ Amount`'u (aynı bucket için birden fazla satır varsa toplanır).
- **Fark:** `|beklenen − gerçek| > 0,01`. Rapor satırı olup beklenen tarafta karşılığı olmayan bucket da farktır (beklenen = 0).

**Uçuştaki işlemler.** Consumer henüz çalışmamış bir işlem geçici fark üretir. Güncellemede durum daha hassastır: işlemin tarihi değiştiyse eski tarihteki tutar consumer çalışana kadar raporda kalır ve eski tarih işlem tablosundan bilinemez. O sırada onarım yapılırsa eski tutar silinir, ardından consumer onu bir kez daha düşer ve rapor eksiye iner. Bu yüzden kural **kullanıcı düzeyindedir**:

- Kullanıcının `CreateTime` veya `UpdateTime` değeri son 15 dakika içinde olan **herhangi bir** işlemi varsa (silinenler dahil) o kullanıcı o gece **atlanır**. Ne fark kaydedilir ne onarım yapılır.
- Gece 04:00'te bu durum nadirdir; atlanan kullanıcı ertesi gece "son 48 saat" kapsamında yeniden kontrol edilir.

15 dakikadan eski ve hâlâ `IsProceed = false` olan işlem atlanmaz: consumer'ı hiç çalışmamış demektir ve bu gerçek bir sapmadır.

> **Doğrulandı:** `GetAll()` ve `Get()` `!IsDeleted` filtresi uyguluyor; mevcut `Recalculate*` job'ları silinmiş işlemleri yazmıyor. Yeni kod `DbContext` üzerinden sorguladığı için filtreyi yine açıkça yazar.
>
> **Orijinal not:** DotBoil `IRepository.GetAll()` soft-delete edilmiş kayıtları otomatik filtreliyor mu? Kodda `Include`'larda `!IsDeleted` elle yazılıyor, `Recalculate*` job'larında ise işlem sorgusunda filtre yok. `GetAll()` filtrelemiyorsa mevcut `Recalculate*` job'ları **silinmiş işlemleri de** rapora yazıyor demektir. Yeni kod filtreyi her durumda açıkça yazar.

---

## 6. Veri modeli

### 6.1 `ReportConsistencyRun` (yeni)

| Alan | Tip | Açıklama |
|---|---|---|
| `Id` | int | PK |
| `StartedAt`, `FinishedAt` | datetime | |
| `Mode` | `ReportConsistencyMode` | `ReportOnly = 1`, `AutoRepair = 2`, `UserTriggered = 3` (Faz 2 çağrısı) |
| `CheckedUserCount` | int | |
| `SkippedUserCount` | int | Son 15 dakikada işlemi değiştiği için atlanan kullanıcı (bölüm 5) |
| `MismatchedUserCount` | int | |
| `MismatchedBucketCount` | int | |
| `RepairedBucketCount` | int | |
| `DuplicateBucketCount` | int | Toplamı doğru ama birden fazla satırı olan bucket (bölüm 2 madde 4) |
| `TotalAbsoluteDiff` | decimal(18,2) | Tüm farkların mutlak toplamı (para birimi karışık, sadece eğilim için) |
| `FailedUserCount` | int | Kontrol sırasında hata alan kullanıcı |

### 6.2 `ReportConsistencyIssue` (yeni)

| Alan | Tip | Açıklama |
|---|---|---|
| `Id` | int | PK |
| `RunId` | int | FK |
| `UserId` | int | |
| `ReportKind` | `ReportKind` | `NonCategorized = 1`, `Categorized = 2` |
| `NotebookV2Id` | int | |
| `UserLabelId` | int? | Sadece `Categorized` |
| `TransactionType` | `TransactionTypes` | |
| `CurrencyId` | int | |
| `Term` | date | |
| `ExpectedAmount` | decimal(18,2) | |
| `ActualAmount` | decimal(18,2) | |
| `ActualRowCount` | int | Bucket'taki rapor satırı sayısı (>1 ise mükerrer satır, bölüm 2 madde 4) |
| `Repaired` | bool | |

Index: `(UserId, Term)`, `(RunId)`.

Saklama: job her çalışmada 90 günden eski `Run` ve `Issue` kayıtlarını siler (hard delete; operasyonel log).

### 6.3 Migration

`AddReportConsistency`: iki tablo ve index'ler. Mevcut tablolara dokunulmaz. Rapor tablolarına unique index eklemek [bölüm 11](#11-kök-neden-düzeltmeleri-ayrı-iş)'in işidir; önce mükerrer satırların temizlenmesi gerekir.

---

## 7. ReportConsistencyCheckJob

`Infrastructure/Jobs/ReportConsistencyCheckJob.cs`. Mevcut job'lar deploy saatine bağlı `Task.Delay(24 saat)` ile dönüyor; bu job ise saatte bir uyanıp "bugün 04:00 TR'den sonra çalıştım mı?" kontrolü yapar (Wrapped job'ındaki yaklaşım).

**Parametreler** (`IParameterManager`, grup `ReportConsistencyCheckJob`; mevcut `Recalculate*` job'larıyla aynı kalıp):

| Parametre | Varsayılan | Açıklama |
|---|---|---|
| `IsActive` | `true` | Job'ı tamamen kapatır |
| `Mode` | `ReportOnly` | `ReportOnly` / `AutoRepair` |
| `SliceCount` | `30` | Kullanıcıların kaç güne bölüneceği |
| `MaxRepairBucketsPerUser` | `200` | Bu sayıyı aşan kullanıcıda otomatik onarım yapılmaz, sadece kaydedilir (büyük sapma = insan bakmalı) |
| `ForceUserIds` | boş | Doluysa sadece bu kullanıcılar kontrol edilir (destek talebi için) |

**Kullanıcı seçimi:**

1. Son 48 saatte `CreateTime` veya `UpdateTime` değeri olan işlemlerin (silinenler dahil) sahibi kullanıcılar.
2. `UserId % SliceCount == (yılın günü) % SliceCount` olan kullanıcılar.
3. İkisinin birleşimi, tekrarsız.

**Kullanıcı başına akış:**

1. Kullanıcının tüm defterlerindeki işlemleri (etiketleriyle) tek sorguda çek.
2. Kullanıcının iki rapor tablosundaki satırlarını çek (`NotebookV2.UserId` üzerinden).
3. `ReportDiffCalculator` ile farkları bul; uçuştaki bucket'ları at.
4. Farkları `ReportConsistencyIssue` olarak yaz.
5. `AutoRepair` modunda ve fark sayısı `MaxRepairBucketsPerUser`'ı aşmıyorsa onar ([bölüm 8](#8-onarım)).
6. Kullanıcının hatası loglanır, `FailedUserCount` artar, sıradakine geçilir.

Kullanıcı başına iş tüm geçmişi kapsar. Bir kullanıcının satır sayısı küçük (günlük bucket, bütçe dokümanı 6.2) olduğu için tarih aralığıyla sınırlamaya gerek yok.

---

## 8. Onarım

`Infrastructure/Services/ReportRepairService.cs`

Onarım, farklı çıkan **bucket'ların bulunduğu günler** için kullanıcının o defterdeki rapor satırlarını yeniden yazar:

1. Tek DB transaction aç.
2. Farklı çıkan her `(NotebookV2Id, Term)` için o güne ait rapor satırlarını sil (iki tablo).
3. Aynı gün için beklenen satırları `ReportExpectationBuilder`'dan yaz (bucket başına **tek** satır; mükerrer satırlar da temizlenmiş olur).
4. Commit; ilgili `Issue.Repaired = true`.

**Eşzamanlılık:** Onarım okuma ile yazma arasında bir consumer aynı bucket'a delta yazarsa o delta kaybolur. Riski küçültmek için:

- Onarımdan hemen önce kullanıcının son 15 dakikada değişen işlemi var mı diye tekrar bakılır; varsa o kullanıcının onarımı atlanır (bölüm 5'teki kuralın onarım anındaki tekrarı).
- Kaybolan bir delta ertesi gece yeniden fark olarak görünür ve onarılır. Sistem kendini toparlar.

**Yan etkiler:**

- Onarım **bütçe sinyali üretmez**. Gece yarısı "bütçeni aştın" bildirimi, kullanıcının yaptığı bir işlemle ilişkilendirilemeyeceği için kafa karıştırır. Bir sonraki gerçek işlemde `BudgetSignalService` güncel rakamla değerlendirir.
- Kategori raporu sunucuda 15 dakika cache'leniyor (`budget-limits.md` 7.3). Onarılan kullanıcının rapor cache anahtarları temizlenir.
- Wrapped snapshot'ları dondurulmuş olduğu için etkilenmez. Bu yüzden 31 Aralık gecesi **tüm kullanıcılar** için bir kontrol çalıştırılması önerilir (`SliceCount = 1` ile tek seferlik).

---

## 9. İzleme ve alarm

- Her tur sonunda tek bir özet log: kontrol edilen / farklı / onarılan kullanıcı ve bucket sayısı, süre.
- `MismatchedUserCount / CheckedUserCount > %1` → `LogError` (log altyapısındaki alarm kuralına bağlanır).
- `ActualRowCount > 1` olan issue'lar ayrıca sayılır: bölüm 2 madde 4'ün gerçekte ne sıklıkla olduğunu gösterir.
- Haftalık bakılacak sorgu (örnek):

```sql
SELECT DATE(r.StartedAt) AS Gun, r.CheckedUserCount, r.MismatchedUserCount, r.MismatchedBucketCount, r.RepairedBucketCount
FROM ReportConsistencyRuns r
ORDER BY r.StartedAt DESC
LIMIT 14;
```

---

## 10. Faz 2: kullanıcı tetiklemeli yeniden hesaplama

Faz 1 tamamen arka planda. Destek taleplerinde ("bütçem yanlış görünüyor") kullanıcıya veya destek ekibine bir yol vermek için Faz 2'de kullanıcı kapsamlı bir endpoint eklenebilir:

| Method | Route | Açıklama |
|---|---|---|
| `POST` | `/api/reports/recalculate` | Giriş yapan kullanıcının raporlarını kontrol eder ve farkları onarır |

- Kontrol + onarım, job'daki `ReportConsistencyChecker` ve `ReportRepairService` ile aynı koddur; `Mode`'dan bağımsız olarak onarır.
- Kullanıcı başına **24 saatte 1** çağrı (`ICache` ile kilit). Aşılırsa `BusinessRuleException("Raporların yakın zamanda yeniden hesaplandı.")` (mevcut altyapıda 404 döner).
- Kullanıcının son 15 dakikada değişen işlemi varsa onarım yapılmaz (bölüm 5'teki yarış durumu): `BusinessRuleException("Son işlemlerin henüz işleniyor. Birkaç dakika sonra tekrar dene.")`. Bu durumda 24 saatlik kilit **konmaz**.
- Senkron çalışır; tipik kullanıcıda birkaç yüz milisaniye. `MaxRepairBucketsPerUser` sınırı burada da geçerli; aşılırsa onarım yapılmaz, issue kaydedilir ve yanıt bunu bildirir.

Yanıt:

```json
{ "checkedBucketCount": 812, "mismatchedBucketCount": 3, "repairedBucketCount": 3, "limitExceeded": false }
```

İstemci tarafı: [`report-consistency-check-web-integration.md` › 3](./report-consistency-check-web-integration.md#3-faz-2-raporlarımı-yeniden-hesapla).

---

## 11. Kök neden düzeltmeleri (ayrı iş)

Kontrol job'ı sapmayı **ölçer ve onarır**; kaynağını kurutmaz. Aşağıdakiler ayrı PR'lar olarak ele alınmalı ve job'ın sonuçlarıyla önceliklendirilmeli:

| # | Düzeltme | Bölüm 2 karşılığı |
|---|---|---|
| A | Güncelleme consumer'ında dört durumu ayrı ele almak: eski/yeni `IsMatched` kombinasyonlarına göre sadece eşleşen tarafların delta'sını uygulamak | 1, 2 |
| B | `report.Amount += delta` yerine atomik `ExecuteUpdateAsync(s => s.SetProperty(r => r.Amount, r => r.Amount + delta))`; satır yoksa insert, unique ihlalinde update'e düş | 3 |
| C | Mükerrer bucket satırlarını birleştirip rapor tablolarına unique index eklemek | 4 |
| D | Consumer'larda idempotency: işlenen mesaj id'sini saklamak ya da delta uygulamasını `IsProceed` güncellemesiyle aynı transaction'a almak | 5 |
| E | `Recalculate*` job'larını `ReportExpectationBuilder` + kullanıcı kapsamlı onarımla değiştirip global silme davranışını kaldırmak | 6 |

---

## 12. Eklenecek ve değişecek dosyalar

| Dosya | Durum |
|---|---|
| `Domain/Entities/ReportConsistencyRun.cs`, `ReportConsistencyIssue.cs` | Yeni |
| `Domain/Enums/ReportConsistencyMode.cs`, `ReportKind.cs` | Yeni |
| `Infrastructure/Data/EntityTypeConfiguration/ReportConsistency*.cs` | Yeni |
| `Migrations/*_AddReportConsistency.cs` | Yeni |
| `Application/Shared/ReportExpectationBuilder.cs` | Yeni, saf. İşlem listesinden beklenen bucket'ları üretir |
| `Application/Shared/ReportDiffCalculator.cs` | Yeni, saf. Beklenen ve gerçek bucket'ları karşılaştırır |
| `Infrastructure/Services/ReportConsistencyChecker.cs` | Yeni. Kullanıcı başına veri çekme + diff |
| `Infrastructure/Services/ReportRepairService.cs` | Yeni |
| `Infrastructure/Jobs/ReportConsistencyCheckJob.cs` | Yeni |
| `Infrastructure/Jobs/RecalculateCategorizedTransactionReport.cs`, `RecalculateNonCategorizedTransactionReport.cs` | Beklenen satırları `ReportExpectationBuilder`'dan alacak şekilde değişir (davranış aynı kalır) |
| `Api/appsettings.json` | `Jobs` listesine `ReportConsistencyCheckJob` |
| Parametre script'i | `ReportConsistencyCheckJob` grubu ve varsayılanları |

Faz 2 için ayrıca: `Features/Reports/RecalculateMyReports/*`, controller action'ı.

---

## 13. Test planı

### 13.1 `ReportExpectationBuilder` ve `ReportDiffCalculator` birim testleri

| Senaryo | Beklenen |
|---|---|
| İki etiketli 1.000 ₺ gider | Categorized'da iki bucket × 1.000, NonCategorized'da bir bucket × 1.000 |
| Etiketsiz işlem (`IsMatched = false`) | Hiçbir bucket'a girmez |
| Silinmiş işlem | Girmez |
| Silinmiş etiket | O etiketin bucket'ına girmez |
| Aynı gün aynı etiket iki işlem | Tek bucket, toplam |
| Rapor satırı var, işlem yok | Fark: beklenen 0 |
| Aynı bucket için iki rapor satırı, toplamı doğru | Fark yok, `ActualRowCount = 2` raporlanır (ayrı sayaç) |
| 0,004 fark | Fark sayılmaz |
| Kullanıcının 14 dakika önce oluşmuş veya güncellenmiş işlemi var | Kullanıcı atlanır |
| 2 saat önce oluşmuş, `IsProceed = false` işlem | Fark olarak raporlanır |

### 13.2 Entegrasyon testleri

- Bölüm 2 madde 1 senaryosu: etiketsiz işlem oluştur, sonra etiket ekle → kontrol farkı buluyor, onarım sonrası bütçe harcaması doğru.
- Madde 2 senaryosu: etiketli işlemin etiketlerini kaldır → kontrol farkı buluyor.
- Onarım sadece farklı günlerin satırlarını değiştiriyor, diğer günler dokunulmamış (satır id'leri aynı).
- Onarım sonrası `BudgetSignalService` çağrılmıyor, sinyal tablosuna kayıt düşmüyor.
- `MaxRepairBucketsPerUser` aşılınca onarım yapılmıyor, issue'lar `Repaired = false`.
- `ReportOnly` modunda rapor tablolarında hiçbir satır değişmiyor.
- Bir kullanıcıda exception: tur devam ediyor, `FailedUserCount = 1`.
- `Recalculate*` job'ları refactor sonrası aynı aralık için öncekiyle birebir aynı satırları üretiyor.

---

## 14. Yayına alma adımları

1. Migration ve parametre script'i uygulanır (`Mode = ReportOnly`).
2. Deploy sonrası `ForceUserIds` ile birkaç test kullanıcısında elle tetiklenip sonuçlar kontrol edilir.
3. İki hafta `ReportOnly`: her gün özet sorguya bakılır. Fark oranı ve hangi madde (bölüm 2) kaynaklı olduğu çıkarılır; bölüm 11'deki düzeltmeler buna göre önceliklendirilir.
4. Onarım doğruluğu staging'de doğrulandıktan sonra `Mode = AutoRepair`.
5. 31 Aralık 2026 gecesi `SliceCount = 1` ile tüm kullanıcılar kontrol edilir (Wrapped snapshot'ları 1 Ocak 03:00'te alınmadan önce); sonra `30`'a geri alınır.

---

## 15. Açık sorular

- [x] DotBoil `GetAll()` soft-delete filtresi uyguluyor mu? **Evet** (`EFCoreRepository.GetQueryable`: `Where(!IsDeleted)`). `Recalculate*` job'larında düzeltme gerekmiyor.
- [ ] Etiketsiz işlemlerin (`IsMatched = false`) genel rapora hiç girmemesi bilinçli bir ürün kararı mı? Bugün genel bütçe ve dönem özeti etiketsiz giderleri saymıyor. Kontrol job'ı mevcut tanımı esas alıyor; tanım değişirse `ReportExpectationBuilder` tek yerden güncellenir.
- [ ] Alarm hangi kanala gidecek (log altyapısının alarm kuralı mı, ayrı bir bildirim mi)?
- [x] Faz 2 endpoint'i kullanıcıya mı açılsın? **Kullanıcıya açıldı** (Profil → Veri sekmesi). Destek ekibi için ayrı bir yol yok; `ForceUserIds` parametresi kullanılır.

---

## 16. Uygulama notları

Uygulamada tasarımdan ayrılan ya da tasarımın açık bıraktığı noktalar:

| Konu | Uygulama |
|---|---|
| Kodun yeri | Saf sınıflar `Application/ReportConsistency/` altında (`ReportExpectationBuilder`, `ReportDiffCalculator`, `ReportBuckets`, `ReportUserCheck`). Kontrol, onarım ve issue kaydı tek bir `ReportConsistencyService.ProcessUserAsync`'te toplandı; job da Faz 2 handler'ı da bunu çağırır |
| Çalışma penceresi | Job saatte bir uyanır, sadece **04:00–08:00** (TR) arasında ve o gün 04:00'ten sonra tur yapılmadıysa çalışır (`ReportConsistencyRuns` tablosuna bakar, yeniden başlatmaya dayanıklı). Deploy gün içinde olursa ilk tur ertesi sabah |
| `ForceUserIds` | Doluysa pencere ve günlük sınır atlanır; **her saat** sadece bu kullanıcılar kontrol edilir. İşi bitince boşaltılmalı |
| Parametre varsayılanları | Satır yoksa dokümandaki varsayılanlar kullanılır (`IsActive = true`, `ReportOnly`, `30`, `200`). Script: `scripts/parameters/report-consistency-check.sql` |
| Onarım ve uçuştaki işlem | Onarımdan hemen önceki ikinci kontrolde kullanıcının yeni işlemi çıkarsa onarım da issue kaydı da yapılmaz; kullanıcı o tur "atlandı" sayılır |
| Onarımda silme | O (defter, gün)'e ait rapor satırları **kalıcı** silinip yeniden yazılır (mükerrer ve soft-delete edilmiş satırlar dahil). Rapor satırları türetilmiş veri olduğu için |
| Faz 2 kilidi | 24 saatlik kilit işten **önce** konur (eşzamanlı ikinci istek de reddedilir); uçuştaki işlem ya da hata durumunda kaldırılır. Her çağrı `Mode = UserTriggered` bir run kaydı bırakır |
| Faz 2 limiti | `MaxRepairBucketsPerUser` aşılırsa onarım yapılmaz, issue'lar `Repaired = false` yazılır, yanıtta `limitExceeded = true` döner ve kilit konur |
| `Recalculate*` job'ları | Beklenen satırları `ReportExpectationBuilder`'dan alıyor; davranış aynı |
| Kök neden düzeltmeleri (bölüm 11) | Yapılmadı; ayrı iş olarak duruyor |

**Doğrulama:** Bölüm 13.1 senaryoları saf sınıflarda, kontrol/onarım/Faz 2 akışı ise geçici bir MySQL 8 üzerinde (tüm migration'lar uygulanarak) denendi: madde 1 senaryosu (sonradan etiket), yetim satır, mükerrer satır, silinmiş işlem, 15 dakika kuralı, limit aşımı, farksız günlerin satır id'lerinin değişmemesi, kullanıcı seçimi (48 saat ∪ dilim), 90 gün temizliği, Faz 2 kilit ve hata mesajları. Gerçek veriyle ve çalışan API üzerinde denenmedi.

