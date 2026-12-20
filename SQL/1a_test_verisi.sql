SET XACT_ABORT ON;
BEGIN TRY
BEGIN TRAN;

-- 1) KULLANICI: sekreterler RolID 3, doktorlar RolID 2
INSERT INTO KULLANICI (PersonelID, KullaniciAdi, SifreHash, RolID) VALUES
(19,'seda.kara','hash123',3),
(20,'furkan.cetin','hash123',3),
(1,'ahmet.yilmaz','hash123',2),
(4,'ayse.celik','hash123',2),
(7,'zeynep.arslan','hash123',2),
(10,'murat.yildiz','hash123',2),
(13,'burcu.aksoy','hash123',2),
(16,'kerem.gunes','hash123',2);

DECLARE @sek1 int = (SELECT KullaniciID FROM KULLANICI WHERE KullaniciAdi='seda.kara');
DECLARE @sek2 int = (SELECT KullaniciID FROM KULLANICI WHERE KullaniciAdi='furkan.cetin');
DECLARE @bugun date = CAST(GETDATE() AS date);
DECLARE @yarin date = DATEADD(DAY,1,@bugun);
DECLARE @ileri date = DATEADD(DAY,3,@bugun);

-- 2) RANDEVU: 12 adet, sp_RandevuOlustur ile
-- Parametre sırası: HastaID, DoktorID, KullaniciID, Tarih, Saat, RandevuTuru, Notlar
-- Bugünkü 6 randevu (bunlara muayene yapılacak)
EXEC sp_RandevuOlustur 1, 1, @sek1, @bugun, '15:00', 'Muayene', N'Baş ağrısı şikayeti';
EXEC sp_RandevuOlustur 2, 2, @sek1, @bugun, '15:30', 'Muayene', N'Kan şekeri kontrolü';
EXEC sp_RandevuOlustur 3, 3, @sek2, @bugun, '16:00', 'Muayene', N'Öksürük, ateş';
EXEC sp_RandevuOlustur 4, 4, @sek2, @bugun, '16:30', 'Kontrol', N'Tansiyon takibi';
EXEC sp_RandevuOlustur 5, 5, @sek1, @bugun, '17:00', 'Muayene', N'Mide ağrısı';
EXEC sp_RandevuOlustur 1, 6, @sek2, @bugun, '17:30', 'Muayene', N'Nefes darlığı';
-- İleri tarihli 6 randevu (Planlandi olarak kalacak)
EXEC sp_RandevuOlustur 2, 1, @sek1, @yarin, '09:00', 'Kontrol', NULL;
EXEC sp_RandevuOlustur 3, 2, @sek1, @yarin, '10:00', 'Muayene', NULL;
EXEC sp_RandevuOlustur 4, 3, @sek2, @yarin, '11:00', N'Konsültasyon', NULL;
EXEC sp_RandevuOlustur 5, 4, @sek2, @ileri, '09:30', 'Muayene', NULL;
EXEC sp_RandevuOlustur 1, 5, @sek1, @ileri, '10:30', 'Kontrol', NULL;
EXEC sp_RandevuOlustur 2, 6, @sek2, @ileri, '14:00', 'Muayene', NULL;

-- 3) MUAYENE + tanı: bugünkü 5 randevu için, sp_MuayeneKaydet ile
-- Parametre sırası: RandevuID, TaniID, TaniTuru, Sikayet, Bulgular, TaniAciklama
DECLARE @r1 int = (SELECT RandevuID FROM RANDEVU WHERE DoktorID=1 AND RandevuTarihi=@bugun AND RandevuSaati='15:00');
DECLARE @r2 int = (SELECT RandevuID FROM RANDEVU WHERE DoktorID=2 AND RandevuTarihi=@bugun AND RandevuSaati='15:30');
DECLARE @r3 int = (SELECT RandevuID FROM RANDEVU WHERE DoktorID=3 AND RandevuTarihi=@bugun AND RandevuSaati='16:00');
DECLARE @r4 int = (SELECT RandevuID FROM RANDEVU WHERE DoktorID=4 AND RandevuTarihi=@bugun AND RandevuSaati='16:30');
DECLARE @r5 int = (SELECT RandevuID FROM RANDEVU WHERE DoktorID=5 AND RandevuTarihi=@bugun AND RandevuSaati='17:00');

