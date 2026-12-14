using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using RestoranProjesi.Models;
using System.Data;
using System.Text;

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
        // Akış:
        //   1. Sepet kontrolü (veritabanına gitmeden)
        //   2. Bağlantı aç, TRANSACTION'I HEMEN BAŞLAT
        //   3. Masa ve aktif oturum transaction İÇİNDE okunur;
        //      oturum satırı UPDLOCK + HOLDLOCK ile kilitlenir.
        //      Masaüstü uygulaması hesabı kapatırken aynı satırı
        //      UPDATE ile kilitleyip 'onay_bekliyor' siparişleri
        //      kontrol ettiği için, sipariş ya kapanıştan ÖNCE
        //      eklenir (ve kapanışı engeller) ya da kapanıştan
        //      SONRA "oturum yok" cevabı alır. Kapalı oturuma
        //      sipariş düşmez.
        //   4. Tüm ürünler TEK sorguyla doğrulanır.
        //   5. Sipariş başlığı + detaylar eklenir, COMMIT.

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
                    return Basarisiz("Sepet boş.");
                }

                foreach (SepetUrun sepetUrun in request.Sepet)
                {
                    if (sepetUrun == null ||
                        sepetUrun.Adet <= 0)
                    {
                        return Basarisiz("Geçersiz ürün adedi.");
                    }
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
                    return Basarisiz(
                        "Veritabanı bağlantı bilgisi bulunamadı.");
                }


                await using SqlConnection baglanti =
                    new SqlConnection(connectionString);


                await baglanti.OpenAsync();


                // -------------------------------------------------
                // 3. TRANSACTION - OTURUM KONTROLÜNDEN ÖNCE BAŞLAR
                // -------------------------------------------------

                await using SqlTransaction transaction =
                    (SqlTransaction)
                    await baglanti.BeginTransactionAsync();


                try
                {
                    // =============================================
                    // 4. QR TOKEN'DAN MASA ID'Yİ BUL
                    // =============================================

                    int? masaId =
                        await MasaIdGetirAsync(
                            baglanti,
                            transaction,
                            token);


                    if (masaId == null)
                    {
                        await GuvenliGeriAlAsync(transaction);

                        return Basarisiz(
                            "Masa bulunamadı veya masa aktif değil.");
                    }


                    // =============================================
                    // 5. AKTİF OTURUMU KİLİTLEYEREK BUL
                    // =============================================

                    int? oturumId =
                        await AktifOturumuKilitleAsync(
                            baglanti,
                            transaction,
                            masaId.Value);


                    if (oturumId == null)
                    {
                        await GuvenliGeriAlAsync(transaction);

                        return Basarisiz(
                            "Bu masa için açık bir oturum bulunamadı. " +
                            "Lütfen garsonunuza haber verin.");
                    }


                    // =============================================
                    // 6. ÜRÜNLERİ TEK SORGUDA DOĞRULA
                    // =============================================

                    Dictionary<int, UrunKaydi> urunKayitlari =
                        await UrunleriGetirAsync(
                            baglanti,
                            transaction,
                            request.Sepet
                                .Select(x => x.UrunId)
                                .Distinct()
                                .ToList());


                    decimal toplamTutar = 0;

                    List<SiparisKontrolUrun> kontrolUrunleri =
                        new List<SiparisKontrolUrun>();


                    foreach (SepetUrun sepetUrun in request.Sepet)
                    {
                        if (!urunKayitlari.TryGetValue(
                                sepetUrun.UrunId,
                                out UrunKaydi? urun))
                        {
                            throw new Exception(
                                "Ürün bulunamadı."
                            );
                        }


                        if (!urun.Aktif)
                        {
                            throw new Exception(
                                $"{urun.UrunAdi} ürünü artık aktif değil."
                            );
                        }


                        if (!urun.Stokta)
                        {
                            throw new Exception(
                                $"{urun.UrunAdi} ürünü şu anda stokta yok."
                            );
                        }


                        toplamTutar +=
                            urun.Fiyat * sepetUrun.Adet;


                        kontrolUrunleri.Add(
                            new SiparisKontrolUrun
                            {
                                UrunId = urun.UrunId,
                                UrunAdi = urun.UrunAdi,
                                Fiyat = urun.Fiyat,
                                Adet = sepetUrun.Adet,
                                Notlar = sepetUrun.Notlar
                            }
                        );
                    }


                    // =============================================
                    // 7. SİPARİŞİ OLUŞTUR
                    // =============================================

                    int siparisId =
                        await SiparisBasligiEkleAsync(
                            baglanti,
                            transaction,
                            oturumId.Value,
                            toplamTutar,
                            request.Not);


                    // =============================================
                    // 8. SİPARİŞ DETAYLARINI TEK KOMUTLA EKLE
                    // =============================================

                    await SiparisDetaylariniEkleAsync(
                        baglanti,
                        transaction,
                        siparisId,
                        kontrolUrunleri);


                    // =============================================
                    // 9. HER ŞEY BAŞARILI → COMMIT
                    // =============================================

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
                    await GuvenliGeriAlAsync(transaction);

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


        // =========================================================
        // YARDIMCI: BAŞARISIZ CEVAP
        // =========================================================

        private static JsonResult Basarisiz(string mesaj)
        {
            return new JsonResult(
                new
                {
                    basarili = false,
                    mesaj = mesaj
                }
            );
        }


        // =========================================================
        // YARDIMCI: GÜVENLİ ROLLBACK
        // =========================================================
        // Bağlantı kopmuşsa veya SQL Server transaction'ı zaten
        // geri almışsa (ör. deadlock), Rollback de hata fırlatır.
        // Bu ikinci hata asıl hatayı gizlemesin diye yutulur.

        private static async Task GuvenliGeriAlAsync(
            SqlTransaction transaction)
        {
            try
            {
                await transaction.RollbackAsync();
            }
            catch (Exception)
            {
                // Transaction zaten tamamlanmış veya bağlantı kopmuş.
            }
        }


        // =========================================================
        // YARDIMCI: QR TOKEN → MASA ID
        // =========================================================

        private static async Task<int?> MasaIdGetirAsync(
            SqlConnection baglanti,
            SqlTransaction transaction,
            Guid token)
        {
            const string sorgu = @"
                SELECT masa_id
                FROM masalar
                WHERE qr_token = @token
                AND aktif = 1";


            await using SqlCommand komut =
                new SqlCommand(sorgu, baglanti, transaction);


            komut.Parameters.Add(
                "@token",
                SqlDbType.UniqueIdentifier
            ).Value = token;


            object? sonuc =
                await komut.ExecuteScalarAsync();


            return sonuc == null || sonuc == DBNull.Value
                ? null
                : Convert.ToInt32(sonuc);
        }


        // =========================================================
        // YARDIMCI: AKTİF OTURUMU KİLİTLE
        // =========================================================
        // UPDLOCK  : Okunan oturum satırını transaction bitene kadar
        //            başka bir güncellemeye (hesap kapatma) kapatır.
        // HOLDLOCK : Kilidi okuma bitince bırakmaz, COMMIT/ROLLBACK
        //            anına kadar tutar.
        // Bir masada en fazla bir aktif oturum olabilir
        // (UX_masa_oturumlari_masa_aktif), bu yüzden TOP/ORDER BY
        // gerekmez.

        private static async Task<int?> AktifOturumuKilitleAsync(
            SqlConnection baglanti,
            SqlTransaction transaction,
            int masaId)
        {
            const string sorgu = @"
                SELECT oturum_id
                FROM masa_oturumlari WITH (UPDLOCK, HOLDLOCK)
                WHERE masa_id = @masaId
                AND durum = 'aktif'
                AND kapanis_tarihi IS NULL";


            await using SqlCommand komut =
                new SqlCommand(sorgu, baglanti, transaction);


            komut.Parameters.Add(
                "@masaId",
                SqlDbType.Int
            ).Value = masaId;


            object? sonuc =
                await komut.ExecuteScalarAsync();


            return sonuc == null || sonuc == DBNull.Value
                ? null
                : Convert.ToInt32(sonuc);
        }


        // =========================================================
        // YARDIMCI: ÜRÜNLERİ TEK SORGUDA GETİR
        // =========================================================
        // IN listesindeki parametre ADLARI kodda üretilir
        // (@urunId0, @urunId1, ...); değerler her zaman
        // parametre olarak gönderilir.

        private static async Task<Dictionary<int, UrunKaydi>> UrunleriGetirAsync(
            SqlConnection baglanti,
            SqlTransaction transaction,
            List<int> urunIdleri)
        {
            Dictionary<int, UrunKaydi> sonuc =
                new Dictionary<int, UrunKaydi>();


            if (urunIdleri.Count == 0)
            {
                return sonuc;
            }


            List<string> parametreAdlari =
                urunIdleri
                    .Select((_, i) => "@urunId" + i)
                    .ToList();


            string sorgu = $@"
                SELECT
                    urun_id,
                    urun_adi,
                    fiyat,
                    stokta,
                    aktif
                FROM urunler
                WHERE urun_id IN ({string.Join(", ", parametreAdlari)})";


            await using SqlCommand komut =
                new SqlCommand(sorgu, baglanti, transaction);


            for (int i = 0; i < urunIdleri.Count; i++)
            {
                komut.Parameters.Add(
                    parametreAdlari[i],
                    SqlDbType.Int
                ).Value = urunIdleri[i];
            }


            await using SqlDataReader okuyucu =
                await komut.ExecuteReaderAsync();


            while (await okuyucu.ReadAsync())
            {
                UrunKaydi urun =
                    new UrunKaydi(
                        Convert.ToInt32(okuyucu["urun_id"]),
                        okuyucu["urun_adi"].ToString() ?? "",
                        Convert.ToDecimal(okuyucu["fiyat"]),
                        Convert.ToBoolean(okuyucu["stokta"]),
                        Convert.ToBoolean(okuyucu["aktif"]));


                sonuc[urun.UrunId] = urun;
            }


            return sonuc;
        }


        // =========================================================
        // YARDIMCI: SİPARİŞ BAŞLIĞI EKLE
        // =========================================================

        private static async Task<int> SiparisBasligiEkleAsync(
            SqlConnection baglanti,
            SqlTransaction transaction,
            int oturumId,
            decimal toplamTutar,
            string? not)
        {
            const string sorgu = @"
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


            await using SqlCommand komut =
                new SqlCommand(sorgu, baglanti, transaction);


            komut.Parameters.Add(
                "@oturumId",
                SqlDbType.Int
            ).Value = oturumId;


            komut.Parameters.Add(
                "@kaynak",
                SqlDbType.NVarChar
            ).Value = "qr";


            komut.Parameters.Add(
                "@durum",
                SqlDbType.NVarChar
            ).Value = "onay_bekliyor";


            SqlParameter toplamParametre =
                komut.Parameters.Add(
                    "@toplamTutar",
                    SqlDbType.Decimal);

            // siparisler.toplam_tutar = decimal(10,2)
            toplamParametre.Precision = 10;
            toplamParametre.Scale = 2;
            toplamParametre.Value = toplamTutar;


            komut.Parameters.Add(
                "@notlar",
                SqlDbType.NVarChar
            ).Value =
                string.IsNullOrWhiteSpace(not)
                    ? DBNull.Value
                    : not;


            object? sonuc =
                await komut.ExecuteScalarAsync();


            if (sonuc == null || sonuc == DBNull.Value)
            {
                throw new Exception(
                    "Sipariş oluşturulamadı."
                );
            }


            return Convert.ToInt32(sonuc);
        }


        // =========================================================
        // YARDIMCI: SİPARİŞ DETAYLARINI TEK KOMUTLA EKLE
        // =========================================================
        // Satır başına ayrı INSERT yerine tek bir çok satırlı
        // INSERT ... VALUES (...), (...) kullanılır; transaction
        // süresi kısalır. Parametre adları kodda üretilir.

        private static async Task SiparisDetaylariniEkleAsync(
            SqlConnection baglanti,
            SqlTransaction transaction,
            int siparisId,
            List<SiparisKontrolUrun> urunler)
        {
            StringBuilder sorgu =
                new StringBuilder(@"
                INSERT INTO siparis_detay
                (
                    siparis_id,
                    urun_id,
                    adet,
                    birim_fiyat,
                    notlar,
                    mutfak_durumu
                )
                VALUES");


            await using SqlCommand komut =
                new SqlCommand
                {
                    Connection = baglanti,
                    Transaction = transaction
                };


            komut.Parameters.Add(
                "@siparisId",
                SqlDbType.Int
            ).Value = siparisId;


            komut.Parameters.Add(
                "@mutfakDurumu",
                SqlDbType.NVarChar
            ).Value = "bekliyor";


            for (int i = 0; i < urunler.Count; i++)
            {
                SiparisKontrolUrun urun = urunler[i];


                if (i > 0)
                {
                    sorgu.Append(',');
                }


                sorgu.Append(
                    $@"
                (@siparisId, @urunId{i}, @adet{i}, @birimFiyat{i}, @notlar{i}, @mutfakDurumu)");


                komut.Parameters.Add(
                    "@urunId" + i,
                    SqlDbType.Int
                ).Value = urun.UrunId;


                komut.Parameters.Add(
                    "@adet" + i,
                    SqlDbType.Int
                ).Value = urun.Adet;


                SqlParameter fiyatParametre =
                    komut.Parameters.Add(
                        "@birimFiyat" + i,
                        SqlDbType.Decimal);

                // siparis_detay.birim_fiyat = decimal(10,2)
                fiyatParametre.Precision = 10;
                fiyatParametre.Scale = 2;
                fiyatParametre.Value = urun.Fiyat;


                komut.Parameters.Add(
                    "@notlar" + i,
                    SqlDbType.NVarChar
                ).Value =
                    string.IsNullOrWhiteSpace(urun.Notlar)
                        ? DBNull.Value
                        : urun.Notlar;
            }


            komut.CommandText =
                sorgu.ToString();


            await komut.ExecuteNonQueryAsync();
        }


        // =========================================================
        // VERİTABANINDAN OKUNAN ÜRÜN
        // =========================================================

        private sealed record UrunKaydi(
            int UrunId,
            string UrunAdi,
            decimal Fiyat,
            bool Stokta,
            bool Aktif);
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