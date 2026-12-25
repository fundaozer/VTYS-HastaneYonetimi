using HastaneYonetimDB.Models;
using HastaneYonetimDB.Services;
using Microsoft.EntityFrameworkCore;

namespace HastaneYonetimDB.Data;

// Sayfaların kullandığı listeler; hepsi veritabanından okunur.
// Her istek (sayfa açılışı) için bir kez oluşturulur. Bir liste ilk
// kullanıldığında sorgu çalışır, aynı sayfada tekrar kullanılırsa
// yeniden sorgulanmaz (Lazy). Böylece her sayfa yalnız ihtiyacı olan tabloları okur.
public class HastaneVeri
{
    private readonly HastaneDbContext _db;

    // Listeler yalnız erişilen doktorların kayıtlarını içerir (YetkiServisi.ErisilenDoktorlar):
    // doktor girişinde yalnız kendisi, bölüm sekreterinde bölümünün doktorları.
    //   randevu: RANDEVU.DoktorID · muayene/reçete/tahlil: muayenenin randevusu o doktorların
    //   yatış: YATIS.DoktorID ya da ameliyat ekibinde oldukları yatış · hasta: bunların hastaları.
    // Yönetici ve personel (hemşire) için süzgeç yoktur (null).
    private readonly List<int>? _erisilen;
    private readonly YetkiServisi _yetki;

    public HastaneVeri(HastaneDbContext db, YetkiServisi yetki)
    {
        _db = db;
        _yetki = yetki;
        _erisilen = yetki.ErisilenDoktorlar?.ToList();
        var erisilen = _erisilen;
        _ameliyatlarim = new(() => erisilen == null ? null :
            db.AmeliyatDoktorlari.Where(e => erisilen.Contains(e.DoktorID)).Select(e => e.AmeliyatID).ToHashSet());
        _hastalarim = new(() => erisilen == null ? null :
            Randevular.Select(r => r.HastaID)
              .Concat(Yatislar.Select(y => y.HastaID)).ToHashSet());
        _bolumler = new(() => db.Bolumler.AsNoTracking().OrderBy(b => b.BolumAdi).ToList());
        _hastalar = new(() => db.Hastalar.AsNoTracking().ToList().Where(h => Kendisinin(h.HastaID)).ToList());
        _randevular = new(() => erisilen == null
            ? db.Randevular.AsNoTracking().ToList()
            : db.Randevular.AsNoTracking().Where(r => erisilen.Contains(r.DoktorID)).ToList());
        _odalar = new(() => db.Odalar.AsNoTracking().OrderBy(o => o.OdaNo).ToList());
        _yatislar = new(() =>
        {
            var liste = db.Yatislar.AsNoTracking().ToList();
            if (erisilen == null) return liste;
            var ameliyatlarim = _ameliyatlarim.Value!.ToList();
            var ameliyatYatislari = db.Ameliyatlar.Where(a => ameliyatlarim.Contains(a.AmeliyatID)).Select(a => a.YatisID).ToHashSet();
            return liste.Where(y => erisilen.Contains(y.DoktorID) || ameliyatYatislari.Contains(y.YatisID)).ToList();
        });
        _odaDolulugu = new(() => db.Yatislar.Where(y => y.TaburcuTarihi == null)
            .GroupBy(y => y.OdaID).Select(g => new { g.Key, Sayi = g.Count() }).ToDictionary(x => x.Key, x => x.Sayi));
        _faturalar = new(FaturalariOku);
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
    private readonly Lazy<Dictionary<int, int>> _odaDolulugu;
    private readonly Lazy<HashSet<int>?> _ameliyatlarim;
    private readonly Lazy<HashSet<int>?> _hastalarim;

    // Doktorun ya da sekreterin bölümünün hastaları ve ameliyatları; diğer roller için null.
    public IReadOnlySet<int>? ErisilenHastalar => _hastalarim.Value;
    public IReadOnlySet<int>? ErisilenAmeliyatlar => _ameliyatlarim.Value;
    public bool Kendisinin(int hastaId) => _hastalarim.Value?.Contains(hastaId) ?? true;

    // Doktor listesi: sekreter yalnız bölümünün doktorlarını görür. (Doktorlar listesi süzülmez;
    // ameliyat ekibindeki başka bölüm doktorunun adı da ondan bulunur.)
    public IEnumerable<Doktor> GorunenDoktorlar =>
        _yetki.Sekreter ? Doktorlar.Where(d => _yetki.DoktoraErisir(d.DoktorID)) : Doktorlar;

    // Odada şu an yatan kişi sayısı: hasta adları süzülse de oda doluluğu doğru görünsün
    public int OdadaYatan(int odaId) => _odaDolulugu.Value.GetValueOrDefault(odaId);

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
        var randevularim = Randevular.Select(r => r.RandevuID).ToHashSet();
        var liste = _db.Muayeneler.AsNoTracking().ToList()
            .Where(m => _erisilen == null || randevularim.Contains(m.RandevuID)).ToList();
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
        var muayenelerim = Muayeneler.Select(m => m.MuayeneID).ToHashSet();
        var liste = _db.Receteler.AsNoTracking().ToList()
            .Where(r => _erisilen == null || muayenelerim.Contains(r.MuayeneID)).ToList();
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
        var muayenelerim = Muayeneler.Select(m => m.MuayeneID).ToHashSet();
        var liste = _db.LabTalepleri.AsNoTracking().ToList()
            .Where(t => _erisilen == null || muayenelerim.Contains(t.MuayeneID)).ToList();
        var sonuclar = _db.LabSonuclari.AsNoTracking().ToDictionary(s => s.TalepID, s => s.SonucDegeri);
        foreach (var t in liste)
            t.SonucDegeri = sonuclar.GetValueOrDefault(t.TalepID);
        return liste;
    }

