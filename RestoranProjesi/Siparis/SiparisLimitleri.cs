namespace RestoranProjesi.Siparis
{
    // =============================================================
    // QR SİPARİŞ LİMİTLERİ
    // =============================================================
    // appsettings.json → "SiparisLimitleri" bölümünden okunur.
    // Değerler eksik, sıfır veya negatifse varsayılan kullanılır.
    // Veritabanı sütun boyutlarını aşan değerler sütun sınırına
    // indirilir; şema değişmeden bu sınırlar yükseltilemez.

    public sealed class SiparisLimitleri
    {
        public const string BolumAdi = "SiparisLimitleri";


        // ---------------------------------------------------------
        // VERİTABANI SINIRLARI (RestoranProje şeması)
        // ---------------------------------------------------------

        // siparisler.notlar nvarchar(500)
        public const int SiparisNotuSutunUzunlugu = 500;

        // siparis_detay.notlar nvarchar(300)
        public const int UrunNotuSutunUzunlugu = 300;

        // siparisler.toplam_tutar decimal(10,2)
        public const decimal ToplamTutarSutunMaksimumu = 99_999_999.99m;

        // Detaylar tek bir INSERT ile eklenir: satır başına
        // 4 parametre (+2 ortak). SQL Server en fazla 2100
        // parametre ve 1000 VALUES satırı kabul eder.
        public const int SatirSayisiUstSiniri = 500;


        // ---------------------------------------------------------
        // AYARLANABİLİR LİMİTLER (varsayılanlar)
        // ---------------------------------------------------------

        public int MaksimumSatirSayisi { get; set; } = 30;

        public int MaksimumAdet { get; set; } = 20;

        public int MaksimumSiparisNotuUzunlugu { get; set; } =
            SiparisNotuSutunUzunlugu;

        public int MaksimumUrunNotuUzunlugu { get; set; } =
            UrunNotuSutunUzunlugu;

        public decimal MaksimumToplamTutar { get; set; } =
            ToplamTutarSutunMaksimumu;

        public long MaksimumIstekBoyutuByte { get; set; } = 131_072;

        // Bir masa oturumunda aynı anda en fazla bu kadar
        // 'onay_bekliyor' durumunda QR siparişi olabilir. Garson
        // onaylayınca/reddedince sayı düşer.
        public int MaksimumBekleyenSiparis { get; set; } = 5;


        // ---------------------------------------------------------
        // OKU + DOĞRULA
        // ---------------------------------------------------------

        public static SiparisLimitleri Oku(IConfiguration configuration)
        {
            SiparisLimitleri varsayilan =
                new SiparisLimitleri();

            SiparisLimitleri ayar =
                configuration
                    .GetSection(BolumAdi)
                    .Get<SiparisLimitleri>()
                ?? new SiparisLimitleri();


            return new SiparisLimitleri
            {
                MaksimumSatirSayisi =
                    Math.Min(
                        Pozitif(
                            ayar.MaksimumSatirSayisi,
                            varsayilan.MaksimumSatirSayisi),
                        SatirSayisiUstSiniri),

                MaksimumAdet =
                    Pozitif(
                        ayar.MaksimumAdet,
                        varsayilan.MaksimumAdet),

                MaksimumSiparisNotuUzunlugu =
                    Math.Min(
                        Pozitif(
                            ayar.MaksimumSiparisNotuUzunlugu,
                            varsayilan.MaksimumSiparisNotuUzunlugu),
                        SiparisNotuSutunUzunlugu),

                MaksimumUrunNotuUzunlugu =
                    Math.Min(
                        Pozitif(
                            ayar.MaksimumUrunNotuUzunlugu,
                            varsayilan.MaksimumUrunNotuUzunlugu),
                        UrunNotuSutunUzunlugu),

                MaksimumToplamTutar =
                    ayar.MaksimumToplamTutar > 0
                        ? Math.Min(
                            ayar.MaksimumToplamTutar,
                            ToplamTutarSutunMaksimumu)
                        : varsayilan.MaksimumToplamTutar,

                MaksimumIstekBoyutuByte =
                    ayar.MaksimumIstekBoyutuByte > 0
                        ? ayar.MaksimumIstekBoyutuByte
                        : varsayilan.MaksimumIstekBoyutuByte,

                MaksimumBekleyenSiparis =
                    Pozitif(
                        ayar.MaksimumBekleyenSiparis,
                        varsayilan.MaksimumBekleyenSiparis)
            };
        }


        private static int Pozitif(int deger, int varsayilan)
        {
            return deger > 0
                ? deger
                : varsayilan;
        }
    }
}
