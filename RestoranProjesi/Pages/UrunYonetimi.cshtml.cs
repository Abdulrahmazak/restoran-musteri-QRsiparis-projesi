using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using RestoranProjesi.Yonetim;

namespace RestoranProjesi.Pages
{
    // Yalnızca yönetim ucundan (127.0.0.1:<AdminPort>) açılır.
    [YalnizcaYonetimUcNoktasi]
    public class UrunYonetimiModel : PageModel
    {
        private readonly IConfiguration _configuration;

        public UrunYonetimiModel(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public List<Urun> Urunler { get; set; } = new();

        public void OnGet()
        {
            string? connectionString =
                _configuration.GetConnectionString("RestoranProje");

            using SqlConnection baglanti =
                new SqlConnection(connectionString);

            baglanti.Open();

            string sorgu = @"
                SELECT
                    u.urun_id,
                    u.urun_adi,
                    u.fiyat,
                    u.aciklama,
                    u.stokta,
                    u.aktif,
                    u.stok_durumu,
                    u.resim,
                    k.kategori_adi
                FROM urunler u
                LEFT JOIN kategoriler k
                    ON u.kategori_id = k.kategori_id
                ORDER BY u.urun_id DESC";

            using SqlCommand komut =
                new SqlCommand(sorgu, baglanti);

            using SqlDataReader okuyucu =
                komut.ExecuteReader();

            while (okuyucu.Read())
            {
                Urunler.Add(new Urun
                {
                    UrunId = (int)okuyucu["urun_id"],
                    UrunAdi = okuyucu["urun_adi"].ToString() ?? "",
                    Fiyat = (decimal)okuyucu["fiyat"],
                    Aciklama = okuyucu["aciklama"].ToString() ?? "",
                    Stokta = (bool)okuyucu["stokta"],
                    Aktif = (bool)okuyucu["aktif"],
                    StokDurumu = (bool)okuyucu["stok_durumu"],
                    Resim = okuyucu["resim"].ToString() ?? "",
                    KategoriAdi = okuyucu["kategori_adi"].ToString() ?? ""
                });
            }
        }
    }

    public class Urun
    {
        public int UrunId { get; set; }

        public string UrunAdi { get; set; } = "";

        public decimal Fiyat { get; set; }

        public string Aciklama { get; set; } = "";

        public bool Stokta { get; set; }

        public bool Aktif { get; set; }

        public bool StokDurumu { get; set; }

        public string Resim { get; set; } = "";

        public string KategoriAdi { get; set; } = "";
    }
}