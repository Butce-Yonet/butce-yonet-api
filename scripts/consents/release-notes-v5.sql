-- Sürüm Notları v5: Finansal Sağlık Skoru, Harcama Fark Analizi, Yıllık Özet (Wrapped) ve rapor iyileştirmeleri
--
-- Sürüm notları DotBoil.UserConsents tablolarında ConsentType = 4 olarak tutuluyor
-- (enum'daki adı MarketingCommunication, ama projede "Sürüm Notları" için kullanılıyor).
--
--   Consents          -> her dil için GÜNCEL sürüm (satır yerinde güncellenir, Version artar)
--   ConsentHistories  -> eski sürümlerin arşivi (yükseltmeden önce mevcut sürüm buraya kopyalanır)
--   UserConsents      -> kullanıcının gördüğü/kabul ettiği sürüm. IsRequired = 1 olduğu için Version
--                        arttığında web uygulaması yeni notları kullanıcıya tekrar gösterir.
--
-- Script tekrar çalıştırılmaya karşı güvenlidir: yalnızca Version = 4 olan satırları arşivler ve
-- yükseltir; ikinci çalıştırmada hiçbir satır etkilenmez. v4 script'i (release-notes-v4.sql) daha önce
-- çalıştırılmamışsa bu script hiçbir şey yapmaz; önce v4'ü çalıştırın.
--
-- ÖNEMLİ:
--   1) Bu script'i finansal sağlık skoru, harcama fark analizi ve Wrapped (API + web) yayına
--      alındığında çalıştırın; daha önce çalıştırılırsa kullanıcılar henüz kullanamadıkları
--      özelliklerin notlarını görür.
--   2) DotBoil.UserConsents onay metinlerini Redis'te cache'ler (ExpireInHour: 24). Çalıştırdıktan sonra
--      "*:UserConsents:*" anahtarlarını silin ya da Auth servisini yeniden başlatın; aksi halde v4
--      24 saate kadar gösterilmeye devam edebilir.

SET NAMES utf8mb4;

START TRANSACTION;

-- 1) Mevcut v4'ü arşivle (önceki yükseltmelerdeki gibi: CreateTime korunur, UpdateTime = arşivlenme anı)
INSERT INTO `ConsentHistories`
    (`Type`, `Language`, `Content`, `IsRequired`, `Version`, `CreateUser`, `ModifyUser`, `CreateTime`, `UpdateTime`, `IsDeleted`)
SELECT
    `Type`, `Language`, `Content`, `IsRequired`, `Version`, `CreateUser`, `ModifyUser`, `CreateTime`, NOW(6), `IsDeleted`
FROM `Consents`
WHERE `Type` = 4 AND `Version` = 4 AND `IsDeleted` = 0;

