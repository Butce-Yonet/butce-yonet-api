-- ReportConsistencyCheckJob parametreleri. Bkz. docs/report-consistency-check.md › 7, 14.
-- DotBoil Parameter modülünün veritabanında (Parameters tablosu) çalıştırılır. Tekrar çalıştırılabilir:
-- mevcut satırlara dokunmaz.
--
-- Satır yoksa kod aynı varsayılanları kullanır; script değerleri görünür ve değiştirilebilir kılmak içindir.
-- Parametreler DotBoil tarafından önbellekte tutulur; değişiklik önbellek süresi dolunca etkili olur.

INSERT INTO Parameters (TenantId, `Section`, `Key`, Value, IsPublic)
SELECT 0, 'ReportConsistencyCheckJob', p.`Key`, p.Value, 0
FROM (
    SELECT 'IsActive' AS `Key`, 'true' AS Value          -- false: job tamamen kapanır
    UNION ALL SELECT 'Mode', 'ReportOnly'                -- ReportOnly | AutoRepair. İlk 2 hafta ReportOnly
    UNION ALL SELECT 'SliceCount', '30'                  -- Kullanıcılar kaç güne bölünür. 31 Aralık gecesi 1
    UNION ALL SELECT 'MaxRepairBucketsPerUser', '200'    -- Aşan kullanıcı onarılmaz, sadece kaydedilir
    UNION ALL SELECT 'ForceUserIds', ''                  -- Virgülle ayrılmış id'ler. Doluysa saatte bir sadece bunlar kontrol edilir
) p
WHERE NOT EXISTS (
    SELECT 1 FROM Parameters x
    WHERE x.TenantId = 0 AND x.`Section` = 'ReportConsistencyCheckJob' AND x.`Key` = p.`Key` AND x.IsPublic = 0
);

-- AutoRepair'e geçiş (staging'de onarım doğrulandıktan sonra):
-- UPDATE Parameters SET Value = 'AutoRepair' WHERE TenantId = 0 AND `Section` = 'ReportConsistencyCheckJob' AND `Key` = 'Mode';

-- Haftalık bakılacak özet (ana veritabanında):
-- SELECT DATE(r.StartedAt) AS Gun, r.Mode, r.CheckedUserCount, r.SkippedUserCount, r.MismatchedUserCount,
--        r.MismatchedBucketCount, r.RepairedBucketCount, r.DuplicateBucketCount, r.FailedUserCount
-- FROM ReportConsistencyRuns r
-- WHERE r.Mode <> 3
-- ORDER BY r.StartedAt DESC
-- LIMIT 14;
