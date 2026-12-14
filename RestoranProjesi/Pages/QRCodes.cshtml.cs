using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using QRCoder;
using RestoranProjesi.Yonetim;

namespace RestoranQrMenu.Pages
{
    // Yalnızca yönetim ucundan (127.0.0.1:<AdminPort>) açılır.
    [YalnizcaYonetimUcNoktasi]
    public class QRCodesModel : PageModel
    {
        private readonly IConfiguration _configuration;

        public QRCodesModel(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public List<MasaQR> Masalar { get; set; } = new();

        // QR linklerinin başı, ör. http://192.168.1.110:5000
        // appsettings.json → "PublicBaseUrl"
        public string PublicBaseUrl { get; private set; } = "";

        // Doluysa QR kodları yerine bu mesaj gösterilir.
        public string? AyarHatasi { get; private set; }

        public void OnGet()
        {
            string? ayarDegeri =
                _configuration["PublicBaseUrl"];

            if (!GecerliTemelAdresMi(ayarDegeri, out string temelAdres))
            {
                AyarHatasi =
                    "QR kodları oluşturulamadı: appsettings.json içindeki " +
                    "\"PublicBaseUrl\" ayarı boş veya geçersiz. " +
                    "Müşterilerin telefondan açacağı adresi " +
                    "http:// veya https:// ile başlayarak yazın " +
                    "(ör. http://192.168.1.110:5000) ve uygulamayı " +
                    "yeniden başlatmadan sayfayı yenileyin.";

                return;
            }

            PublicBaseUrl = temelAdres;

            string connectionString =
                _configuration.GetConnectionString("RestoranProje");

            using SqlConnection baglanti =
                new SqlConnection(connectionString);

            baglanti.Open();

            string sorgu = @"
                SELECT
                    masa_id,
                    masa_no,
                    qr_token
                FROM masalar
                ORDER BY masa_id";

            using SqlCommand komut =
                new SqlCommand(sorgu, baglanti);

            using SqlDataReader okuyucu =
                komut.ExecuteReader();

            while (okuyucu.Read())
            {
                Masalar.Add(new MasaQR
                {
                    MasaId = (int)okuyucu["masa_id"],
                    MasaNo = okuyucu["masa_no"].ToString() ?? "",
                    QRToken = (Guid)okuyucu["qr_token"]
                });
            }
        }

        // Masanın QR kodundaki menü linki.
        public string MenuLinki(Guid token)
        {
            return $"{PublicBaseUrl}/Menu?token={token}";
        }

        // Yalnızca mutlak http/https adresi kabul edilir; sorgu (?)
        // veya parça (#) içeren adres reddedilir. Sondaki "/"
        // kaldırılır.
        private static bool GecerliTemelAdresMi(
            string? deger,
            out string temelAdres)
        {
            temelAdres = "";

            if (string.IsNullOrWhiteSpace(deger) ||
                !Uri.TryCreate(deger.Trim(), UriKind.Absolute, out Uri? adres) ||
                (adres.Scheme != Uri.UriSchemeHttp &&
                 adres.Scheme != Uri.UriSchemeHttps) ||
                !string.IsNullOrEmpty(adres.Query) ||
                !string.IsNullOrEmpty(adres.Fragment))
            {
                return false;
            }

            temelAdres =
                adres.GetLeftPart(UriPartial.Path).TrimEnd('/');

            return true;
        }
    }

    public class MasaQR
    {
        public int MasaId { get; set; }

        public string MasaNo { get; set; } = "";

        public Guid QRToken { get; set; }
    }
}