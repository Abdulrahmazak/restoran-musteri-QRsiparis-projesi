using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;

namespace RestoranProjesi.Guvenlik
{
    // =============================================================
    // HIZ LİMİTİ AYARLARI
    // =============================================================
    // appsettings.json → "RateLimit" bölümünden UYGULAMA AÇILIRKEN
    // okunur; değişiklik için uygulama yeniden başlatılmalıdır.
    // Değerler eksik, sıfır veya negatifse varsayılan kullanılır.
    //
    // Tüm limitler "son 60 saniyede en fazla N istek" biçimindedir
    // (kayan pencere, 10 saniyelik 6 dilim). Limit aşılınca istek
    // sıraya alınmaz, hemen 429 döner.

    public sealed class HizLimitiAyarlari
    {
        public const string BolumAdi = "RateLimit";

        // Aynı IP adresinden dakikada en fazla sipariş gönderimi
        // (başarılı, başarısız, tekrar dahil her POST).
        public int SiparisIpBasinaDakikada { get; set; } = 10;

        // Aynı masa QR'ından (token) dakikada en fazla sipariş
        // gönderimi; masadaki tüm telefonlar toplamı.
        public int SiparisMasaBasinaDakikada { get; set; } = 20;

        // Aynı IP adresinden dakikada en fazla menü sayfası açma /
        // yenileme. Resimler, CSS ve JS bu sayıya DAHİL DEĞİLDİR
        // (statik dosyalar hız limitinden önce sunulur).
        public int MenuIpBasinaDakikada { get; set; } = 60;


        public static HizLimitiAyarlari Oku(IConfiguration configuration)
        {
            HizLimitiAyarlari varsayilan =
                new HizLimitiAyarlari();

            HizLimitiAyarlari ayar =
                configuration
                    .GetSection(BolumAdi)
                    .Get<HizLimitiAyarlari>()
                ?? new HizLimitiAyarlari();


            return new HizLimitiAyarlari
            {
                SiparisIpBasinaDakikada =
                    Pozitif(
                        ayar.SiparisIpBasinaDakikada,
                        varsayilan.SiparisIpBasinaDakikada),

                SiparisMasaBasinaDakikada =
                    Pozitif(
                        ayar.SiparisMasaBasinaDakikada,
                        varsayilan.SiparisMasaBasinaDakikada),

                MenuIpBasinaDakikada =
                    Pozitif(
                        ayar.MenuIpBasinaDakikada,
                        varsayilan.MenuIpBasinaDakikada)
            };
        }


        private static int Pozitif(int deger, int varsayilan)
        {
            return deger > 0
                ? deger
                : varsayilan;
        }
    }


    // =============================================================
    // HIZ LİMİTİ (ASP.NET Core yerleşik rate limiter)
    // =============================================================
    // Yalnızca müşteri menü sayfasına (/Menu) uygulanır:
    //
    //   GET/HEAD /Menu          → IP başına   (MenuIpBasinaDakikada)
    //   POST /Menu (sipariş)    → IP başına   (SiparisIpBasinaDakikada)
    //                             VE masa token'ı başına
    //                             (SiparisMasaBasinaDakikada)
    //
    // Diğer sayfalar, yönetim sayfaları ve statik dosyalar
    // sınırlanmaz.
    //
    // IP ADRESİ: YALNIZCA bağlantının gerçek uzak adresi
    // (Connection.RemoteIpAddress). X-Forwarded-For vb. başlıklara
    // GÜVENİLMEZ; forwarded headers yapılandırılmamıştır. Uygulama
    // ileride bir tünel / ters vekil (reverse proxy) arkasına
    // alınırsa tüm istekler vekilin IP'sinden geliyormuş gibi
    // görünür ve IP limiti TÜM müşterileri birlikte sayar; o zaman
    // bu limit yeniden tasarlanmalıdır.
    //
    // Loglara IP adresi veya token YAZILMAZ.

    public static class HizLimiti
    {
        // Sayfa (429 cevabında) bu mesajı gösterir.
        public const string MusteriMesaji =
            "Çok fazla istek gönderildi. Lütfen biraz bekleyip " +
            "tekrar deneyin.";

        private const string MenuSayfasi = "/Menu";


        public static IServiceCollection AddHizLimiti(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            HizLimitiAyarlari ayar =
                HizLimitiAyarlari.Oku(configuration);


            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode =
                    StatusCodes.Status429TooManyRequests;


                // İki limiter zincirlenir; istek ikisinden de izin
                // almalıdır. Uygulanmayan isteklerde NoLimiter döner.
                options.GlobalLimiter =
                    PartitionedRateLimiter.CreateChained(
                        PartitionedRateLimiter.Create<HttpContext, string>(
                            context => IpBolumu(context, ayar)),
                        PartitionedRateLimiter.Create<HttpContext, string>(
                            context => MasaBolumu(context, ayar)));


                options.OnRejected = ReddetAsync;
            });