    // FATURA: sekreter, içinde bölümünün bir hizmeti (muayene, tahlil, yatış, ameliyat) olan faturaları görür.
    // Hasta iki bölüme gittiyse her bölüm yalnız kendi faturasını görür. Kalemi olmayan fatura ve diğer roller hastaya göre süzülür.
    private List<Fatura> FaturalariOku()
    {
        var liste = _db.Faturalar.AsNoTracking().ToList();
        if (!_yetki.Sekreter) return liste.Where(f => Kendisinin(f.HastaID)).ToList();
        var muayenelerim = Muayeneler.Select(m => m.MuayeneID).ToHashSet();
        var taleplerim = LabTalepleri.Select(t => t.TalepID).ToHashSet();
        var yatislarim = Yatislar.Select(y => y.YatisID).ToHashSet();
        var ameliyatlarim = _ameliyatlarim.Value!;
        var kalemler = _db.FaturaDetaylari.AsNoTracking().ToList().ToLookup(d => d.FaturaID);
        return liste.Where(f => kalemler[f.FaturaID].Any()
            ? kalemler[f.FaturaID].Any(d =>
                (d.MuayeneID is int m && muayenelerim.Contains(m)) || (d.TalepID is int t && taleplerim.Contains(t)) ||
                (d.YatisID is int y && yatislarim.Contains(y)) || (d.AmeliyatID is int a && ameliyatlarim.Contains(a)))
            : Kendisinin(f.HastaID)).ToList();
    }

    // Adres elle yazılsa da sekretere başka bölümün kaydı açılmasın diye sayfalar bunlarla kontrol eder
    public bool MuayeneyeErisir(int muayeneId) => !_yetki.Sekreter || MuayeneBul(muayeneId) != null;
    public bool FaturayaErisir(int faturaId) => Faturalar.Any(f => f.FaturaID == faturaId);
    public bool YatisaErisir(int yatisId) => !_yetki.Sekreter || Yatislar.Any(y => y.YatisID == yatisId);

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
