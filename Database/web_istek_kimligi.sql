/* =====================================================================
   WEB - Item 10: Aynı siparişin iki kez kaydedilmesini önleme
   (istek kimliği / idempotency)
   =====================================================================
   NE YAPAR:
     1) siparisler tablosuna NULL olabilen bir kolon ekler:
            istek_kimligi  UNIQUEIDENTIFIER  NULL
        QR menü sayfası her sipariş denemesi için rastgele bir GUID
        üretir ve siparişle birlikte gönderir. Ağ hatasından sonra
        aynı deneme tekrar gönderilirse sunucu ikinci kez kayıt
        açmaz, ilk siparişin cevabını döner.
     2) Bu kolona FİLTRELİ BENZERSİZ indeks ekler:
            UX_siparisler_istek_kimligi
            ON siparisler (istek_kimligi) INCLUDE (oturum_id, toplam_tutar)
            WHERE istek_kimligi IS NOT NULL
        NULL değerler indekse girmez; bu yüzden masaüstü uygulamasının
        istek_kimligi OLMADAN eklediği siparişler (NULL) birbirine
        engel olmaz.

   NE YAPMAZ:
     - Hiçbir satırı silmez veya değiştirmez. Var olan siparişlerin
       istek_kimligi değeri NULL kalır.
     - Kolon NOT NULL yapılmaz, varsayılan değer verilmez:
       masaüstü uygulaması (RestoranGarsonApp) siparişi bu kolonu
       yazmadan ekler ve böyle çalışmaya devam eder.

   SIRA (ÖNEMLİ):
     1) RestoranProje veritabanının YEDEĞİ.
     2) Bu betik.
     3) Ancak bundan sonra yeni web uygulaması (fix/veritabani-ve-sinir).
     Betik çalışmadan yeni web sürümü başlatılırsa QR siparişlerinin
     TAMAMI "Siparişiniz gönderilemedi..." mesajıyla reddedilir
     (SQL 207 "Invalid column name 'istek_kimligi'"); hiçbir şey
     kaydedilmez, menü açılmaya devam eder. Sunucu logunda bu betiğin
     adı geçen bir hata satırı görünür. Masaüstü uygulaması her iki
     durumda da etkilenmez.

   FİLTRELİ İNDEKS VE OTURUM AYARLARI:
     Filtreli indeksi olan bir tabloya INSERT/UPDATE yapan her
     bağlantıda QUOTED_IDENTIFIER, ANSI_NULLS vb. AÇIK olmalıdır;
     yoksa SQL Server o INSERT'i hata 1934 ile reddeder.
     Microsoft.Data.SqlClient (web ve masaüstü uygulaması) bu ayarları
     zaten doğru gönderir; masa_oturumlari üzerindeki
     UX_masa_oturumlari_masa_aktif de filtreli bir indekstir ve
     masaüstü uygulaması onunla çalışıyor. Ancak siparisler tablosuna
     yazan ve QUOTED_IDENTIFIER/ANSI_NULLS KAPALI oluşturulmuş bir
     tetikleyici (trigger) veya saklı yordam varsa, indeks eklendikten
     sonra o yazma işlemi bozulurdu. Betik bu yüzden önce bunu kontrol
     eder; böyle bir nesne bulursa listeler ve HİÇBİR ŞEY
     DEĞİŞTİRMEDEN durur.

   Tekrar çalıştırılırsa var olan kolon/indeksi atlar.
   Tamamı tek transaction'dır: bir adım hata verirse hiçbiri kalmaz.
   ===================================================================== */

USE RestoranProje;
GO

SET XACT_ABORT ON;
SET NOCOUNT ON;
-- Filtreli indeks oluşturmak için gerekli oturum ayarları:
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
GO

