using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using QRCoder;

namespace RestoranQrMenu.Pages
{
    public class QRCodesModel : PageModel
    {
        private readonly IConfiguration _configuration;

        public QRCodesModel(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public List<MasaQR> Masalar { get; set; } = new();

        public void OnGet()
        {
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
    }

    public class MasaQR
    {
        public int MasaId { get; set; }

        public string MasaNo { get; set; } = "";

        public Guid QRToken { get; set; }
    }
}