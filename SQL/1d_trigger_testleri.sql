BEGIN TRAN;
------ A) Taburcu → oda Musait ------
DECLARE @y int = (SELECT TOP 1 y.YatisID FROM YATIS y JOIN ODA o ON o.OdaID=y.OdaID
                  WHERE y.TaburcuTarihi IS NULL AND o.Durum='Dolu');
SELECT 'ÖNCE' AS An, y.YatisID, o.OdaNo, o.Durum FROM YATIS y JOIN ODA o ON o.OdaID=y.OdaID WHERE y.YatisID=@y;
UPDATE YATIS SET TaburcuTarihi = CAST(GETDATE() AS date) WHERE YatisID=@y;
SELECT 'SONRA' AS An, y.YatisID, o.OdaNo, o.Durum FROM YATIS y JOIN ODA o ON o.OdaID=y.OdaID WHERE y.YatisID=@y;

------ B) Kısmi ve tam ödeme → fatura durumu ------
EXEC sp_FaturaOlustur 1, 'FTR-TEST-01', 1000, 600;   -- Toplam 1000, SGK 600, hasta payı 400
DECLARE @f int = (SELECT FaturaID FROM FATURA WHERE FaturaNo='FTR-TEST-01');
SELECT 'Yeni fatura' AS An, FaturaNo, HastaPayi, Durum, dbo.fn_FaturaKalanBorc(FaturaID) AS Kalan FROM FATURA WHERE FaturaID=@f;

EXEC sp_OdemeAl @f, 150, 'Nakit';
SELECT 'Kısmi ödeme sonrası' AS An, FaturaNo, Durum, dbo.fn_FaturaKalanBorc(FaturaID) AS Kalan FROM FATURA WHERE FaturaID=@f;

DECLARE @kalan decimal(12,2) = dbo.fn_FaturaKalanBorc(@f);
EXEC sp_OdemeAl @f, @kalan, 'Havale';
SELECT 'Tam ödeme sonrası' AS An, FaturaNo, Durum, dbo.fn_FaturaKalanBorc(FaturaID) AS Kalan FROM FATURA WHERE FaturaID=@f;
ROLLBACK;