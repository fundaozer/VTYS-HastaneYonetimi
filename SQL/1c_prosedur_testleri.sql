BEGIN TRAN;
DECLARE @bugun date = CAST(GETDATE() AS date);
DECLARE @sek int = (SELECT KullaniciID FROM KULLANICI WHERE KullaniciAdi='seda.kara');

-- 1) Aynı TC ile ikinci kez hasta ekleme
DECLARE @tc char(11) = (SELECT TOP 1 TCNo FROM HASTA);
BEGIN TRY EXEC sp_HastaEkle @tc, N'Deneme', N'Kişi', '1990-01-01', 'E', '05550000000', 'A+'; END TRY
BEGIN CATCH PRINT '1) Aynı TC: ' + ERROR_MESSAGE(); END CATCH;

-- 2) Aynı doktor, gün ve saate ikinci randevu
BEGIN TRY EXEC sp_RandevuOlustur 3, 1, @sek, @bugun, '15:00', 'Muayene', NULL; END TRY
BEGIN CATCH PRINT '2) Çakışan randevu: ' + ERROR_MESSAGE(); END CATCH;

-- 3) Geçmiş tarihe randevu
BEGIN TRY EXEC sp_RandevuOlustur 3, 2, @sek, '2020-01-01', '10:00', 'Muayene', NULL; END TRY
BEGIN CATCH PRINT '3) Geçmiş tarih: ' + ERROR_MESSAGE(); END CATCH;

-- 4) Kalan borçtan fazla ödeme
DECLARE @f int = (SELECT TOP 1 FaturaID FROM FATURA WHERE Durum <> 'Iptal' AND dbo.fn_FaturaKalanBorc(FaturaID) > 0);
DECLARE @fazla decimal(12,2) = dbo.fn_FaturaKalanBorc(@f) + 1000;
BEGIN TRY EXEC sp_OdemeAl @f, @fazla, 'Nakit'; END TRY
BEGIN CATCH PRINT '4) Fazla ödeme: ' + ERROR_MESSAGE(); END CATCH;

-- 5) İptal edilmiş faturaya ödeme (fatura önce iptal edilir, sonda ROLLBACK ile geri alınır)
UPDATE FATURA SET Durum = 'Iptal' WHERE FaturaID = @f;
BEGIN TRY EXEC sp_OdemeAl @f, 10, 'Nakit'; END TRY
BEGIN CATCH PRINT '5) İptal faturaya ödeme: ' + ERROR_MESSAGE(); END CATCH;

ROLLBACK;