using System.Globalization;
using System.Text;

namespace HastaneYonetimDB.Services;

// Excel'in Türkçe ayarlarıyla doğrudan açılan CSV: ayraç ";" ve UTF-8 BOM (Türkçe karakterler bozulmaz)
public static class Csv
{
    public static readonly CultureInfo Tr = new("tr-TR");

    public static byte[] Olustur(IEnumerable<string> basliklar, IEnumerable<IEnumerable<object?>> satirlar)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(";", basliklar.Select(Kacis)));
        foreach (var s in satirlar)
            sb.AppendLine(string.Join(";", s.Select(Deger)));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public static string Deger(object? d) => d switch
    {
        null or DBNull => "",
        DateTime t => Kacis(t.TimeOfDay == TimeSpan.Zero ? t.ToString("dd.MM.yyyy") : t.ToString("dd.MM.yyyy HH:mm")),
        DateOnly t => t.ToString("dd.MM.yyyy"),
        TimeOnly t => t.ToString("HH:mm"),
        TimeSpan t => t.ToString(@"hh\:mm"),
        bool b => b ? "1" : "0",
        decimal m => m.ToString("0.##", Tr),
        IFormattable f => Kacis(f.ToString(null, Tr)),
        _ => Kacis(d.ToString()!),
    };

    private static string Kacis(string s) =>
        s.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    // İçe aktarma: ayraç ; veya , (ilk satıra bakılır), tırnaklı alanlar desteklenir
    public static List<string[]> Oku(string metin)
    {
        metin = metin.TrimStart('﻿');
        var ilkSatir = metin.Split('\n')[0];
        char ayrac = ilkSatir.Count(c => c == ';') >= ilkSatir.Count(c => c == ',') ? ';' : ',';
        var satirlar = new List<string[]>();
        var alanlar = new List<string>();
        var alan = new StringBuilder();
        bool tirnak = false;
        for (int i = 0; i < metin.Length; i++)
        {
            char c = metin[i];
            if (tirnak)
            {
                if (c == '"' && i + 1 < metin.Length && metin[i + 1] == '"') { alan.Append('"'); i++; }
                else if (c == '"') tirnak = false;
                else alan.Append(c);
            }
            else if (c == '"') tirnak = true;
            else if (c == ayrac) { alanlar.Add(alan.ToString()); alan.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < metin.Length && metin[i + 1] == '\n') i++;
                alanlar.Add(alan.ToString()); alan.Clear();
                if (alanlar.Any(a => a.Trim() != "")) satirlar.Add(alanlar.Select(a => a.Trim()).ToArray());
                alanlar = new();
            }
            else alan.Append(c);
        }
        alanlar.Add(alan.ToString());
        if (alanlar.Any(a => a.Trim() != "")) satirlar.Add(alanlar.Select(a => a.Trim()).ToArray());
        return satirlar;
    }
}
