using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Data.SqlClient;
using RestoranProjesi.Models;
using RestoranProjesi.Siparis;
using System.Data;
using System.Text;

namespace RestoranProjesi.Pages
{
    [IgnoreAntiforgeryToken]
    public class MenuModel : PageModel
    {
        private readonly IConfiguration _configuration;

        private readonly SiparisLimitleri _limitler;

        // Loglara YALNIZCA kimlikler ve sayılar yazılır
        // (masa, oturum, sipariş id, satır sayısı, tutar).
        // Müşterinin yazdığı not veya herhangi bir serbest metin
        // ASLA loglanmaz.
        private readonly ILogger<MenuModel> _logger;

        public MenuModel(
            IConfiguration configuration,
            ILogger<MenuModel> logger)
        {
            _configuration = configuration;

            _logger = logger;

            // appsettings.json değişince bir sonraki istekte
            // yeni değerler okunur (yeniden başlatma gerekmez).
            _limitler = SiparisLimitleri.Oku(configuration);
        }

        public string MasaNo { get; set; } = "";

        public bool MasaBulundu { get; set; }

        // Sayfa yüklenirken masada açık oturum var mıydı?
        // (Yalnızca uyarı ve buton durumu için; sipariş anında
        // sunucu oturumu kilitleyerek yeniden kontrol eder.)
        public bool AktifOturumVar { get; set; }

        // Veritabanı hatası nedeniyle menü yüklenemediyse true.
        public bool MenuYuklenemedi { get; set; }

        public List<MenuUrun> Urunler { get; set; } = new();

        // Menu.cshtml'deki not alanının maxlength değeri;
        // sunucu limitiyle aynı kalsın diye buradan okunur.
        public int MaksimumSiparisNotuUzunlugu =>
            _limitler.MaksimumSiparisNotuUzunlugu;


        // =========================================================
        // İSTEK BOYUTU LİMİTİ (yalnızca sipariş gönderme)
        // =========================================================
        // Handler seçildikten sonra, gövde okunmadan (model
        // binding'den) ÖNCE çalışır. Limit aşılırsa sunucu
        // gövdeyi okumadan 413 döner.

        public override void OnPageHandlerSelected(
            PageHandlerSelectedContext context)
        {
            base.OnPageHandlerSelected(context);


            if (string.Equals(
                    context.HandlerMethod?.Name,
                    "SiparisGonder",
                    StringComparison.OrdinalIgnoreCase))
            {
                IHttpMaxRequestBodySizeFeature? boyutOzelligi =
                    HttpContext.Features
                        .Get<IHttpMaxRequestBodySizeFeature>();


                if (boyutOzelligi != null &&
                    !boyutOzelligi.IsReadOnly)
                {
                    boyutOzelligi.MaxRequestBodySize =
                        _limitler.MaksimumIstekBoyutuByte;
                }
            }
        }


        // =========================================================
        // GET - MENÜYÜ AÇ
        // =========================================================
        // Veritabanı kapalı/yavaşsa veya bağlantı cümlesi bozuksa
        // müşteri hata sayfası yerine kısa bir Türkçe mesaj görür
        // (HTTP 503). Hata ayrıntısı yalnızca loglanır; token veya
        // müşteri metni loglanmaz.

        public void OnGet(Guid token)
        {
            try
            {
                MenuyuYukle(token);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Menü yüklenemedi (veritabanına ulaşılamıyor " +
                    "veya sorgu başarısız). MasaBulundu={MasaBulundu}",
                    MasaBulundu);


                // Yarım yüklenmiş menü gösterilmesin.
                MenuYuklenemedi = true;

                MasaBulundu = false;

                MasaNo = "";

                Urunler.Clear();


                Response.StatusCode =
                    StatusCodes.Status503ServiceUnavailable;
            }
        }


        private void MenuyuYukle(Guid token)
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
            // 1b. MASADA AÇIK OTURUM VAR MI? (YALNIZCA BİLGİ)
            // =====================================================
            // Sayfa açılışında müşteriye "masa henüz açılmadı"
            // uyarısı göstermek içindir; kilit almaz. Asıl kontrol
            // sipariş gönderilirken transaction içinde, kilitli
            // olarak YENİDEN yapılır (AktifOturumuKilitleAsync).
            // Oturum burada AÇILMAZ.