BEGIN TRY
    BEGIN TRANSACTION;

    -- -----------------------------------------------------------------
    -- 1) KONTROL: siparisler'e yazan, ayarları KAPALI nesne var mı?
    -- -----------------------------------------------------------------
    -- (Yalnızca okur.) Tablonun tetikleyicileri ve tanımında
    -- 'siparisler' geçen saklı yordam/fonksiyonlar.

    IF EXISTS
    (
        SELECT 1
        FROM sys.sql_modules m
        INNER JOIN sys.objects o
            ON o.object_id = m.object_id
        WHERE (m.uses_quoted_identifier = 0 OR m.uses_ansi_nulls = 0)
          AND
          (
              o.parent_object_id = OBJECT_ID(N'dbo.siparisler')
              OR m.definition LIKE N'%siparisler%'
          )
    )
    BEGIN
        SELECT
            o.name        AS nesne,
            o.type_desc   AS tur,
            m.uses_quoted_identifier,
            m.uses_ansi_nulls
        FROM sys.sql_modules m
        INNER JOIN sys.objects o
            ON o.object_id = m.object_id
        WHERE (m.uses_quoted_identifier = 0 OR m.uses_ansi_nulls = 0)
          AND
          (
              o.parent_object_id = OBJECT_ID(N'dbo.siparisler')
              OR m.definition LIKE N'%siparisler%'
          );

        ;THROW 50020,
            N'siparisler tablosunu kullanan ve QUOTED_IDENTIFIER veya ANSI_NULLS KAPALI oluşturulmuş nesne(ler) var (liste yukarıda). Filtreli indeks bu nesnelerin yazma işlemlerini bozabileceği için HİÇBİR ŞEY değiştirilmedi. Bu nesneleri ayarlar AÇIK iken yeniden oluşturun veya bana danışın.',
            1;
    END

    -- -----------------------------------------------------------------
    -- 2) KOLON
    -- -----------------------------------------------------------------
    -- NULL olabilen, varsayılansız kolon eklemek yalnızca şemayı
    -- değiştirir; var olan satırlara yazmaz.

    IF COL_LENGTH(N'dbo.siparisler', N'istek_kimligi') IS NULL
    BEGIN
        EXEC (N'ALTER TABLE dbo.siparisler ADD istek_kimligi UNIQUEIDENTIFIER NULL;');

        PRINT 'siparisler.istek_kimligi kolonu eklendi.';
    END
    ELSE
    BEGIN
        -- Önceden (elle) eklenmişse türü ve NULL olabilmesi doğru mu?
        IF NOT EXISTS
        (
            SELECT 1
            FROM sys.columns
            WHERE object_id = OBJECT_ID(N'dbo.siparisler')
              AND name = N'istek_kimligi'
              AND system_type_id = TYPE_ID(N'uniqueidentifier')
              AND is_nullable = 1
        )
        BEGIN
            ;THROW 50021,
                N'siparisler.istek_kimligi zaten var ama UNIQUEIDENTIFIER NULL değil. Hiçbir şey değiştirilmedi; kolonu kontrol edin.',
                1;
        END

        PRINT 'siparisler.istek_kimligi kolonu zaten var, değişiklik yapılmadı.';
    END

    -- -----------------------------------------------------------------
    -- 3) FİLTRELİ BENZERSİZ İNDEKS
    -- -----------------------------------------------------------------
    -- Kolon aynı batch'te eklendiği için dinamik SQL ile oluşturulur.
    -- INCLUDE: web uygulaması tekrar isteğinde bu kimlikle siparişi
    -- arar ve oturum_id + toplam_tutar okur (anahtar araması gerekmez).

    IF NOT EXISTS
    (
        SELECT 1
        FROM sys.indexes
        WHERE object_id = OBJECT_ID(N'dbo.siparisler')
          AND name = N'UX_siparisler_istek_kimligi'
    )
    BEGIN
        EXEC (N'
            CREATE UNIQUE NONCLUSTERED INDEX UX_siparisler_istek_kimligi
                ON dbo.siparisler (istek_kimligi)
                INCLUDE (oturum_id, toplam_tutar)
                WHERE istek_kimligi IS NOT NULL;');

        PRINT 'UX_siparisler_istek_kimligi oluşturuldu.';
    END
    ELSE
    BEGIN
        PRINT 'UX_siparisler_istek_kimligi zaten var, değişiklik yapılmadı.';
    END

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;

    THROW;
END CATCH;
GO

/* ---------------------------------------------------------------------
   KONTROL (betikten sonra, yalnızca okur):

   SELECT name, is_nullable, TYPE_NAME(system_type_id) AS tur
   FROM sys.columns
   WHERE object_id = OBJECT_ID(N'dbo.siparisler')
     AND name = N'istek_kimligi';

   SELECT name, is_unique, has_filter, filter_definition
   FROM sys.indexes
   WHERE object_id = OBJECT_ID(N'dbo.siparisler')
     AND name = N'UX_siparisler_istek_kimligi';

   Web'den gelen son siparişler (masaüstü siparişlerinde NULL):
   SELECT TOP 20 siparis_id, oturum_id, kaynak, durum, istek_kimligi
   FROM dbo.siparisler
   ORDER BY siparis_id DESC;
   --------------------------------------------------------------------- */
