using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;

namespace RestoranProjesi.Resimler
{
    // =============================================================
    // ÜRÜN RESİMLERİ KLASÖRÜ
    // =============================================================
    // appsettings → "UrunResimleri:Klasor".
    //
    // Resim adresleri HER DURUMDA aynıdır:
    //     /UrunResimleri/<dosya adı>   (bkz. Pages/Menu.cshtml.cs)
    // Veritabanında yalnızca dosya adı tutulur; değişen tek şey
    // dosyanın diskte nereden okunduğudur.
    //
    //   Klasor boş (varsayılan):
    //       Hiçbir şey eklenmez. Resimler eskisi gibi
    //       wwwroot/UrunResimleri altından sunulur (geliştirme).
    //
    //   Klasor tam yol (ör. C:\RestoranWeb\UrunResimleri):
    //       /UrunResimleri/... istekleri YALNIZCA bu klasörden
    //       sunulur; klasörde olmayan dosya 404 döner. Masaüstü
    //       uygulamasının "WebResimKlasoru" ayarı da aynı klasörü
    //       göstermelidir. Yayın klasörü
    //       (dotnet publish) resim içermez; yeni resimler yeniden
    //       yayın veya yeniden başlatma gerekmeden görünür.
    //
    //   Klasor göreli yol veya klasör yok:
    //       Uygulama yine açılır (menü resimsiz çalışır), açılışta
    //       bir hata loglanır ve /UrunResimleri/... istekleri 404
    //       döner. wwwroot'taki eski kopyaya sessizce DÖNÜLMEZ.
    //       Klasör sonradan oluşturulursa uygulama yeniden
    //       başlatılmalıdır.
    //
    // Güvenlik:
    //   - PhysicalFileProvider klasör dışına çıkan yolları (../)
    //     reddeder; gizli/sistem/nokta ile başlayan dosyaları sunmaz.
    //   - Bu klasörden YALNIZCA resim uzantıları sunulur (bkz.
    //     ResimTurleri; masaüstü uygulamasının kabul ettiği
    //     jpg/jpeg/png/bmp/gif + webp). Klasöre yanlışlıkla konan
    //     .json, .txt, .svg vb. dosyalar 404 döner. (Varsayılan
    //     içerik türü listesi .json gibi türleri de sunardı.)
    //
    // Pipeline'da varsayılan UseStaticFiles()'tan ÖNCE çağrılır.

    public static class UrunResimleriKlasoru
    {
        public const string AyarAdi = "UrunResimleri:Klasor";

        public const string IstekYolu = "/UrunResimleri";


        // Uzantı → içerik türü. Büyük/küçük harf duyarsız (.JPG).
        // .svg BİLEREK yok: betik içerebilir.
        private static readonly Dictionary<string, string> ResimTurleri =
            new(StringComparer.OrdinalIgnoreCase)
            {
                [".jpg"] = "image/jpeg",
                [".jpeg"] = "image/jpeg",
                [".png"] = "image/png",
                [".gif"] = "image/gif",
                [".bmp"] = "image/bmp",
                [".webp"] = "image/webp"
            };


        public static WebApplication UseUrunResimleriKlasoru(
            this WebApplication app)
        {
            string? klasor =
                app.Configuration[AyarAdi];

            if (string.IsNullOrWhiteSpace(klasor))
            {
                return app;
            }


            ILogger logger =
                app.Services
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger(typeof(UrunResimleriKlasoru));


            klasor = klasor.Trim();

            string? hata = null;

            if (!Path.IsPathFullyQualified(klasor))
            {
                hata = "tam yol değil (ör. C:\\RestoranWeb\\UrunResimleri)";
            }
            else if (!Directory.Exists(klasor))
            {
                hata = "klasör bulunamadı veya okunamıyor";
            }


            if (hata != null)
            {
                logger.LogError(
                    "Ürün resimleri sunulamıyor: \"{Ayar}\" = \"{Klasor}\" " +
                    "{Hata}. {Yol}/... istekleri 404 dönecek; menü " +
                    "resimsiz çalışır. Klasörü düzeltip uygulamayı " +
                    "yeniden başlatın.",
                    AyarAdi,
                    klasor,
                    hata,
                    IstekYolu);
            }
            else
            {
                logger.LogInformation(
                    "Ürün resimleri {Yol}/... adresinden şu klasörden " +
                    "sunuluyor: {Klasor}",
                    IstekYolu,
                    klasor);
            }


            // /UrunResimleri/... bu dalda BİTER: dosya klasörde yoksa
            // (veya klasör geçersizse) 404 döner; wwwroot/UrunResimleri
            // altındaki eski kopyaya hiçbir durumda düşülmez.
            app.Map(IstekYolu, resimler =>
            {
                if (hata == null)
                {
                    resimler.UseStaticFiles(new StaticFileOptions
                    {
                        FileProvider = new PhysicalFileProvider(klasor),

                        ContentTypeProvider =
                            new FileExtensionContentTypeProvider(
                                ResimTurleri),

                        ServeUnknownFileTypes = false
                    });
                }

                resimler.Run(context =>
                {
                    context.Response.StatusCode =
                        StatusCodes.Status404NotFound;

                    return Task.CompletedTask;
                });
            });

            return app;
        }
    }
}