            const string oturumSorgu = @"
                SELECT COUNT(*)
                FROM masa_oturumlari o
                INNER JOIN masalar m
                    ON m.masa_id = o.masa_id
                WHERE m.qr_token = @token
                AND m.aktif = 1
                AND o.durum = 'aktif'
                AND o.kapanis_tarihi IS NULL";


            using SqlCommand oturumKomut =
                new SqlCommand(oturumSorgu, baglanti);


            oturumKomut.Parameters.Add(
                "@token",
                SqlDbType.UniqueIdentifier
            ).Value = token;


            AktifOturumVar =
                Convert.ToInt32(oturumKomut.ExecuteScalar()) > 0;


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
        //   1. Sepet kontrolü ve limitler (veritabanına gitmeden);
        //      aynı ürünün satırları tek satırda birleştirilir.
        //   2. Bağlantı aç, TRANSACTION'I HEMEN BAŞLAT
        //   3. Masa ve aktif oturum transaction İÇİNDE okunur;
        //      oturum satırı UPDLOCK + HOLDLOCK ile kilitlenir.
        //      Masaüstü uygulaması hesabı kapatırken aynı satırı
        //      UPDATE ile kilitleyip 'onay_bekliyor' siparişleri
        //      kontrol ettiği için, sipariş ya kapanıştan ÖNCE
        //      eklenir (ve kapanışı engeller) ya da kapanıştan
        //      SONRA "oturum yok" cevabı alır. Kapalı oturuma
        //      sipariş düşmez.
        //   3b. Aynı istek kimliğiyle (aynı sipariş denemesi) daha
        //      önce kayıt açıldıysa yeni kayıt AÇILMAZ; ilk seferki
        //      başarı cevabı (aynı sipariş id ve tutar) döner.
        //   3c. Oturumda MaksimumBekleyenSiparis kadar 'onay_bekliyor'
        //      sipariş varsa yenisi eklenmez.
        //   4. Tüm ürünler TEK sorguyla doğrulanır.
        //   5. Sipariş başlığı (istek kimliğiyle) + detaylar
        //      eklenir, COMMIT.

