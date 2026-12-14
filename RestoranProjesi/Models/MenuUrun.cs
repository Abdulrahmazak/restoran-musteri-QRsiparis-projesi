namespace RestoranProjesi.Models
{
    public class MenuUrun
    {
        public int UrunId { get; set; }

        public string UrunAdi { get; set; } = "";

        public decimal Fiyat { get; set; }

        public string Aciklama { get; set; } = "";

        public string KategoriAdi { get; set; } = "";

        public string? ResimUrl { get; set; }

        public bool Stok { get; set; }

        public bool Aktif { get; set; }
    }
}