EXEC sp_MuayeneKaydet @r1, 5,  N'Kesin tanı', N'Sık baş ağrısı',  N'Nörolojik muayene normal', N'Migren';
EXEC sp_MuayeneKaydet @r2, 2,  N'Kesin tanı', N'Halsizlik, susama', N'Açlık kan şekeri yüksek', N'Tip 2 diyabet';
EXEC sp_MuayeneKaydet @r3, 3,  N'Ön tanı',    N'Öksürük, ateş',   N'Ateş 38.5, boğaz kızarık', N'Grip şüphesi';
EXEC sp_MuayeneKaydet @r4, 1,  N'Kesin tanı', N'Tansiyon takibi', N'TA 150/95',               N'Hipertansiyon';
EXEC sp_MuayeneKaydet @r5, 7,  N'Ön tanı',    N'Mide ağrısı',     N'Epigastrik hassasiyet',   N'Gastrit şüphesi';

DECLARE @m1 int = (SELECT MuayeneID FROM MUAYENE WHERE RandevuID=@r1);
DECLARE @m2 int = (SELECT MuayeneID FROM MUAYENE WHERE RandevuID=@r2);
DECLARE @m3 int = (SELECT MuayeneID FROM MUAYENE WHERE RandevuID=@r3);
DECLARE @m4 int = (SELECT MuayeneID FROM MUAYENE WHERE RandevuID=@r4);
DECLARE @m5 int = (SELECT MuayeneID FROM MUAYENE WHERE RandevuID=@r5);

-- 4) RECETE + RECETE_DETAY
INSERT INTO RECETE (MuayeneID, ReceteNo, ReceteTuru, ReceteTarihi) VALUES
(@m1,'RCT2026001','Normal',@bugun),
(@m3,'RCT2026002','Normal',@bugun),
(@m4,'RCT2026003','Normal',@bugun);

INSERT INTO RECETE_DETAY (ReceteID, IlacID, Doz, GunlukKullanim, KullanimGunu, KutuAdedi) VALUES
((SELECT ReceteID FROM RECETE WHERE ReceteNo='RCT2026001'), 3, '400 mg', 2, 5, 1),  -- Nurofen
((SELECT ReceteID FROM RECETE WHERE ReceteNo='RCT2026002'), 1, '500 mg', 3, 5, 1),  -- Parol
((SELECT ReceteID FROM RECETE WHERE ReceteNo='RCT2026002'), 2, '1000 mg',2, 7, 1),  -- Augmentin
((SELECT ReceteID FROM RECETE WHERE ReceteNo='RCT2026003'), 5, '50 mg',  1, 30,1);  -- Beloc

-- 5) LAB_TALEBI + LAB_SONUCU
INSERT INTO LAB_TALEBI (TestID, MuayeneID, TalepTarihi, Durum) VALUES
(2, @m2, GETDATE(), 'Sonuclandi'),   -- Açlık Kan Şekeri
(3, @m2, GETDATE(), 'Sonuclandi'),   -- HbA1c
(1, @m3, GETDATE(), 'Sonuclandi'),   -- Tam Kan Sayımı
(9, @m3, GETDATE(), 'Beklemede'),    -- CRP (sonucu henüz yok)
(4, @m4, GETDATE(), 'Sonuclandi');   -- Kolesterol Paneli

INSERT INTO LAB_SONUCU (TalepID, SonucTarihi, SonucDegeri, Aciklama) VALUES
((SELECT TalepID FROM LAB_TALEBI WHERE MuayeneID=@m2 AND TestID=2), GETDATE(), '148 mg/dL', N'Referans: 70-100, yüksek'),
((SELECT TalepID FROM LAB_TALEBI WHERE MuayeneID=@m2 AND TestID=3), GETDATE(), '%7.2',      N'Referans: <5.7, yüksek'),
((SELECT TalepID FROM LAB_TALEBI WHERE MuayeneID=@m3 AND TestID=1), GETDATE(), 'WBC 12.4',  N'Lökositoz'),
((SELECT TalepID FROM LAB_TALEBI WHERE MuayeneID=@m4 AND TestID=4), GETDATE(), 'LDL 165 mg/dL', N'Referans: <130, yüksek');

COMMIT;
PRINT '1a TAMAM - veriler kalıcı olarak eklendi';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    PRINT 'HATA, hiçbir şey eklenmedi: ' + ERROR_MESSAGE();
END CATCH;