using HastaneYonetimDB.Models;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Data;

// Sayfaların kullandığı listeler; hepsi veritabanından okunur.
// Her istek (sayfa açılışı) için bir kez oluşturulur. Bir liste ilk
// kullanıldığında sorgu çalışır, aynı sayfada tekrar kullanılırsa
// yeniden sorgulanmaz (Lazy). Böylece her sayfa yalnız ihtiyacı olan tabloları okur.
public class HastaneVeri
{
    private readonly HastaneDbContext _db;

    public HastaneVeri(HastaneDbContext db)
    {
        _db = db;
        _bolumler = new(() => db.Bolumler.AsNoTracking().OrderBy(b => b.BolumAdi).ToList());
        _hastalar = new(() => db.Hastalar.AsNoTracking().ToList());
        _randevular = new(() => db.Randevular.AsNoTracking().ToList());
        _odalar = new(() => db.Odalar.AsNoTracking().OrderBy(o => o.OdaNo).ToList());
        _yatislar = new(() => db.Yatislar.AsNoTracking().ToList());
        _faturalar = new(() => db.Faturalar.AsNoTracking().ToList());
        _labTestleri = new(() => db.LabTestleri.AsNoTracking().OrderBy(t => t.TestAdi).ToList());
        _doktorlar = new(DoktorlariOku);
        _muayeneler = new(MuayeneleriOku);
        _receteler = new(ReceteleriOku);
        _labTalepleri = new(LabTalepleriniOku);
    }

    private readonly Lazy<List<Bolum>> _bolumler;
    private readonly Lazy<List<Hasta>> _hastalar;
    private readonly Lazy<List<Randevu>> _randevular;
    private readonly Lazy<List<Oda>> _odalar;
    private readonly Lazy<List<Yatis>> _yatislar;
    private readonly Lazy<List<Fatura>> _faturalar;
    private readonly Lazy<List<LabTesti>> _labTestleri;
    private readonly Lazy<List<Doktor>> _doktorlar;
    private readonly Lazy<List<Muayene>> _muayeneler;
    private readonly Lazy<List<Recete>> _receteler;
    private readonly Lazy<List<LabTalebi>> _labTalepleri;

    public List<Bolum> Bolumler => _bolumler.Value;
    public List<Hasta> Hastalar => _hastalar.Value;
    public List<Randevu> Randevular => _randevular.Value;
    public List<Oda> Odalar => _odalar.Value;
    public List<Yatis> Yatislar => _yatislar.Value;
    public List<Fatura> Faturalar => _faturalar.Value;
    public List<LabTesti> LabTestleri => _labTestleri.Value;
    public List<Doktor> Doktorlar => _doktorlar.Value;
    public List<Muayene> Muayeneler => _muayeneler.Value;
    public List<Recete> Receteler => _receteler.Value;
    public List<LabTalebi> LabTalepleri => _labTalepleri.Value;

    // DOKTOR JOIN PERSONEL: doktorun adı, bölümü ve iletişimi PERSONEL tablosunda
    private List<Doktor> DoktorlariOku() =>
        (from d in _db.Doktorlar.AsNoTracking()
         join p in _db.Personeller.AsNoTracking() on d.PersonelID equals p.PersonelID
         orderby p.Ad
         select new Doktor
         {
             DoktorID = d.DoktorID, PersonelID = d.PersonelID, Unvan = d.Unvan,
             UzmanlikAlani = d.UzmanlikAlani, DiplomaNo = d.DiplomaNo,
             Ad = p.Ad, Soyad = p.Soyad, BolumID = p.BolumID,
             Telefon = p.Telefon, Eposta = p.Eposta, AktifMi = p.AktifMi,
         }).ToList();

    // MUAYENE + tanıları (MUAYENE_TANI JOIN TANI)
    private List<Muayene> MuayeneleriOku()
    {
        var liste = _db.Muayeneler.AsNoTracking().ToList();
        var tanilar = (from mt in _db.MuayeneTanilari.AsNoTracking()
                       join t in _db.Tanilar.AsNoTracking() on mt.TaniID equals t.TaniID
                       select new { mt.MuayeneID, Yazi = t.TaniKodu + " · " + t.TaniAdi }).ToList();
        foreach (var m in liste)
            m.Tanilar = tanilar.Where(t => t.MuayeneID == m.MuayeneID).Select(t => t.Yazi).ToList();
        return liste;
    }

    // RECETE + ilaçları (RECETE_DETAY JOIN ILAC)
    private List<Recete> ReceteleriOku()
    {
        var liste = _db.Receteler.AsNoTracking().ToList();
        var detaylar = (from rd in _db.ReceteDetaylari.AsNoTracking()
                        join i in _db.Ilaclar.AsNoTracking() on rd.IlacID equals i.IlacID
                        select new { rd, i.IlacAdi }).ToList();
        foreach (var r in liste)
            r.Ilaclar = detaylar.Where(x => x.rd.ReceteID == r.ReceteID)
                .Select(x => { x.rd.IlacAdi = x.IlacAdi; return x.rd; }).ToList();
        return liste;
    }

    // LAB_TALEBI + sonucu (LAB_SONUCU, LEFT JOIN: sonucu olmayan talep de gelir)
    private List<LabTalebi> LabTalepleriniOku()
    {
        var liste = _db.LabTalepleri.AsNoTracking().ToList();
        var sonuclar = _db.LabSonuclari.AsNoTracking().ToDictionary(s => s.TalepID, s => s.SonucDegeri);
        foreach (var t in liste)
            t.SonucDegeri = sonuclar.GetValueOrDefault(t.TalepID);
        return liste;
    }

    public Hasta? HastaBul(int id) => Hastalar.FirstOrDefault(h => h.HastaID == id);
    public Doktor? DoktorBul(int id) => Doktorlar.FirstOrDefault(d => d.DoktorID == id);
    public Randevu? RandevuBul(int id) => Randevular.FirstOrDefault(r => r.RandevuID == id);
    public Muayene? MuayeneBul(int id) => Muayeneler.FirstOrDefault(m => m.MuayeneID == id);
    public string BolumAdi(int id) => Bolumler.FirstOrDefault(b => b.BolumID == id)?.BolumAdi ?? "-";

    // Muayene → Randevu → Hasta zincirini tek adımda çözer
    public Hasta? MuayeneHastasi(int muayeneId) =>
        MuayeneBul(muayeneId) is { } m && RandevuBul(m.RandevuID) is { } r ? HastaBul(r.HastaID) : null;
    public Doktor? MuayeneDoktoru(int muayeneId) =>
        MuayeneBul(muayeneId) is { } m && RandevuBul(m.RandevuID) is { } r ? DoktorBul(r.DoktorID) : null;
}
