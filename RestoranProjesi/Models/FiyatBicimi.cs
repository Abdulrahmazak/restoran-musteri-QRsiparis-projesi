using System.Globalization;

namespace RestoranProjesi.Models
{
    // =============================================================
    // FİYAT BİÇİMİ (YALNIZCA GÖSTERİM)
    // =============================================================
    // Fiyatları her zaman Türkçe biçimde yazar: 1.250,50 ₺
    // Sunucunun işletim sistemi kültüründen bağımsızdır (sabit
    // ayırıcılar). Menu.cshtml'deki JavaScript fiyatYaz() fonksiyonu
    // aynı biçimi üretir.
    //
    // Hesaplama veya veritabanı/JSON için KULLANILMAZ; oralarda
    // sayılar kültürden bağımsız (nokta ondalık) taşınır.

    public static class FiyatBicimi
    {
        private static readonly NumberFormatInfo TurkceSayiBicimi =
            new NumberFormatInfo
            {
                NumberDecimalSeparator = ",",
                NumberGroupSeparator = ".",
                NumberGroupSizes = new[] { 3 },
                NegativeSign = "-"
            };


        public static string Formatla(decimal tutar)
        {
            return tutar.ToString("N2", TurkceSayiBicimi) + " ₺";
        }
    }
}
