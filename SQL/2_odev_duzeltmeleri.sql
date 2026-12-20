/* =====================================================================
   2_odev_duzeltmeleri.sql
   Uçtan uca testte bulunan veritabanı sorunlarının düzeltmesi.
   Mevcut HastaneYonetimDB üzerinde bir kez çalıştırılır (SSMS ya da
   sqlcmd -f 65001 ile; Türkçe karakterler için UTF-8 okunmalı). Tekrar
   çalıştırmak zararsızdır (CREATE OR ALTER, koşullu UPDATE).

   1) Ödeme durumu hasta payına göre hesaplanır (SGK'lı fatura "Odendi" olabilsin);
      örnek faturalar SGK %90 / hasta %10, SGK'sızda hasta %100 kuralına çevrilir
   2) INSTEAD OF trigger: HASTA silinmez, pasife alınır (ödev 4b)
   3) Reçete numarası tek biçim: RCT + yıl + 3 hane (fatura FTR2026001 ile aynı)
   4) Tanı kodları ICD-10 kodlarına çevrilir
   ===================================================================== */
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ---------------------------------------------------------------------
   1) ÖDEME: hasta yalnız kendi payını öder, SGK payını SGK öder.
   Fatura, hasta payı tamamen ödenince "Odendi" olur. ODEME tablosu
   yalnız hastadan alınan tahsilatı tutar (yöntemler: Nakit, kart, havale).
   --------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER trg_ODEME_FaturaDurum
ON ODEME AFTER INSERT, UPDATE, DELETE
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE f
    SET Durum = CASE
        WHEN ISNULL(o.Odenen, 0) >= f.HastaPayi THEN 'Odendi'
        WHEN ISNULL(o.Odenen, 0) > 0 THEN 'KismiOdendi'
        ELSE 'Bekliyor' END
    FROM FATURA f
    OUTER APPLY (SELECT SUM(Tutar) AS Odenen FROM ODEME WHERE FaturaID = f.FaturaID) o
    WHERE f.Durum <> 'Iptal'
      AND f.FaturaID IN (SELECT FaturaID FROM inserted UNION SELECT FaturaID FROM deleted);
END;
GO

CREATE OR ALTER PROCEDURE sp_OdemeAl
    @FaturaID INT, @Tutar DECIMAL(10,2), @OdemeYontemi VARCHAR(30)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Kalan DECIMAL(10,2), @Durum VARCHAR(20);
    SELECT @Durum = Durum,
           @Kalan = HastaPayi - ISNULL((SELECT SUM(Tutar) FROM ODEME WHERE FaturaID = @FaturaID), 0)
    FROM FATURA WHERE FaturaID = @FaturaID;

    IF @Durum IS NULL THROW 50006, N'Fatura bulunamadı.', 1;
    IF @Durum = 'Iptal' THROW 50009, N'İptal edilmiş faturaya ödeme alınamaz.', 1;
    IF @Tutar > @Kalan THROW 50008, N'Ödeme kalan hasta payından fazla.', 1;

    INSERT INTO ODEME (FaturaID, Tutar, OdemeYontemi)
    VALUES (@FaturaID, @Tutar, @OdemeYontemi);
    SELECT Durum FROM FATURA WHERE FaturaID = @FaturaID;
END;
GO

-- Bir faturada hastanın kalan borcu (hasta payı - ödenen)
CREATE OR ALTER FUNCTION fn_FaturaKalanBorc (@FaturaID INT)
RETURNS DECIMAL(10,2)
AS
BEGIN
    RETURN (SELECT f.HastaPayi - ISNULL(SUM(o.Tutar), 0)
            FROM FATURA f
            LEFT JOIN ODEME o ON o.FaturaID = f.FaturaID
            WHERE f.FaturaID = @FaturaID
            GROUP BY f.HastaPayi);
END;
GO

CREATE OR ALTER VIEW vw_FaturaOdemeDurumu AS
SELECT f.FaturaID, f.FaturaNo, f.FaturaTarihi,
       h.Ad + ' ' + h.Soyad AS Hasta,
       f.ToplamTutar, f.SgkPayi, f.HastaPayi,
       ISNULL(o.Odenen, 0) AS OdenenTutar,
       f.HastaPayi - ISNULL(o.Odenen, 0) AS KalanTutar,
       f.Durum
FROM FATURA f
JOIN HASTA h ON h.HastaID = f.HastaID
OUTER APPLY (SELECT SUM(Tutar) AS Odenen FROM ODEME WHERE FaturaID = f.FaturaID) o;
GO

