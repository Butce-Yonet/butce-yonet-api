-- Sürüm Notları v4: Bütçe Limitleri
--
-- Sürüm notları DotBoil.UserConsents tablolarında ConsentType = 4 olarak tutuluyor
-- (enum'daki adı MarketingCommunication, ama projede "Sürüm Notları" için kullanılıyor).
--
--   Consents          -> her dil için GÜNCEL sürüm (satır yerinde güncellenir, Version artar)
--   ConsentHistories  -> eski sürümlerin arşivi (yükseltmeden önce mevcut sürüm buraya kopyalanır)
--   UserConsents      -> kullanıcının gördüğü/kabul ettiği sürüm. IsRequired = 1 olduğu için Version
--                        arttığında web uygulaması yeni notları kullanıcıya tekrar gösterir.
--
-- Script tekrar çalıştırılmaya karşı güvenlidir: yalnızca Version = 3 olan satırları arşivler ve
-- yükseltir; ikinci çalıştırmada hiçbir satır etkilenmez.
--
-- ÖNEMLİ:
--   1) Bu script'i bütçe özelliği (API + Consumers + web) yayına alındığında çalıştırın; daha önce
--      çalıştırılırsa kullanıcılar henüz kullanamadıkları bir özelliğin notlarını görür.
--   2) DotBoil.UserConsents onay metinlerini Redis'te cache'ler (ExpireInHour: 24). Çalıştırdıktan sonra
--      "*:UserConsents:*" anahtarlarını silin ya da Auth servisini yeniden başlatın; aksi halde v3
--      24 saate kadar gösterilmeye devam edebilir.

SET NAMES utf8mb4;

START TRANSACTION;

-- 1) Mevcut v3'ü arşivle (önceki yükseltmelerdeki gibi: CreateTime korunur, UpdateTime = arşivlenme anı)
INSERT INTO `ConsentHistories`
    (`Type`, `Language`, `Content`, `IsRequired`, `Version`, `CreateUser`, `ModifyUser`, `CreateTime`, `UpdateTime`, `IsDeleted`)
SELECT
    `Type`, `Language`, `Content`, `IsRequired`, `Version`, `CreateUser`, `ModifyUser`, `CreateTime`, NOW(6), `IsDeleted`
FROM `Consents`
WHERE `Type` = 4 AND `Version` = 3 AND `IsDeleted` = 0;

-- 2) Güncel sürümü v4'e yükselt
UPDATE `Consents`
SET
    `Content` = CASE `Language`
        WHEN 'tr' THEN '<article lang="tr">
    <h1>Sürüm Notları</h1>
    <p>Bütçe Yönet''teki yenilikler ve iyileştirmeler</p>

    <h2>✨ Yenilikler</h2>
    <h3>Bütçe limitleri geldi</h3>
    <p>Harcamalarınızı kontrol altında tutmak için artık aylık bütçe belirleyebilirsiniz. Bütçeler tüm planlarda, sınırsız olarak kullanılabilir.</p>
    <ul>
      <li><strong>Kategoriye göre bütçe:</strong> Market, ulaşım ya da eğlence gibi bir etiket için aylık harcama limiti belirleyin.</li>
      <li><strong>Genel bütçe:</strong> Tek tek kategorilerle uğraşmak istemiyorsanız tüm giderleriniz için tek bir aylık limit koyabilirsiniz.</li>
      <li><strong>Size uygun dönem:</strong> Bütçeniz her ay seçtiğiniz günde yenilenir. Maaşınız ayın 15''inde yatıyorsa dönemi 15''inden başlatabilirsiniz.</li>
      <li><strong>Bir bakışta durum:</strong> Ne kadar harcadığınızı, ne kadar kaldığını ve dönem sonuna kadar günde ne kadar harcayabileceğinizi görün.</li>
      <li><strong>Geçmiş aylar:</strong> Son aylardaki harcamanızı bütçenizle karşılaştırarak alışkanlıklarınızı takip edin.</li>
    </ul>

    <h2>🔔 Bildirimler</h2>
    <ul>
      <li><strong>Zamanında uyarı:</strong> Bir bütçenin %80''ine geldiğinizde uyarı, limite ulaştığınızda bildirim alırsınız.</li>
      <li><strong>Gereksiz tekrar yok:</strong> Her uyarı bir dönemde yalnızca bir kez gönderilir.</li>
    </ul>

    <p><em>Bütçeler etiketli giderleri ve bütçenin para birimindeki harcamaları hesaba katar. Giderlerinize etiket eklemeyi unutmayın.</em></p>
  </article>'
        WHEN 'en' THEN '<article lang="en">
    <h1>Release Notes</h1>
    <p>What''s new and improved in Bütçe Yönet</p>

    <h2>✨ What''s new</h2>
    <h3>Budget limits are here</h3>
    <p>You can now set monthly budgets to keep your spending under control. Budgets are available on every plan, with no limits.</p>
    <ul>
      <li><strong>Budgets by category:</strong> Set a monthly spending limit for a label such as groceries, transport or entertainment.</li>
      <li><strong>Overall budget:</strong> Prefer to keep it simple? Set a single monthly limit for all your expenses.</li>
      <li><strong>A period that fits you:</strong> Your budget renews on the day of the month you choose. If you get paid on the 15th, start your period on the 15th.</li>
      <li><strong>Status at a glance:</strong> See how much you have spent, how much is left and how much you can spend per day until the end of the period.</li>
      <li><strong>Past months:</strong> Compare your spending in recent months with your budget and track your habits.</li>
    </ul>

    <h2>🔔 Notifications</h2>
    <ul>
      <li><strong>Timely alerts:</strong> Get an alert when you reach 80% of a budget and a notification when you hit the limit.</li>
      <li><strong>No repeats:</strong> Each alert is sent only once per period.</li>
    </ul>

    <p><em>Budgets count expenses that have a label and are in the budget''s currency. Remember to label your expenses.</em></p>
  </article>'
    END,
    `Version` = 4,
    `ModifyUser` = 'system',
    `UpdateTime` = NOW(6)
WHERE `Type` = 4 AND `Version` = 3 AND `IsDeleted` = 0 AND `Language` IN ('tr', 'en');

-- Kontrol: iki dil de 4 olmalı, arşivde v3 görünmeli
SELECT `Id`, `Language`, `Version`, `UpdateTime` FROM `Consents` WHERE `Type` = 4;
SELECT `Language`, `Version`, `UpdateTime` FROM `ConsentHistories` WHERE `Type` = 4 ORDER BY `Language`, `Version`;

COMMIT;