-- 2) Güncel sürümü v5'e yükselt
UPDATE `Consents`
SET
    `Content` = CASE `Language`
        WHEN 'tr' THEN '<article lang="tr">
    <h1>Sürüm Notları</h1>
    <p>Bütçe Yönet''teki yenilikler ve iyileştirmeler</p>

    <h2>✨ Yenilikler</h2>
    <h3>Finansal sağlık skoru</h3>
    <p>Her ayın başında, biten ay için 0 ile 100 arasında bir finansal sağlık skoru hesaplanır. Böylece paranızın ne durumda olduğunu tek bir sayıyla görebilirsiniz.</p>
    <ul>
      <li><strong>Beş başlık:</strong> Skorunuz birikim oranı, bütçe uyumu, birikim yastığı, nakit akışı ve takip düzeninden oluşur. Her başlığın puanını ayrı ayrı görebilirsiniz.</li>
      <li><strong>Somut öneriler:</strong> Her skorla birlikte skorunuzu yükseltmek için en fazla 3 öneri alırsınız; örneğin aşılan bütçeler ya da etiketlenmemiş işlemler.</li>
      <li><strong>Gelişiminizi izleyin:</strong> Son 12 ayın skorlarını ve bir önceki aya göre değişimi görün.</li>
      <li><strong>Eksik veri cezası yok:</strong> Örneğin henüz bütçe oluşturmadıysanız bütçe uyumu skorunuzu düşürmez, hesaptan çıkarılır.</li>
    </ul>
    <p><em>Skor, ayda en az 10 işlem girdiğinizde hesaplanır. İlk skorunuz Aralık ayı için 1 Ocak''ta hazırlanır.</em></p>

    <h3>Harcama fark analizi</h3>
    <p>"Bu ay neden daha çok harcadım?" sorusunun cevabını tek ekranda görün.</p>
    <ul>
      <li><strong>Etiket etiket fark:</strong> İki dönem arasındaki harcama farkının hangi etiketlerden geldiğini görün; yeni başlayan ve artık hiç harcamadığınız etiketler de listede yer alır.</li>
      <li><strong>Esnek karşılaştırma:</strong> Geçen ayla, geçen yılın aynı ayıyla ya da son 3 ayın ortalamasıyla karşılaştırın.</li>
      <li><strong>Adil kıyas:</strong> Ay henüz bitmediyse karşılaştırma aynı gün sayısıyla yapılır; ayın 18''inde, önceki ayın ilk 18 günüyle kıyaslanırsınız.</li>
      <li><strong>Artışın sebebi:</strong> En çok artan etiketlerde farka yol açan en büyük işlemleri görün.</li>
    </ul>

    <h3>2026 yıllık özetiniz geliyor</h3>
    <p>1 Ocak''ta 2026 yılınızın özeti hazır olacak. Yılınızı kartlar halinde keşfedin:</p>
    <ul>
      <li>Toplam gelir, gider ve birikim oranınız</li>
      <li>En çok harcadığınız etiketler, en yoğun ve en sakin ayınız</li>
      <li>Yılın en büyük harcaması ve en sık gittiğiniz yer</li>
      <li>En uzun kayıt seriniz, hedefleriniz, bütçe disiplininiz ve aboneliklerinizin yıllık maliyeti</li>
      <li>Yılınıza göre size özel bir harcama kişiliği</li>
    </ul>
    <p>Özetinizi tutarları göstermeden, bir bağlantıyla arkadaşlarınızla paylaşabilirsiniz.</p>
    <p><em>Yıllık özet, yıl içinde en az 30 işlem ve en az 3 aktif ayı olan kullanıcılar için hazırlanır.</em></p>

    <h2>🛠️ İyileştirmeler</h2>
    <ul>
      <li><strong>Etiketsiz işlemler:</strong> İşlemler listesinde yalnızca etiketsiz işlemleri gösterip hızlıca etiketleyebilirsiniz.</li>
      <li><strong>Raporları yeniden hesapla:</strong> Raporlarınızda bir tutarsızlık fark ederseniz raporlarınızı yeniden hesaplatabilirsiniz (günde bir kez).</li>
      <li><strong>Otomatik kontrol:</strong> Raporlarınız her gece işlemlerinizle karşılaştırılır ve fark bulunursa düzeltilir.</li>
    </ul>

    <h2>🐞 Düzeltmeler</h2>
    <ul>
      <li>Yeni eklediğiniz işlemler raporlara artık hemen yansıyor.</li>
      <li>Tarihler Türkiye saatine göre işleniyor; gece yarısına yakın girilen işlemler artık bir önceki güne ya da aya kaymıyor.</li>
      <li>Detaylı raporlarda seçtiğiniz tarih aralığının son günü de hesaba katılıyor.</li>
    </ul>
  </article>'
        WHEN 'en' THEN '<article lang="en">
    <h1>Release Notes</h1>
    <p>What''s new and improved in Bütçe Yönet</p>

    <h2>✨ What''s new</h2>
    <h3>Financial health score</h3>
    <p>At the start of every month, we calculate a financial health score from 0 to 100 for the month that just ended, so you can see where your money stands with a single number.</p>
    <ul>
      <li><strong>Five factors:</strong> Your score is made up of savings rate, budget adherence, savings cushion, cash flow and tracking habits. You can see the score for each one.</li>
      <li><strong>Concrete tips:</strong> Every score comes with up to 3 suggestions to improve it, such as budgets you went over or expenses without a label.</li>
      <li><strong>Track your progress:</strong> See your scores for the last 12 months and how much you changed since the previous month.</li>
      <li><strong>No penalty for missing data:</strong> If you haven''t created a budget yet, for example, budget adherence is left out instead of lowering your score.</li>
    </ul>
    <p><em>Your score is calculated once you enter at least 10 transactions in a month. Your first score, for December, will be ready on January 1.</em></p>

    <h3>Spending change analysis</h3>
    <p>Find out why you spent more this month, all on one screen.</p>
    <ul>
      <li><strong>Label by label:</strong> See which labels the difference between two periods comes from, including labels that are new and ones you no longer spend on.</li>
      <li><strong>Flexible comparison:</strong> Compare with last month, the same month last year or the average of the last 3 months.</li>
      <li><strong>A fair comparison:</strong> If the month isn''t over yet, it is compared over the same number of days. On the 18th, you are compared with the first 18 days of the previous month.</li>
      <li><strong>What drove the increase:</strong> See the largest transactions behind the labels that grew the most.</li>
    </ul>

    <h3>Your 2026 Year in Review is coming</h3>
    <p>On January 1, your 2026 summary will be ready. Explore your year card by card:</p>
    <ul>
      <li>Your total income, expenses and savings rate</li>
      <li>Your top spending labels, and your busiest and quietest months</li>
      <li>Your biggest expense of the year and your favorite place</li>
      <li>Your longest tracking streak, your goals, your budget discipline and the yearly cost of your subscriptions</li>
      <li>A spending personality based on your year</li>
    </ul>
    <p>Share your summary with friends through a link, without showing any amounts.</p>
    <p><em>Year in Review is available to users with at least 30 transactions and at least 3 active months in the year.</em></p>

    <h2>🛠️ Improvements</h2>
    <ul>
      <li><strong>Unlabeled transactions:</strong> Show only unlabeled transactions in your transaction list and label them quickly.</li>
      <li><strong>Recalculate reports:</strong> If something in your reports looks off, you can have them recalculated (once a day).</li>
      <li><strong>Automatic checks:</strong> Every night your reports are checked against your transactions and corrected if anything differs.</li>
    </ul>

    <h2>🐞 Fixes</h2>
    <ul>
      <li>New transactions now show up in your reports right away.</li>
      <li>Dates are now handled in Turkey time, so transactions entered close to midnight no longer slip into the previous day or month.</li>
      <li>Detailed reports now include the last day of the date range you select.</li>
    </ul>
  </article>'
    END,
    `Version` = 5,
    `ModifyUser` = 'system',
    `UpdateTime` = NOW(6)
WHERE `Type` = 4 AND `Version` = 4 AND `IsDeleted` = 0 AND `Language` IN ('tr', 'en');

-- Kontrol: iki dil de 5 olmalı, arşivde v4 görünmeli
SELECT `Id`, `Language`, `Version`, `UpdateTime` FROM `Consents` WHERE `Type` = 4;
SELECT `Language`, `Version`, `UpdateTime` FROM `ConsentHistories` WHERE `Type` = 4 ORDER BY `Language`, `Version`;

COMMIT;