        public async Task<IActionResult> OnPostSiparisGonderAsync(
            Guid token,
            [FromBody] SiparisGonderRequest request)
        {
            // Hata loglarında kullanılmak üzere dışarıda tutulur.
            int? masaId = null;

            int? oturumId = null;

            int? siparisId = null;


            try
            {
                // -------------------------------------------------
                // 1. SEPET KONTROLÜ VE LİMİTLER (VERİTABANI ÖNCESİ)
                // -------------------------------------------------

                string? dogrulamaHatasi =
                    SepetiDogrulaVeBirlestir(
                        request,
                        out List<SepetUrun> sepet,
                        out string? siparisNotu,
                        out Guid istekKimligi);


                if (dogrulamaHatasi != null)
                {
                    // Mesaj yalnızca limit değerlerini içerir,
                    // müşteri metnini içermez.
                    _logger.LogWarning(
                        "QR siparişi veritabanı öncesi doğrulamada " +
                        "reddedildi. Neden: {Neden}",
                        dogrulamaHatasi);

                    return Basarisiz(dogrulamaHatasi);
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
                    // Sunucu yapılandırma hatası; müşteriye detay
                    // verilmez.
                    _logger.LogError(
                        "QR siparişi gönderilemedi: 'RestoranProje' " +
                        "bağlantı cümlesi bulunamadı.");

                    return Basarisiz(GenelHataMesaji);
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

                    masaId =
                        await MasaIdGetirAsync(
                            baglanti,
                            transaction,
                            token);


                    if (masaId == null)
                    {
                        await GuvenliGeriAlAsync(transaction);

                        _logger.LogWarning(
                            "QR siparişi reddedildi: token ile eşleşen " +
                            "aktif masa yok.");

                        return Basarisiz(
                            "Masa bulunamadı veya masa aktif değil.");
                    }


                    // =============================================
                    // 5. AKTİF OTURUMU KİLİTLEYEREK BUL
                    // =============================================

                    oturumId =
                        await AktifOturumuKilitleAsync(
                            baglanti,
                            transaction,
                            masaId.Value);


                    if (oturumId == null)
                    {
                        await GuvenliGeriAlAsync(transaction);

                        _logger.LogWarning(
                            "QR siparişi reddedildi: masada aktif oturum " +
                            "yok. MasaId={MasaId}",
                            masaId);

                        return Basarisiz(
                            "Bu masa için açık bir oturum bulunamadı. " +
                            "Lütfen garsonunuza haber verin.");
                    }


                    // =============================================
                    // 5b. AYNI DENEME DAHA ÖNCE KAYDEDİLDİ Mİ?
                    // =============================================
                    // Oturum kilidi alındıktan SONRA bakılır: aynı
                    // masanın eşzamanlı istekleri kilitte sıraya
                    // girer, ikincisi birincinin COMMIT ettiği
                    // satırı burada görür. Fiyat/stok kontrolünden
                    // ÖNCE bakılır: ilk deneme kaydedildiyse, arada
                    // menü değişmiş olsa bile cevap aynı kalır.

                    OncekiSiparis? onceki =
                        await IstekKimligiIleSiparisBulAsync(
                            baglanti,
                            transaction,
                            istekKimligi);


                    if (onceki != null)
                    {
                        // Hiçbir şey yazılmadı; yalnızca kilit bırakılır.
                        await transaction.CommitAsync();

                        return OncekiSiparisCevabi(
                            onceki,
                            masaId.Value,
                            oturumId.Value);
                    }


                    // =============================================
                    // 5c. ONAY BEKLEYEN SİPARİŞ SINIRI
                    // =============================================
                    // Oturum kilidi altında sayılır: aynı masanın
                    // eşzamanlı istekleri sırayla geçtiği için sınır
                    // aşılamaz. Tekrar isteği (5b) bu sınırdan ÖNCE
                    // cevaplanır; zaten kaydedilmiş sipariş bu
                    // yüzden reddedilmez.

                    int bekleyenSiparis =
                        await BekleyenSiparisSayisiAsync(
                            baglanti,
                            transaction,
                            oturumId.Value);


                    if (bekleyenSiparis >=
                        _limitler.MaksimumBekleyenSiparis)
                    {
                        await GuvenliGeriAlAsync(transaction);

                        _logger.LogWarning(
                            "QR siparişi reddedildi: onay bekleyen " +
                            "sipariş sınırı. MasaId={MasaId} " +
                            "OturumId={OturumId} Bekleyen={Bekleyen} " +
                            "Sinir={Sinir}",
                            masaId,
                            oturumId,
                            bekleyenSiparis,
                            _limitler.MaksimumBekleyenSiparis);

                        return Basarisiz(BekleyenSiparisSiniriMesaji);
                    }


                    // =============================================
                    // 6. ÜRÜNLERİ TEK SORGUDA DOĞRULA
                    // =============================================

                    Dictionary<int, UrunKaydi> urunKayitlari =
                        await UrunleriGetirAsync(
                            baglanti,
                            transaction,
                            sepet
                                .Select(x => x.UrunId)
                                .ToList());


                    decimal toplamTutar = 0;

                    List<SiparisKontrolUrun> kontrolUrunleri =
                        new List<SiparisKontrolUrun>();


                    // Müşterinin gördüğü fiyat ile güncel fiyat farklıysa
                    // veya ürün artık sunulmuyorsa sipariş EKLENMEZ;
                    // müşteri bilgilendirilir. Ücret hiçbir zaman
                    // istemcinin gönderdiği fiyatla hesaplanmaz.
                    List<string> degisenUrunler =
                        new List<string>();


                    foreach (SepetUrun sepetUrun in sepet)
                    {
                        if (!urunKayitlari.TryGetValue(
                                sepetUrun.UrunId,
                                out UrunKaydi? urun))
                        {
                            degisenUrunler.Add(
                                "sepetinizdeki bir ürün (artık menüde yok)");

                            continue;
                        }


                        if (!urun.Aktif ||
                            !urun.Stokta)
                        {
                            degisenUrunler.Add(
                                $"{urun.UrunAdi} (şu an sunulmuyor)");

                            continue;
                        }


                        if (sepetUrun.Fiyat != urun.Fiyat)
                        {
                            degisenUrunler.Add(
                                $"{urun.UrunAdi} (fiyatı değişti)");

                            continue;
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


                    if (degisenUrunler.Count > 0)
                    {
                        throw new SiparisDogrulamaException(
                            "Menüde güncelleme oldu, siparişiniz " +
                            "gönderilmedi: " +
                            string.Join(", ", degisenUrunler) +
                            ". Lütfen sayfayı yenileyin ve ürünleri " +
                            "güncel fiyatlarıyla tekrar sepete ekleyin."
                        );
                    }


                    // Toplam, güncel veritabanı fiyatlarıyla hesaplanır;
                    // bu yüzden kontrol fiyatlar okunduktan sonra,
                    // ama hiçbir INSERT yapılmadan önce yapılır.
                    // siparisler.toplam_tutar = decimal(10,2).
                    if (toplamTutar > _limitler.MaksimumToplamTutar)
                    {
                        throw new SiparisDogrulamaException(
                            "Sipariş tutarı izin verilen sınırı aşıyor. " +
                            "Lütfen siparişinizi bölerek gönderin."
                        );
                    }


                    // =============================================
                    // 7. SİPARİŞİ OLUŞTUR
                    // =============================================

                    siparisId =
                        await SiparisBasligiEkleAsync(
                            baglanti,
                            transaction,
                            oturumId.Value,
                            toplamTutar,
                            siparisNotu,
                            istekKimligi);


                    // =============================================
                    // 8. SİPARİŞ DETAYLARINI TEK KOMUTLA EKLE
                    // =============================================

                    await SiparisDetaylariniEkleAsync(
                        baglanti,
                        transaction,
                        siparisId.Value,
                        kontrolUrunleri);


                    // =============================================
                    // 9. HER ŞEY BAŞARILI → COMMIT
                    // =============================================

                    await transaction.CommitAsync();


                    _logger.LogInformation(
                        "QR siparişi oluşturuldu (onay_bekliyor). " +
                        "MasaId={MasaId} OturumId={OturumId} " +
                        "SiparisId={SiparisId} SatirSayisi={SatirSayisi} " +
                        "ToplamTutar={ToplamTutar}",
                        masaId,
                        oturumId,
                        siparisId,
                        kontrolUrunleri.Count,
                        toplamTutar);


                    return Basarili(
                        siparisId.Value,
                        toplamTutar);
                }
                catch (SqlException ex) when (IstekKimligiCakismasi(ex))
                {
                    // ---------------------------------------------
                    // GÜVENLİK AĞI: UX_siparisler_istek_kimligi
                    // ---------------------------------------------
                    // 5b'deki kontrol oturum kilidi altında yapıldığı
                    // için normalde buraya gelinmez. Yine de aynı
                    // kimlik araya girip kaydedildiyse benzersiz
                    // indeks ikinci INSERT'i reddeder (2601/2627);
                    // bu deneme geri alınır ve kayıtlı sipariş
                    // 5b'deki gibi cevaplanır.
                    await GuvenliGeriAlAsync(transaction);


                    OncekiSiparis? onceki =
                        await IstekKimligiIleSiparisBulAsync(
                            baglanti,
                            null,
                            istekKimligi);


                    if (onceki == null)
                    {
                        // Çakışan satır bu arada görünmez olduysa
                        // (beklenmez) genel hata yoluna düşülür.
                        throw;
                    }


                    _logger.LogWarning(
                        "QR siparişi: istek kimliği benzersiz indekste " +
                        "çakıştı, yeni kayıt açılmadı. MasaId={MasaId} " +
                        "OturumId={OturumId} SiparisId={SiparisId}",
                        masaId,
                        oturumId,
                        onceki.SiparisId);


                    return OncekiSiparisCevabi(
                        onceki,
                        masaId ?? 0,
                        oturumId ?? 0);
                }
                catch
                {
                    await GuvenliGeriAlAsync(transaction);

                    throw;
                }
            }
            catch (SiparisDogrulamaException ex)
            {
                // Mesaj yalnızca veritabanındaki ürün adını ve
                // sabit metni içerir, müşteri metnini içermez.
                _logger.LogWarning(
                    "QR siparişi doğrulamada reddedildi. " +
                    "MasaId={MasaId} OturumId={OturumId} Neden={Neden}",
                    masaId,
                    oturumId,
                    ex.Message);

                // Müşteriye gösterilmesi amaçlanan mesaj; olduğu
                // gibi döner.
                return Basarisiz(ex.Message);
            }
            catch (SqlException ex)
            {
                if (MusteriMetniIcerebilir(ex))
                {
                    // Kesme (truncation) hatalarının mesajı kesilen
                    // değeri (ör. müşteri notunu) içerir; bu yüzden
                    // yalnızca hata numarası loglanır.
                    _logger.LogError(
                        "QR siparişi veritabanı hatası. " +
                        "MasaId={MasaId} OturumId={OturumId} " +
                        "SiparisId={SiparisId} SqlHataNo={SqlHataNo} " +
                        "(mesaj müşteri metni içerebileceği için " +
                        "loglanmadı)",
                        masaId,
                        oturumId,
                        siparisId,
                        ex.Number);
                }
                else
                {
                    _logger.LogError(
                        ex,
                        "QR siparişi veritabanı hatası. " +
                        "MasaId={MasaId} OturumId={OturumId} " +
                        "SiparisId={SiparisId} SqlHataNo={SqlHataNo}",
                        masaId,
                        oturumId,
                        siparisId,
                        ex.Number);
                }


                // 207 = "Invalid column name". Yeni web sürümü,
                // Database/web_istek_kimligi.sql çalıştırılmadan
                // başlatıldıysa TÜM QR siparişleri bu hatayı alır.
                if (ex.Number == 207)
                {
                    _logger.LogError(
                        "QR siparişi: veritabanında beklenen bir kolon " +
                        "yok (SQL 207). siparisler.istek_kimligi için " +
                        "Database/web_istek_kimligi.sql çalıştırıldı mı?");
                }

                // SQL metni, tablo/sütun adı veya hata detayı
                // müşteriye ASLA gönderilmez.
                return Basarisiz(GenelHataMesaji);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "QR siparişi beklenmeyen hata. " +
                    "MasaId={MasaId} OturumId={OturumId} " +
                    "SiparisId={SiparisId}",
                    masaId,
                    oturumId,
                    siparisId);

                return Basarisiz(GenelHataMesaji);
            }
        }


        // =========================================================
        // SEPET DOĞRULAMA VE BİRLEŞTİRME (VERİTABANI ÖNCESİ)
        // =========================================================
        // Hata varsa müşteriye gösterilecek Türkçe mesajı döner,
        // yoksa null. Başarılı olursa:
        //   sepet        : aynı UrunId satırları birleştirilmiş sepet
        //   siparisNotu  : kırpılmış sipariş notu (boşsa null)
        //   istekKimligi : sipariş denemesinin kimliği (boş olamaz)

        private string? SepetiDogrulaVeBirlestir(
            SiparisGonderRequest? request,
            out List<SepetUrun> sepet,
            out string? siparisNotu,
            out Guid istekKimligi)
        {
            sepet = new List<SepetUrun>();

            siparisNotu = null;

            istekKimligi = Guid.Empty;


            // Gövde okunamadıysa (bozuk JSON, sayı taşması vb.)
            // model binding request'i null bırakır.
            if (request == null)
            {
                return "Sipariş bilgileri okunamadı. " +
                       "Lütfen sayfayı yenileyip tekrar deneyin.";
            }


            // İstek kimliği zorunludur. Güncel sayfa her denemede
            // gönderir; yoksa bu sürümden önce açılmış (eski) bir
            // sayfadır veya bozuk bir istemcidir. Kimliksiz sipariş
            // tekrar korumasından geçemeyeceği için EKLENMEZ.
            // Guid.Empty de reddedilir: tüm istemciler için aynı
            // olacağından gerçek bir deneme kimliği değildir.
            if (string.IsNullOrWhiteSpace(request.IstekKimligi) ||
                !Guid.TryParse(request.IstekKimligi, out istekKimligi) ||
                istekKimligi == Guid.Empty)
            {
                istekKimligi = Guid.Empty;

                return EskiSayfaMesaji;
            }


            if (request.Sepet == null ||
                request.Sepet.Count == 0)
            {
                return "Sepet boş.";
            }


            if (request.Sepet.Count > _limitler.MaksimumSatirSayisi)
            {
                return $"Bir siparişte en fazla " +
                       $"{_limitler.MaksimumSatirSayisi} kalem ürün " +
                       $"olabilir. Lütfen siparişinizi bölerek gönderin.";
            }


            string adetHatasi =
                $"Bir üründen tek siparişte en fazla " +
                $"{_limitler.MaksimumAdet} adet sipariş verebilirsiniz.";

            string urunNotuHatasi =
                $"Ürün notu en fazla " +
                $"{_limitler.MaksimumUrunNotuUzunlugu} karakter olabilir.";


            // Ekleme sırasını koruyarak aynı ürünleri birleştir.
            Dictionary<int, SepetUrun> birlesik =
                new Dictionary<int, SepetUrun>();


            foreach (SepetUrun? satir in request.Sepet)
            {
                if (satir == null ||
                    satir.UrunId <= 0)
                {
                    return "Sepetinizde geçersiz bir ürün var. " +
                           "Lütfen sayfayı yenileyin.";
                }


                if (satir.Adet <= 0)
                {
                    return "Geçersiz ürün adedi.";
                }


                // Gösterilen fiyat zorunludur: güncel sayfalar her
                // satırda gönderir. Eksik/geçersizse eski veya
                // bozuk bir istemcidir; sipariş eklenmez.
                if (satir.Fiyat == null ||
                    satir.Fiyat <= 0)
                {
                    return EskiSayfaMesaji;
                }


                if (satir.Adet > _limitler.MaksimumAdet)
                {
                    return adetHatasi;
                }


                string urunNotu =
                    (satir.Notlar ?? "").Trim();


                if (urunNotu.Length > _limitler.MaksimumUrunNotuUzunlugu)
                {
                    return urunNotuHatasi;
                }


                if (!birlesik.TryGetValue(
                        satir.UrunId,
                        out SepetUrun? mevcut))
                {
                    birlesik[satir.UrunId] =
                        new SepetUrun
                        {
                            UrunId = satir.UrunId,
                            Adet = satir.Adet,
                            Fiyat = satir.Fiyat,
                            Notlar = urunNotu
                        };

                    continue;
                }


                // Aynı ürün farklı gösterilen fiyatlarla gelemez.
                if (mevcut.Fiyat != satir.Fiyat)
                {
                    return EskiSayfaMesaji;
                }


                // Aynı ürün ikinci kez geldi: adetleri topla,
                // farklı notları " / " ile birleştir.
                // (Her iki adet de MaksimumAdet'i aşmadığı için
                // toplam int sınırına yaklaşamaz.)
                mevcut.Adet += satir.Adet;


                if (urunNotu.Length > 0 &&
                    !mevcut.Notlar.Equals(urunNotu, StringComparison.Ordinal))
                {
                    mevcut.Notlar =
                        mevcut.Notlar.Length == 0
                            ? urunNotu
                            : mevcut.Notlar + " / " + urunNotu;
                }


                if (mevcut.Adet > _limitler.MaksimumAdet)
                {
                    return adetHatasi;
                }


                if (mevcut.Notlar.Length > _limitler.MaksimumUrunNotuUzunlugu)
                {
                    return urunNotuHatasi;
                }
            }


            string not =
                (request.Not ?? "").Trim();


            if (not.Length > _limitler.MaksimumSiparisNotuUzunlugu)
            {
                return $"Sipariş notu en fazla " +
                       $"{_limitler.MaksimumSiparisNotuUzunlugu} karakter " +
                       $"olabilir. Şu an {not.Length} karakter.";
            }


            sepet =
                birlesik.Values.ToList();

            siparisNotu =
                not.Length == 0
                    ? null
                    : not;


            return null;
        }


        // =========================================================
        // YARDIMCI: BAŞARISIZ CEVAP
        // =========================================================
        // Beklenmeyen her hatada (veritabanı kapalı, bağlantı
        // cümlesi bozuk, zaman aşımı, deadlock vb.) müşteriye
        // yalnızca bu mesaj gösterilir.

        // İstek, güncel sayfanın gönderdiği bilgileri (ör. gösterilen
        // fiyat) içermiyorsa veya kendi içinde tutarsızsa.
        private const string EskiSayfaMesaji =
            "Sipariş bilgileri eksik veya eski. Lütfen sayfayı " +
            "yenileyip ürünleri tekrar sepete ekleyin.";

        private const string GenelHataMesaji =
            "Siparişiniz gönderilemedi. Lütfen tekrar deneyin " +
            "veya garsonunuza haber verin.";

        // Aynı istek kimliği BAŞKA (ör. kapanıp yeniden açılmış) bir
        // masa oturumunda kayıtlıysa. Sayfa yenilenince sepet boşalır
        // ve sonraki denemeler yeni kimlikle gönderilir.
        private const string BaskaOturumdaKayitliMesaji =
            "Bu sipariş daha önce gönderilmiş. Yeni bir sipariş için " +
            "lütfen sayfayı yenileyin.";

        // Masada çok sayıda 'onay_bekliyor' sipariş varken.
        private const string BekleyenSiparisSiniriMesaji =
            "Masanızın garson onayı bekleyen siparişleri var. " +
            "Lütfen garsonun bu siparişleri onaylamasını bekleyip " +
            "sonra tekrar deneyin.";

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


        // İlk kayıtta ve aynı denemenin tekrarında AYNI cevap döner.
        private static JsonResult Basarili(
            int siparisId,
            decimal toplamTutar)
        {
            return new JsonResult(
                new
                {
                    basarili = true,
                    mesaj =
                        "Siparişiniz garsonun onayına gönderildi.",
                    siparisId = siparisId,
                    toplamTutar = toplamTutar
                }
            );
        }


        // =========================================================
        // YARDIMCI: DAHA ÖNCE KAYDEDİLMİŞ DENEMEYİ CEVAPLA
        // =========================================================
        // Aynı oturum  → ilk seferki başarı cevabı (aynı sipariş id
        //                ve tutar); yeni kayıt AÇILMAZ.
        // Başka oturum → kayıt açılamaz (benzersiz indeks), müşteriye
        //                BaskaOturumdaKayitliMesaji gösterilir.

        private JsonResult OncekiSiparisCevabi(
            OncekiSiparis onceki,
            int masaId,
            int oturumId)
        {
            if (onceki.OturumId != oturumId)
            {
                _logger.LogWarning(
                    "QR siparişi reddedildi: istek kimliği başka bir " +
                    "oturumdaki siparişe ait. MasaId={MasaId} " +
                    "OturumId={OturumId} KayitliOturumId={KayitliOturumId} " +
                    "KayitliSiparisId={KayitliSiparisId}",
                    masaId,
                    oturumId,
                    onceki.OturumId,
                    onceki.SiparisId);

                return Basarisiz(BaskaOturumdaKayitliMesaji);
            }


            _logger.LogInformation(
                "QR siparişi tekrar gönderildi; yeni kayıt açılmadı, " +
                "mevcut sipariş döndürüldü. MasaId={MasaId} " +
                "OturumId={OturumId} SiparisId={SiparisId} " +
                "ToplamTutar={ToplamTutar}",
                masaId,
                oturumId,
                onceki.SiparisId,
                onceki.ToplamTutar);


            return Basarili(
                onceki.SiparisId,
                onceki.ToplamTutar);
        }


        // =========================================================
        // YARDIMCI: İSTEK KİMLİĞİ → KAYITLI SİPARİŞ
        // =========================================================
        // UX_siparisler_istek_kimligi (filtreli, benzersiz) ile
        // aranır; en fazla bir satır döner. transaction null ise
        // (geri alma sonrası) transaction dışında çalışır.

        private static async Task<OncekiSiparis?> IstekKimligiIleSiparisBulAsync(
            SqlConnection baglanti,
            SqlTransaction? transaction,
            Guid istekKimligi)
        {
            const string sorgu = @"
                SELECT
                    siparis_id,
                    oturum_id,
                    toplam_tutar
                FROM siparisler
                WHERE istek_kimligi = @istekKimligi";


            await using SqlCommand komut =
                new SqlCommand(sorgu, baglanti, transaction);


            komut.Parameters.Add(
                "@istekKimligi",
                SqlDbType.UniqueIdentifier
            ).Value = istekKimligi;


            await using SqlDataReader okuyucu =
                await komut.ExecuteReaderAsync();


            if (!await okuyucu.ReadAsync())
            {
                return null;
            }


            return new OncekiSiparis(
                Convert.ToInt32(okuyucu["siparis_id"]),
                Convert.ToInt32(okuyucu["oturum_id"]),
                Convert.ToDecimal(okuyucu["toplam_tutar"]));
        }


        // =========================================================
        // YARDIMCI: OTURUMDA ONAY BEKLEYEN SİPARİŞ SAYISI
        // =========================================================
        // Desteklenen indeks: IX_siparisler_oturum_id
        // (Database/web_indeksler.sql); yoksa da doğru çalışır.

        private static async Task<int> BekleyenSiparisSayisiAsync(
            SqlConnection baglanti,
            SqlTransaction transaction,
            int oturumId)
        {
            const string sorgu = @"
                SELECT COUNT(*)
                FROM siparisler
                WHERE oturum_id = @oturumId
                AND durum = 'onay_bekliyor'";


            await using SqlCommand komut =
                new SqlCommand(sorgu, baglanti, transaction);


            komut.Parameters.Add(
                "@oturumId",
                SqlDbType.Int
            ).Value = oturumId;


            return Convert.ToInt32(
                await komut.ExecuteScalarAsync());
        }


        // =========================================================
        // YARDIMCI: İSTEK KİMLİĞİ BENZERSİZLİK İHLALİ Mİ?
        // =========================================================
        // 2601: benzersiz indeks, 2627: benzersiz kısıt.
        // Yalnızca UX_siparisler_istek_kimligi ihlali sayılır; başka
        // bir benzersizlik hatası normal hata yolundan geçer. Mesaj
        // yalnızca indeks adı ve GUID içerir, müşteri metni içermez.

        private static bool IstekKimligiCakismasi(SqlException ex)
        {
            foreach (SqlError hata in ex.Errors)
            {
                if ((hata.Number == 2601 || hata.Number == 2627) &&
                    hata.Message.Contains(
                        "UX_siparisler_istek_kimligi",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }


        // =========================================================
        // YARDIMCI: GÜVENLİ ROLLBACK
        // =========================================================
        // Bağlantı kopmuşsa veya SQL Server transaction'ı zaten
        // geri almışsa (ör. deadlock), Rollback de hata fırlatır.
        // Bu ikinci hata asıl hatayı gizlemesin diye yutulur.

        private async Task GuvenliGeriAlAsync(
            SqlTransaction transaction)
        {
            try
            {
                await transaction.RollbackAsync();
            }
            catch (Exception ex)
            {
                // Transaction zaten tamamlanmış veya bağlantı kopmuş.
                _logger.LogWarning(
                    ex,
                    "QR siparişi: transaction geri alınamadı " +
                    "(zaten tamamlanmış veya bağlantı kopmuş olabilir).");
            }
        }


        // =========================================================
        // YARDIMCI: HATA MESAJI MÜŞTERİ METNİ İÇEREBİLİR Mİ?
        // =========================================================
        // 2628 / 8152: "String or binary data would be truncated"
        // SQL Server 2019+ bu mesaja kesilen değeri de ekler.

        private static bool MusteriMetniIcerebilir(SqlException ex)
        {
            foreach (SqlError hata in ex.Errors)
            {
                if (hata.Number == 2628 ||
                    hata.Number == 8152)
                {
                    return true;
                }
            }

            return false;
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
            string? not,
            Guid istekKimligi)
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
                    onay_tarihi,
                    istek_kimligi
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
                    NULL,
                    @istekKimligi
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


            komut.Parameters.Add(
                "@istekKimligi",
                SqlDbType.UniqueIdentifier
            ).Value = istekKimligi;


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


        // Aynı istek kimliğiyle daha önce kaydedilmiş sipariş.
        private sealed record OncekiSiparis(
            int SiparisId,
            int OturumId,
            decimal ToplamTutar);
    }


    // =============================================================
    // SİPARİŞ İSTEK MODELİ
    // =============================================================

    public class SiparisGonderRequest
    {
        public List<SepetUrun> Sepet { get; set; } = new();

        public string Not { get; set; } = "";

        // Sipariş DENEMESİ başına istemcinin ürettiği rastgele GUID
        // (JSON'da metin: "istekKimligi"). Ağ hatasından sonra aynı
        // deneme aynı kimlikle tekrar gönderilir; sunucu ikinci kez
        // kayıt açmaz. Zorunludur: eksik veya geçersizse sipariş
        // EskiSayfaMesaji ile reddedilir.
        public string? IstekKimligi { get; set; }
    }


    // =============================================================
    // SEPET ÜRÜNÜ
    // =============================================================

    public class SepetUrun
    {
        public int UrunId { get; set; }

        public string UrunAdi { get; set; } = "";

        // Müşterinin menüde GÖRDÜĞÜ birim fiyat (JSON sayısı).
        // Yalnızca karşılaştırma içindir; ücret her zaman
        // veritabanındaki fiyatla hesaplanır. Eksikse (null)
        // sipariş reddedilir.
        public decimal? Fiyat { get; set; }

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