            return services;
        }


        // ---------------------------------------------------------
        // IP BAŞINA: menü açma ve sipariş gönderme AYRI sayılır
        // ---------------------------------------------------------

        private static RateLimitPartition<string> IpBolumu(
            HttpContext context,
            HizLimitiAyarlari ayar)
        {
            if (!MenuSayfasiMi(context))
            {
                return RateLimitPartition.GetNoLimiter("");
            }


            string ip =
                IstemciIp(context);


            if (HttpMethods.IsPost(context.Request.Method))
            {
                return KayanPencere(
                    "siparis-ip:" + ip,
                    ayar.SiparisIpBasinaDakikada);
            }


            if (HttpMethods.IsGet(context.Request.Method) ||
                HttpMethods.IsHead(context.Request.Method))
            {
                return KayanPencere(
                    "menu-ip:" + ip,
                    ayar.MenuIpBasinaDakikada);
            }


            return RateLimitPartition.GetNoLimiter("");
        }


        // ---------------------------------------------------------
        // MASA TOKEN'I BAŞINA: yalnızca sipariş gönderme
        // ---------------------------------------------------------
        // Geçersiz/eksik token'lar tek bir ortak bölümde sayılır
        // (zaten sipariş veremezler); rastgele token üretmek IP
        // limitini aşmaya yetmez.

        private static RateLimitPartition<string> MasaBolumu(
            HttpContext context,
            HizLimitiAyarlari ayar)
        {
            if (!MenuSayfasiMi(context) ||
                !HttpMethods.IsPost(context.Request.Method))
            {
                return RateLimitPartition.GetNoLimiter("");
            }


            string masa =
                Guid.TryParse(
                    context.Request.Query["token"].ToString(),
                    out Guid token)
                    ? token.ToString("N")
                    : "gecersiz";


            return KayanPencere(
                "siparis-masa:" + masa,
                ayar.SiparisMasaBasinaDakikada);
        }


        private static RateLimitPartition<string> KayanPencere(
            string anahtar,
            int dakikadaIzin)
        {
            return RateLimitPartition.GetSlidingWindowLimiter(
                anahtar,
                _ => new SlidingWindowRateLimiterOptions
                {
                    PermitLimit = dakikadaIzin,
                    Window = TimeSpan.FromMinutes(1),
                    SegmentsPerWindow = 6,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        }


        // Yönlendirme (UseRouting) SONRASI çalıştığı için istek
        // hangi Razor sayfasına gittiği bilinir; adres yazımı
        // (/menu, /Menu/ vb.) fark etmez.
        private static bool MenuSayfasiMi(HttpContext context)
        {
            PageActionDescriptor? sayfa =
                context
                    .GetEndpoint()?
                    .Metadata
                    .GetMetadata<PageActionDescriptor>();


            return sayfa != null &&
                   string.Equals(
                       sayfa.ViewEnginePath,
                       MenuSayfasi,
                       StringComparison.OrdinalIgnoreCase);
        }


        // Yalnızca bağlantının uzak adresi; başlıklara bakılmaz.
        private static string IstemciIp(HttpContext context)
        {
            IPAddress? ip =
                context.Connection.RemoteIpAddress;


            if (ip == null)
            {
                return "bilinmiyor";
            }


            // Kestrel IPv4 istemcileri ::ffff:a.b.c.d olarak da
            // görebilir; aynı istemci tek bölümde sayılsın.
            if (ip.IsIPv4MappedToIPv6)
            {
                ip = ip.MapToIPv4();
            }


            return ip.ToString();
        }


        // ---------------------------------------------------------
        // 429 CEVABI
        // ---------------------------------------------------------
        // Sipariş (POST): sayfanın beklediği JSON
        //                 { basarili: false, mesaj }.
        // Menü (GET)    : düz metin.

        private static async ValueTask ReddetAsync(
            OnRejectedContext rejected,
            CancellationToken iptal)
        {
            HttpContext context =
                rejected.HttpContext;


            if (rejected.Lease.TryGetMetadata(
                    MetadataName.RetryAfter,
                    out TimeSpan bekle))
            {
                context.Response.Headers.RetryAfter =
                    ((int)Math.Ceiling(bekle.TotalSeconds))
                        .ToString(CultureInfo.InvariantCulture);
            }


            context.RequestServices
                .GetRequiredService<ILoggerFactory>()
                .CreateLogger(typeof(HizLimiti).FullName!)
                .LogWarning(
                    "Hız limiti aşıldı, istek 429 ile reddedildi. " +
                    "Yontem={Yontem} Yol={Yol}",
                    context.Request.Method,
                    context.Request.Path.Value);


            if (HttpMethods.IsPost(context.Request.Method))
            {
                await context.Response.WriteAsJsonAsync(
                    new
                    {
                        basarili = false,
                        mesaj = MusteriMesaji
                    },
                    iptal);

                return;
            }


            context.Response.ContentType =
                "text/plain; charset=utf-8";

            await context.Response.WriteAsync(
                MusteriMesaji,
                iptal);
        }
    }
}
