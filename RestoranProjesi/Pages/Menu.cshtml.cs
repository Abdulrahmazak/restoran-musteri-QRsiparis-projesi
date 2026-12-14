using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using RestoranProjesi.Models;
using System.Data;

namespace RestoranProjesi.Pages
{
    [IgnoreAntiforgeryToken]
    public class MenuModel : PageModel
    {
        private readonly IConfiguration _configuration;

        public MenuModel(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public string MasaNo { get; set; } = "";

        public bool MasaBulundu { get; set; }

        public List<MenuUrun> Urunler { get; set; } = new();


        // =========================================================
        // GET - MENÜYÜ AÇ
        // =========================================================

        public void OnGet(Guid token)
        {
            string? connectionString =
                _configuration.GetConnectionString("RestoranProje");

            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new Exception(
                    "RestoranProje bağlantı cümlesi bulunamadı."
                );
            }

            using SqlConnection baglanti =
                new SqlConnection(connectionString);

            baglanti.Open();


            // =====================================================
            // 1. QR TOKEN ÜZERİNDEN MASAYI BUL
            // =====================================================

            string masaSorgu = @"
                SELECT masa_no
                FROM masalar
                WHERE qr_token = @token
                AND aktif = 1";


            using SqlCommand masaKomut =
                new SqlCommand(masaSorgu, baglanti);


            masaKomut.Parameters.Add(
                "@token",
                SqlDbType.UniqueIdentifier
            ).Value = token;


            object? sonuc =
                masaKomut.ExecuteScalar();


            if (sonuc == null)
            {
                MasaBulundu = false;
                return;
            }


            MasaNo =
                sonuc.ToString() ?? "";


            MasaBulundu = true;


            // =====================================================
            // 2. AKTİF VE STOKTAKİ ÜRÜNLERİ GETİR
            // =====================================================

            string urunSorgu = @"
                SELECT
                    u.urun_id,
                    u.urun_adi,
                    u.fiyat,
                    u.aciklama,
                    k.kategori_adi,
                    u.resim,
                    u.stokta,
                    u.aktif
                FROM urunler u
                INNER JOIN kategoriler k
                    ON u.kategori_id = k.kategori_id
                WHERE u.aktif = 1
                AND u.stokta = 1
                ORDER BY
                    k.kategori_adi,
                    u.urun_adi";


            using SqlCommand urunKomut =
                new SqlCommand(urunSorgu, baglanti);


            using SqlDataReader okuyucu =
                urunKomut.ExecuteReader();


            while (okuyucu.Read())
            {
                string? resimAdi = null;

                if (okuyucu["resim"] != DBNull.Value)
                {
                    resimAdi =
                        okuyucu["resim"].ToString();
                }


                Urunler.Add(
                    new MenuUrun
                    {
                        UrunId =
                            Convert.ToInt32(
                                okuyucu["urun_id"]
                            ),

                        UrunAdi =
                            okuyucu["urun_adi"]
                                .ToString() ?? "",

                        Fiyat =
                            Convert.ToDecimal(
                                okuyucu["fiyat"]
                            ),

                        Aciklama =
                            okuyucu["aciklama"] == DBNull.Value
                                ? ""
                                : okuyucu["aciklama"]
                                    .ToString() ?? "",

                        KategoriAdi =
                            okuyucu["kategori_adi"]
                                .ToString() ?? "",

                        // =================================================
                        // RESİM YOLU
                        // Veritabanında sadece dosya adı tutuluyor:
                        // 974fce7d-....jpg
                        //
                        // Web tarafında:
                        // wwwroot/UrunResimleri/...
                        // =================================================

                        ResimUrl =
                            string.IsNullOrWhiteSpace(resimAdi)
                                ? null
                                : "/UrunResimleri/" + resimAdi,

                        Stok =
                            Convert.ToBoolean(
                                okuyucu["stokta"]
                            ),

                        Aktif =
                            Convert.ToBoolean(
                                okuyucu["aktif"]
                            )
                    }
                );
            }
        }


