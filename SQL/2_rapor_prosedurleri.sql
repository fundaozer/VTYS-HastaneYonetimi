-- Ödev 4c: metin kutusuna girilen Ad / Soyad ile arama yapan iki rapor prosedürü.
-- Uygulamada Raporlar > "Ad/Soyad ile arama" bölümünden çağrılır.
-- Boş (NULL) bırakılan alan filtrelenmez: yalnız Ad, yalnız Soyad veya ikisi birlikte aranabilir.
-- CREATE OR ALTER: veritabanında aynı adla varsa günceller, yoksa oluşturur.
USE HastaneYonetimDB;
GO

-- 1) Hasta arama raporu: hastanın bilgileri, yaşı, randevu ve muayene sayısı, son ziyaret
CREATE OR ALTER PROCEDURE sp_HastaAra
    @Ad    NVARCHAR(50) = NULL,
    @Soyad NVARCHAR(50) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET @Ad = NULLIF(LTRIM(RTRIM(@Ad)), N'');
    SET @Soyad = NULLIF(LTRIM(RTRIM(@Soyad)), N'');

    SELECT h.HastaID, h.TCNo, h.Ad, h.Soyad,
           dbo.fn_HastaYasi(h.DogumTarihi) AS Yas,
           h.Telefon, h.SosyalGuvence,
           (SELECT COUNT(*) FROM RANDEVU r WHERE r.HastaID = h.HastaID) AS RandevuSayisi,
           (SELECT COUNT(*) FROM RANDEVU r JOIN MUAYENE m ON m.RandevuID = r.RandevuID WHERE r.HastaID = h.HastaID) AS MuayeneSayisi,
           (SELECT MAX(r.RandevuTarihi) FROM RANDEVU r WHERE r.HastaID = h.HastaID) AS SonRandevu,
           h.AktifMi
    FROM HASTA h
    WHERE (@Ad IS NULL OR h.Ad LIKE N'%' + @Ad + N'%')
      AND (@Soyad IS NULL OR h.Soyad LIKE N'%' + @Soyad + N'%')
    ORDER BY h.Soyad, h.Ad;
END;
GO

-- 2) Doktor randevu raporu: adı/soyadı aranan doktorun randevuları (isteğe bağlı tarih aralığı)
CREATE OR ALTER PROCEDURE sp_DoktorRandevuAra
    @Ad         NVARCHAR(50) = NULL,
    @Soyad      NVARCHAR(50) = NULL,
    @Baslangic  DATE = NULL,
    @Bitis      DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET @Ad = NULLIF(LTRIM(RTRIM(@Ad)), N'');
    SET @Soyad = NULLIF(LTRIM(RTRIM(@Soyad)), N'');

    SELECT p.Ad + N' ' + p.Soyad AS Doktor, b.BolumAdi,
           rn.RandevuTarihi, rn.RandevuSaati,
           h.Ad + N' ' + h.Soyad AS Hasta, h.TCNo,
           rn.RandevuTuru, rn.Durum
    FROM RANDEVU rn
    JOIN DOKTOR d   ON d.DoktorID = rn.DoktorID
    JOIN PERSONEL p ON p.PersonelID = d.PersonelID
    JOIN BOLUM b    ON b.BolumID = p.BolumID
    JOIN HASTA h    ON h.HastaID = rn.HastaID
    WHERE (@Ad IS NULL OR p.Ad LIKE N'%' + @Ad + N'%')
      AND (@Soyad IS NULL OR p.Soyad LIKE N'%' + @Soyad + N'%')
      AND (@Baslangic IS NULL OR rn.RandevuTarihi >= @Baslangic)
      AND (@Bitis IS NULL OR rn.RandevuTarihi <= @Bitis)
    ORDER BY rn.RandevuTarihi DESC, rn.RandevuSaati DESC;
END;
GO

-- Örnek kullanım
-- EXEC sp_HastaAra @Ad = N'Ahmet';
-- EXEC sp_HastaAra @Soyad = N'Kara';
-- EXEC sp_DoktorRandevuAra @Ad = N'Ayşe', @Soyad = N'Çelik';
