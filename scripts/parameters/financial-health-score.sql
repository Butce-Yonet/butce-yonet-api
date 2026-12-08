-- FinancialHealthScoreJob parametreleri. Bkz. docs/financial-health-score.md › 8, 14.
-- DotBoil Parameter modülünün veritabanında (Parameters tablosu) çalıştırılır. Tekrar çalıştırılabilir:
-- mevcut satırlara dokunmaz. Satır yoksa kod aynı varsayılanları kullanır.
-- Parametreler DotBoil tarafından önbellekte tutulur; değişiklik önbellek süresi dolunca etkili olur.

INSERT INTO Parameters (TenantId, `Section`, `Key`, Value, IsPublic)
SELECT 0, 'FinancialHealthScoreJob', p.`Key`, p.Value, 0
FROM (
    SELECT 'IsActive' AS `Key`, 'true' AS Value          -- false: job tamamen kapanır
    UNION ALL SELECT 'NotificationsEnabled', 'false'     -- İlk ay (1 Aralık 2026) kapalı; skor dağılımına bakıldıktan sonra 'true'
    UNION ALL SELECT 'NotificationsPerHour', '1500'      -- Saatte en fazla bildirim sinyali
    UNION ALL SELECT 'ForcePeriod', ''                   -- YYYY-MM. Sadece ForceUserIds ile; boşsa geçen ay
    UNION ALL SELECT 'ForceUserIds', ''                  -- Virgülle ayrılmış id'ler. Doluysa pencere atlanır, her saat yeniden hesaplanır, bildirim gitmez
) p
WHERE NOT EXISTS (
    SELECT 1 FROM Parameters x
    WHERE x.TenantId = 0 AND x.`Section` = 'FinancialHealthScoreJob' AND x.`Key` = p.`Key` AND x.IsPublic = 0
);

-- İç ekip testi (bölüm 14 adım 2):
-- UPDATE Parameters SET Value = '2026-10' WHERE TenantId = 0 AND `Section` = 'FinancialHealthScoreJob' AND `Key` = 'ForcePeriod';
-- UPDATE Parameters SET Value = '1,2,3'   WHERE TenantId = 0 AND `Section` = 'FinancialHealthScoreJob' AND `Key` = 'ForceUserIds';
-- Test bitince ikisini de '' yapın.

-- Skor dağılımı (ana veritabanında):
-- SELECT Band, COUNT(*) FROM FinancialHealthScores WHERE Period = '2026-11-01' AND Status = 1 GROUP BY Band;