/* Örnek veriyi fatura kuralına uydur:
   - SGK'lı hasta: masrafın %90'ını SGK, %10'unu (katılım payı) hasta öder
     (uygulamadaki FaturalarController.SgkVarsayilanOrani ile aynı)
   - SGK'sı olmayan hasta (Özel Sigorta / Yok): masrafın tamamını hasta öder
   Örnek verideki ödemeler SGK payını da içeriyordu (ödenen > hasta payı). Ödemeler
   aynı oranda hasta payına küçültülür: tamamı ödenmiş fatura tamamı ödenmiş,
   yarısı ödenmiş fatura yarısı ödenmiş kalır.
   Yalnız bu eski biçimde veri varsa çalışır; ikinci çalıştırmada bir şey değişmez. */
IF EXISTS (SELECT 1 FROM FATURA f
           WHERE (SELECT SUM(Tutar) FROM ODEME o WHERE o.FaturaID = f.FaturaID) > f.HastaPayi)
BEGIN
    -- Her faturada ödenen / toplam oranı (örnek veride ödemeler toplam tutar üzerinden)
    SELECT f.FaturaID, ISNULL(SUM(o.Tutar), 0) / NULLIF(f.ToplamTutar, 0) AS OdenenOran
    INTO #oran
    FROM FATURA f LEFT JOIN ODEME o ON o.FaturaID = f.FaturaID
    GROUP BY f.FaturaID, f.ToplamTutar;

    UPDATE f
    SET SgkPayi   = CASE WHEN h.SosyalGuvence = 'SGK' THEN ROUND(f.ToplamTutar * 0.90, 2) ELSE 0 END,
        HastaPayi = f.ToplamTutar - CASE WHEN h.SosyalGuvence = 'SGK' THEN ROUND(f.ToplamTutar * 0.90, 2) ELSE 0 END
    FROM FATURA f JOIN HASTA h ON h.HastaID = f.HastaID
    WHERE f.Durum <> 'Iptal';

    -- Ödemeyi, faturanın eskiden ödenmiş oranı kadar hasta payına çevir
    UPDATE o
    SET Tutar = ROUND(o.Tutar * f.HastaPayi / f.ToplamTutar, 2)
    FROM ODEME o JOIN FATURA f ON f.FaturaID = o.FaturaID
    WHERE f.ToplamTutar > 0
      AND (SELECT SUM(Tutar) FROM ODEME x WHERE x.FaturaID = f.FaturaID) > 0
      AND f.FaturaID IN (SELECT FaturaID FROM #oran WHERE OdenenOran > 0);

    DROP TABLE #oran;
END;
GO

-- Mevcut faturaların durumunu yeni kurala göre yeniden hesapla
UPDATE f
SET Durum = CASE
    WHEN ISNULL(o.Odenen, 0) >= f.HastaPayi THEN 'Odendi'
    WHEN ISNULL(o.Odenen, 0) > 0 THEN 'KismiOdendi'
    ELSE 'Bekliyor' END
FROM FATURA f
OUTER APPLY (SELECT SUM(Tutar) AS Odenen FROM ODEME WHERE FaturaID = f.FaturaID) o
WHERE f.Durum <> 'Iptal';
GO

/* ---------------------------------------------------------------------
   2) INSTEAD OF DELETE: hasta kaydı silinmez, pasife alınır.
   Hastanın muayene, reçete, fatura geçmişi korunur. (Ödev 4b: FOR/AFTER
   ve INSTEAD OF türlerinin ikisi de kullanılmalı.)
   --------------------------------------------------------------------- */
CREATE OR ALTER TRIGGER trg_HASTA_SilmeYerinePasif
ON HASTA INSTEAD OF DELETE
AS
BEGIN
    SET NOCOUNT ON;
    UPDATE h SET AktifMi = 0
    FROM HASTA h
    JOIN deleted d ON d.HastaID = h.HastaID;
END;
GO

/* ---------------------------------------------------------------------
   3) Reçete numarası: RCT2026001 biçimi (uygulama da bu biçimi üretir)
   --------------------------------------------------------------------- */
CREATE OR ALTER PROCEDURE sp_ReceteYaz
    @MuayeneID INT,
    @IlacID INT,
    @Doz NVARCHAR(50),
    @GunlukKullanim INT,
    @KullanimGunu INT,
    @KutuAdedi INT = 1,
    @ReceteTuru NVARCHAR(50) = N'Normal'
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (SELECT 1 FROM MUAYENE WHERE MuayeneID = @MuayeneID AND Durum <> 'Iptal Edildi')
        THROW 50015, N'Muayene bulunamadı veya iptal edilmiş.', 1;
    IF NOT EXISTS (SELECT 1 FROM ILAC WHERE IlacID = @IlacID AND AktifMi = 1)
        THROW 50016, N'İlaç bulunamadı veya kullanımda değil.', 1;

    BEGIN TRAN;
        DECLARE @ReceteID INT = (SELECT ReceteID FROM RECETE WHERE MuayeneID = @MuayeneID);

        IF @ReceteID IS NULL
        BEGIN
            DECLARE @OnEk VARCHAR(10) = 'RCT' + CAST(YEAR(GETDATE()) AS VARCHAR(4));
            DECLARE @Sira INT = (SELECT ISNULL(MAX(TRY_CAST(SUBSTRING(ReceteNo, 8, 10) AS INT)), 0) + 1
                                 FROM RECETE WITH (UPDLOCK, HOLDLOCK)
                                 WHERE ReceteNo LIKE @OnEk + '%');
            INSERT INTO RECETE (MuayeneID, ReceteNo, ReceteTuru, ReceteTarihi)
            VALUES (@MuayeneID, @OnEk + RIGHT('000' + CAST(@Sira AS VARCHAR(10)), 3),
                    @ReceteTuru, CAST(GETDATE() AS DATE));
            SET @ReceteID = SCOPE_IDENTITY();
        END

        INSERT INTO RECETE_DETAY (ReceteID, IlacID, Doz, GunlukKullanim, KullanimGunu, KutuAdedi)
        VALUES (@ReceteID, @IlacID, @Doz, @GunlukKullanim, @KullanimGunu, @KutuAdedi);
    COMMIT;

    SELECT r.ReceteNo, r.ReceteTarihi, i.IlacAdi, d.Doz, d.GunlukKullanim, d.KullanimGunu, d.KutuAdedi
    FROM RECETE r
    JOIN RECETE_DETAY d ON d.ReceteID = r.ReceteID
    JOIN ILAC i ON i.IlacID = d.IlacID
    WHERE r.ReceteID = @ReceteID;
END;
GO

-- Eski biçimdeki (RCT-0001) reçeteleri yeni biçime çevir; numaralar yıl içinde sıralı kalır
;WITH eski AS (
    SELECT ReceteID, ReceteTarihi,
           'RCT' + CAST(YEAR(ReceteTarihi) AS VARCHAR(4)) AS OnEk,
           ROW_NUMBER() OVER (PARTITION BY YEAR(ReceteTarihi) ORDER BY ReceteID) AS Sira
    FROM RECETE WHERE ReceteNo LIKE 'RCT-%'
)
UPDATE r
SET ReceteNo = e.OnEk + RIGHT('000' + CAST(e.Sira + ISNULL((
        SELECT MAX(TRY_CAST(SUBSTRING(x.ReceteNo, 8, 10) AS INT)) FROM RECETE x
        WHERE x.ReceteNo LIKE e.OnEk + '%'), 0) AS VARCHAR(10)), 3)
FROM RECETE r JOIN eski e ON e.ReceteID = r.ReceteID;
GO

/* ---------------------------------------------------------------------
   4) Tanı kodları: ICD-10
   --------------------------------------------------------------------- */
UPDATE t SET TaniKodu = k.Icd
FROM TANI t
JOIN (VALUES
    (N'T001', 'I10'),    -- Hipertansiyon
    (N'T002', 'E11'),    -- Tip 2 Diyabet
    (N'T003', 'J11'),    -- Grip
    (N'T004', 'D64.9'),  -- Anemi
    (N'T005', 'G43'),    -- Migren
    (N'T006', 'J45'),    -- Astım
    (N'T007', 'K29'),    -- Gastrit
    (N'T008', 'M51.2'),  -- Bel fıtığı
    (N'T009', 'E78.0'),  -- Kolesterol yüksekliği
    (N'T010', 'J40'),    -- Bronşit
    (N'T011', 'J06.9'),  -- Üst solunum yolu enfeksiyonu
    (N'T012', 'N39.0'),  -- İdrar yolu enfeksiyonu
    (N'T013', 'M81'),    -- Osteoporoz
    (N'T014', 'J30.4'),  -- Alerjik rinit
    (N'T015', 'H10')     -- Konjonktivit
) k(Eski, Icd) ON k.Eski = t.TaniKodu;
GO

-- Kontrol
SELECT name AS TriggerAdi, OBJECT_NAME(parent_id) AS Tablo,
       CASE is_instead_of_trigger WHEN 1 THEN 'INSTEAD OF' ELSE 'AFTER' END AS Tur
FROM sys.triggers ORDER BY Tablo;
SELECT FaturaNo, ToplamTutar, SgkPayi, HastaPayi, OdenenTutar, KalanTutar, Durum FROM vw_FaturaOdemeDurumu;
SELECT ReceteNo FROM RECETE;
SELECT TaniKodu, TaniAdi FROM TANI;