        // =========================================================
        // POST - SİPARİŞ GÖNDER
        // =========================================================

        public async Task<IActionResult> OnPostSiparisGonderAsync(
            Guid token,
            [FromBody] SiparisGonderRequest request)
        {
            try
            {
                // -------------------------------------------------
                // 1. SEPET KONTROLÜ
                // -------------------------------------------------

                if (request == null ||
                    request.Sepet == null ||
                    request.Sepet.Count == 0)
                {
                    return new JsonResult(
                        new
                        {
                            basarili = false,
                            mesaj = "Sepet boş."
                        }
                    );
                }


                // -------------------------------------------------
                // 2. CONNECTION STRING
                // -------------------------------------------------

                string? connectionString =
                    _configuration.GetConnectionString(
                        "RestoranProje"
                    );


                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    return new JsonResult(
                        new
                        {
                            basarili = false,
                            mesaj =
                                "Veritabanı bağlantı bilgisi bulunamadı."
                        }
                    );
                }


                using SqlConnection baglanti =
                    new SqlConnection(connectionString);


                await baglanti.OpenAsync();


                // -------------------------------------------------
                // 3. QR TOKEN'DAN MASA ID'Yİ BUL
                // -------------------------------------------------

                string masaSorgu = @"
                    SELECT masa_id
                    FROM masalar
                    WHERE qr_token = @token
                    AND aktif = 1";
                using SqlCommand masaKomut =
                    new SqlCommand(
                        masaSorgu,
                        baglanti
                    );
                masaKomut.Parameters.Add(
                    "@token",
                    SqlDbType.UniqueIdentifier
                ).Value = token;
                object? masaSonuc =
                    await masaKomut.ExecuteScalarAsync();
                if (masaSonuc == null)
                {
                    return new JsonResult(
                             new
                        {
                            basarili = false,
                            mesaj =
                                "Masa bulunamadı veya masa aktif değil."
                        }
                    );
                }


                int masaId =
                    Convert.ToInt32(masaSonuc);


                // -------------------------------------------------
                // 4. MASANIN AKTİF OTURUMUNU BUL
                // -------------------------------------------------

                string oturumSorgu = @"
                    SELECT TOP 1
                        oturum_id
                    FROM masa_oturumlari
                    WHERE masa_id = @masaId
                    AND durum = 'aktif'
                    AND kapanis_tarihi IS NULL
                    ORDER BY acilis_tarihi DESC";
                using SqlCommand oturumKomut =
                    new SqlCommand(
                        oturumSorgu,
                        baglanti);
                oturumKomut.Parameters.Add(
                    "@masaId",
                    SqlDbType.Int).Value = masaId;
                object? oturumSonuc =
                    await oturumKomut.ExecuteScalarAsync();
                if (oturumSonuc == null){
                    return new JsonResult(
                        new
                        {
                            basarili = false,
                            mesaj =
                                "Bu masa için aktif oturum bulunamadı."
                        }
                    );
                }


                int oturumId =
                    Convert.ToInt32(oturumSonuc);


                // -------------------------------------------------
                // 5. TRANSACTION BAŞLAT
                // -------------------------------------------------

                using SqlTransaction transaction =
                    (SqlTransaction)
                    await baglanti.BeginTransactionAsync();


                try
                {
                    decimal toplamTutar = 0;


                    // =================================================
                    // 6. ÜRÜNLERİ VERİTABANINDAN TEKRAR KONTROL ET
                    // =================================================

                    List<SiparisKontrolUrun> kontrolUrunleri =
                        new List<SiparisKontrolUrun>();


                    foreach (var sepetUrun in request.Sepet)
                    {
                        if (sepetUrun.Adet <= 0)
                        {
                            throw new Exception(
                                "Geçersiz ürün adedi."
                            );
                        }


                        string urunSorgu = @"
                            SELECT
                                urun_id,
                                urun_adi,
                                fiyat,
                                stokta,
                                aktif
                            FROM urunler
                            WHERE urun_id = @urunId";


                        using SqlCommand urunKomut =
                            new SqlCommand(
                                urunSorgu,
                                baglanti,
                                transaction
                            );


                        urunKomut.Parameters.Add(
                            "@urunId",
                            SqlDbType.Int
                        ).Value =
                            sepetUrun.UrunId;


                        using SqlDataReader reader =
                            await urunKomut.ExecuteReaderAsync();


                        if (!await reader.ReadAsync())
                        {
                            await reader.DisposeAsync();

                            throw new Exception(
                                "Ürün bulunamadı."
                            );
                        }


                        int urunId =
                            Convert.ToInt32(
                                reader["urun_id"]
                            );


                        string urunAdi =
                            reader["urun_adi"]
                                .ToString() ?? "";


                        decimal fiyat =
                            Convert.ToDecimal(
                                reader["fiyat"]
                            );


                        bool stokta =
                            Convert.ToBoolean(
                                reader["stokta"]
                            );


                        bool aktif =
                            Convert.ToBoolean(
                                reader["aktif"]
                            );


                        await reader.DisposeAsync();


                        if (!aktif)
                        {
                            throw new Exception(
                                $"{urunAdi} ürünü artık aktif değil."
                            );
                        }
                        if (!stokta)
                        {
                            throw new Exception(
                                $"{urunAdi} ürünü şu anda stokta yok."
                            );
                        }


                        decimal araToplam =
                            fiyat * sepetUrun.Adet;


                        toplamTutar += araToplam;


                        kontrolUrunleri.Add(
                            new SiparisKontrolUrun
                            {
                                UrunId = urunId,
                                UrunAdi = urunAdi,
                                Fiyat = fiyat,
                                Adet = sepetUrun.Adet,
                                Notlar = sepetUrun.Notlar
                            }
                        );
                    }


                    // =================================================
                    // 7. SİPARİŞİ OLUŞTUR
                    // =================================================

                    string siparisSorgu = @"
                        INSERT INTO siparisler
                        (
                            oturum_id,
                            personel_id,
                            kaynak,
                            siparis_tarihi,
                            durum,
                            toplam_tutar,
                            notlar,
                            onay_tarihi
                        )
                        OUTPUT INSERTED.siparis_id
                        VALUES
                        (
                            @oturumId,
                            NULL,
                            @kaynak,
                            GETDATE(),
                            @durum,
                            @toplamTutar,
                            @notlar,
                            NULL
                        )";


                    using SqlCommand siparisKomut =
                        new SqlCommand(
                            siparisSorgu,
                            baglanti,
                            transaction
                        );


                    siparisKomut.Parameters.Add(
                        "@oturumId",
                        SqlDbType.Int
                    ).Value = oturumId;


                    siparisKomut.Parameters.Add(
                        "@kaynak",
                        SqlDbType.NVarChar
                    ).Value = "qr";


                    siparisKomut.Parameters.Add(
                        "@durum",
                        SqlDbType.NVarChar
                    ).Value = "onay_bekliyor";


                    SqlParameter toplamParametre =
                        siparisKomut.Parameters.Add(
                            "@toplamTutar",
                            SqlDbType.Decimal
                        );


                    toplamParametre.Precision = 18;
                    toplamParametre.Scale = 2;
                    toplamParametre.Value = toplamTutar;


                    siparisKomut.Parameters.Add(
                        "@notlar",
                        SqlDbType.NVarChar
                    ).Value =
                        string.IsNullOrWhiteSpace(request.Not)
                            ? DBNull.Value
                            : request.Not;


                    object? siparisSonuc =
                        await siparisKomut.ExecuteScalarAsync();


                    if (siparisSonuc == null)
                    {
                        throw new Exception(
                            "Sipariş oluşturulamadı."
                        );
                    }


                    int siparisId =
                        Convert.ToInt32(
                            siparisSonuc
                        );


                    // =================================================
                    // 8. SİPARİŞ DETAYLARINI EKLE
                    // =================================================

                    foreach (
                        SiparisKontrolUrun urun
                        in kontrolUrunleri
                    )
                    {
                        string detaySorgu = @"
                            INSERT INTO siparis_detay
                            (
                                siparis_id,
                                urun_id,
                                adet,
                                birim_fiyat,
                                notlar,
                                mutfak_durumu
                            )
                            VALUES
                            (
                                @siparisId,
                                @urunId,
                                @adet,
                                @birimFiyat,
                                @notlar,
                                @mutfakDurumu
                            )";


                        using SqlCommand detayKomut =
                            new SqlCommand(
                                detaySorgu,
                                baglanti,
                                transaction
                            );


                        detayKomut.Parameters.Add(
                            "@siparisId",
                            SqlDbType.Int
                        ).Value =
                            siparisId;


                        detayKomut.Parameters.Add(
                            "@urunId",
                            SqlDbType.Int
                        ).Value =
                            urun.UrunId;


                        detayKomut.Parameters.Add(
                            "@adet",
                            SqlDbType.Int
                        ).Value =
                            urun.Adet;


                        SqlParameter fiyatParametre =
                            detayKomut.Parameters.Add(
                                "@birimFiyat",
                                SqlDbType.Decimal
                            );


                        fiyatParametre.Precision = 18;
                        fiyatParametre.Scale = 2;
                        fiyatParametre.Value =
                            urun.Fiyat;


                        detayKomut.Parameters.Add(
                            "@notlar",
                            SqlDbType.NVarChar
                        ).Value =
                            string.IsNullOrWhiteSpace(
                                urun.Notlar
                            )
                                ? DBNull.Value
                                : urun.Notlar;


                        detayKomut.Parameters.Add(
                            "@mutfakDurumu",
                            SqlDbType.NVarChar
                        ).Value =
                            "bekliyor";


                        await detayKomut.ExecuteNonQueryAsync();
                    }


                    // =================================================
                    // 9. HER ŞEY BAŞARILI → COMMIT
                    // =================================================

                    await transaction.CommitAsync();


                    return new JsonResult(
                        new
                        {
                            basarili = true,
                            mesaj =
                                "Siparişiniz garsonun onayına gönderildi.",
                            siparisId = siparisId
                        }
                    );
                }
                catch
                {
                    await transaction.RollbackAsync();

                    throw;
                }
            }
            catch (SqlException ex)
            {
                return new JsonResult(
                    new
                    {
                        basarili = false,
                        mesaj =
                            "Veritabanı hatası: " +
                            ex.Message
                    }
                );
            }
            catch (Exception ex)
            {
                return new JsonResult(
                    new
                    {
                        basarili = false,
                        mesaj =
                            ex.Message
                    }
                );
            }
        }
    }


    // =============================================================
    // SİPARİŞ İSTEK MODELİ
    // =============================================================

    public class SiparisGonderRequest
    {
        public List<SepetUrun> Sepet { get; set; } = new();

        public string Not { get; set; } = "";
    }


    // =============================================================
    // SEPET ÜRÜNÜ
    // =============================================================

    public class SepetUrun
    {
        public int UrunId { get; set; }

        public string UrunAdi { get; set; } = "";

        public decimal Fiyat { get; set; }

        public int Adet { get; set; }

        public string Notlar { get; set; } = "";
    }


    // =============================================================
    // VERİTABANI KONTROLÜNDEN GEÇMİŞ ÜRÜN
    // =============================================================

    public class SiparisKontrolUrun
    {
        public int UrunId { get; set; }

        public string UrunAdi { get; set; } = "";

        public decimal Fiyat { get; set; }

        public int Adet { get; set; }

        public string Notlar { get; set; } = "";
    }
}