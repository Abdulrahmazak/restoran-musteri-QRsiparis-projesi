namespace RestoranProjesi.Yonetim
{
    // =============================================================
    // KESTREL UÇ NOKTALARI
    // =============================================================
    // appsettings.json → "Endpoints" bölümünden okunur.
    //
    //   PublicPort : Müşteri ucu. Tüm ağ arayüzlerinde dinlenir
    //                (QR kodlar bu porta yönlenir).
    //   AdminPort  : Yönetim ucu. YALNIZCA 127.0.0.1 üzerinde
    //                dinlenir; ağdaki başka bir cihaz bu porta
    //                bağlanamaz.
    //
    // Geçersiz değerde uygulama açılışta açık bir hata ile durur;
    // yanlış bir portla sessizce açılmaz.

    public sealed class UcNoktaAyarlari
    {
        public const string BolumAdi = "Endpoints";

        public int PublicPort { get; set; } = 5000;

        public int AdminPort { get; set; } = 5001;


        public static UcNoktaAyarlari Oku(IConfiguration configuration)
        {
            UcNoktaAyarlari ayar =
                configuration
                    .GetSection(BolumAdi)
                    .Get<UcNoktaAyarlari>()
                ?? new UcNoktaAyarlari();


            PortuDogrula(ayar.PublicPort, "PublicPort");

            PortuDogrula(ayar.AdminPort, "AdminPort");


            if (ayar.PublicPort == ayar.AdminPort)
            {
                throw new InvalidOperationException(
                    $"{BolumAdi}:PublicPort ve {BolumAdi}:AdminPort " +
                    $"aynı olamaz ({ayar.PublicPort}).");
            }


            return ayar;
        }


        private static void PortuDogrula(int port, string ad)
        {
            if (port < 1 || port > 65535)
            {
                throw new InvalidOperationException(
                    $"{BolumAdi}:{ad} geçerli bir port değil ({port}).");
            }
        }
    }
}
