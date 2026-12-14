/* =====================================================================
   WEB - Item 20: Eksik indeksler (siparisler, siparis_detay)
   =====================================================================
   NE YAPAR:
     İki nonclustered indeks ekler:

     1) IX_siparisler_oturum_id
            ON siparisler (oturum_id)
            INCLUDE (siparis_id, durum, kaynak, toplam_tutar, siparis_tarihi)

        Kullanan sorgular (hepsi "bu oturumun siparişleri"):
          WEB  (RestoranProjesi)
            - Pages/Menu.cshtml.cs  BekleyenSiparisSayisiAsync
                COUNT(*) ... WHERE oturum_id = @oturumId
                AND durum = 'onay_bekliyor'           → durum
              (sipariş transaction'ı İÇİNDE, oturum kilidi tutulurken
              çalışır; kısa sürmesi diğer masaları da hızlandırır)
          MASAÜSTÜ (RestoranGarsonApp, yalnızca okundu, değiştirilmedi)
            - FrmHesap: SELECT toplam_tutar
                FROM siparisler WITH (UPDLOCK, HOLDLOCK)
                WHERE oturum_id = @oturumId AND durum IN (...)
                → durum, toplam_tutar. İndeks yokken HOLDLOCK tüm
                tabloyu tarayıp aralık kilidi alabilir; hesap
                kapatılırken diğer masaların QR siparişleri bekler.
            - FrmHesap: SELECT siparis_id, durum, siparis_tarihi
                WHERE oturum_id = @oturumId AND durum IN (...)
            - FrmHesap: UPDATE siparisler SET durum = 'odendi'
                WHERE oturum_id = @oturumId AND durum IN (...)
            - FrmHesap: masa_oturumlari LEFT JOIN siparisler
                ON oturum_id → SUM(toplam_tutar) by durum
            - FrmQrSiparisler / FrmAktifSiparisler / DashboardFrm:
                aktif oturumlar JOIN siparisler ON oturum_id,
                filtre s.durum / s.kaynak; okunan siparis_id,
                siparis_tarihi, toplam_tutar (notlar INCLUDE
                EDİLMEDİ: NVARCHAR(500), birkaç satır için anahtar
                araması yeterli).

     2) IX_siparis_detay_siparis_id
            ON siparis_detay (siparis_id)
            INCLUDE (detay_id, urun_id, adet, birim_fiyat, mutfak_durumu)

        Kullanan sorgular ("bu siparişin satırları"):
          WEB: siparis_detay'dan OKUMAZ, yalnızca INSERT eder.
          MASAÜSTÜ:
            - FrmQrSiparisler: urun_id, adet, birim_fiyat
                WHERE d.siparis_id = @siparisId ORDER BY d.detay_id
            - FrmAktifSiparisler: detay_id, urun_id, adet,
                birim_fiyat, mutfak_durumu
                WHERE d.siparis_id = @siparisId ORDER BY d.detay_id
            - FrmAktifSiparisler: UPDATE siparis_detay
                SET mutfak_durumu = @durum WHERE siparis_id = @siparisId

     siparis_id / detay_id birincil anahtar (clustered) ise INCLUDE'da
     yazılmaları zararsızdır; SQL Server onları ikinci kez saklamaz.
     Clustered değilse (heap veya nonclustered PK) sorgular yine
     kapsanmış olur.

   ÇİFT İNDEKS OLUŞTURMAZ:
     - Aynı adla indeks varsa atlar.
     - Tabloda İLK anahtar kolonu aynı olan (siparisler: oturum_id,
       siparis_detay: siparis_id) HERHANGİ bir indeks zaten varsa
       (adı ne olursa olsun) yenisini oluşturmaz; var olan indeksin
       adını yazar. O durumda INCLUDE kolonları eksik olabilir;
       karar size kalır (bana sorabilirsiniz).
     Var olan indeksleri görmek için (yalnızca okur):

       SELECT
           OBJECT_NAME(i.object_id) AS tablo,
           i.name                   AS indeks,
           i.type_desc,
           i.is_unique,
           i.is_primary_key,
           i.filter_definition,
           STUFF((SELECT ', ' + c.name
                  FROM sys.index_columns ic
                  JOIN sys.columns c
                    ON c.object_id = ic.object_id
                   AND c.column_id = ic.column_id
                  WHERE ic.object_id = i.object_id
                    AND ic.index_id = i.index_id
                    AND ic.is_included_column = 0
                  ORDER BY ic.key_ordinal
                  FOR XML PATH('')), 1, 2, '') AS anahtar_kolonlar,
           STUFF((SELECT ', ' + c.name
                  FROM sys.index_columns ic
                  JOIN sys.columns c
                    ON c.object_id = ic.object_id
                   AND c.column_id = ic.column_id
                  WHERE ic.object_id = i.object_id
                    AND ic.index_id = i.index_id
                    AND ic.is_included_column = 1
                  FOR XML PATH('')), 1, 2, '') AS include_kolonlar
       FROM sys.indexes i
       WHERE i.object_id IN (OBJECT_ID(N'dbo.siparisler'),
                             OBJECT_ID(N'dbo.siparis_detay'))
         AND i.type > 0
       ORDER BY tablo, indeks;

   NE YAPMAZ:
     - Hiçbir satırı silmez veya değiştirmez, kolon eklemez.
     - masalar.qr_token ve masa_oturumlari için indeks EKLEMEZ
       (masa_oturumlari'nda UX_masa_oturumlari_masa_aktif zaten var;
       masalar.qr_token'daki indeksi göremediğim için tahmin
       etmedim, yukarıdaki sorguyu masalar için de çalıştırabilirsiniz).

   SIRA:
     Web veya masaüstü uygulamasından BAĞIMSIZDIR; önce veya sonra
     çalıştırılabilir. Kodlar bu indeksler olmadan da DOĞRU çalışır,
     yalnızca tablo büyüdükçe daha yavaş olur.
     İndeks oluşturulurken tablo kısa süre yazmaya kapanır (ONLINE
     seçeneği Express sürümünde yoktur). Restoran kapalıyken veya
     sakin bir saatte, yedekten sonra çalıştırın.

   Tekrar çalıştırılırsa var olan indeksleri atlar.
   Tamamı tek transaction'dır: bir adım hata verirse hiçbiri kalmaz.
   ===================================================================== */

USE RestoranProje;
GO

SET XACT_ABORT ON;
SET NOCOUNT ON;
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

    DECLARE @mevcut SYSNAME;

    -- -----------------------------------------------------------------
    -- 1) siparisler (oturum_id)
    -- -----------------------------------------------------------------

    SET @mevcut = NULL;

    SELECT TOP (1) @mevcut = i.name
    FROM sys.indexes i
    INNER JOIN sys.index_columns ic
        ON ic.object_id = i.object_id
       AND ic.index_id = i.index_id
    INNER JOIN sys.columns c
        ON c.object_id = ic.object_id
       AND c.column_id = ic.column_id
    WHERE i.object_id = OBJECT_ID(N'dbo.siparisler')
      AND
      (
          i.name = N'IX_siparisler_oturum_id'
          OR
          (
              ic.key_ordinal = 1
              AND ic.is_included_column = 0
              AND c.name = N'oturum_id'
          )
      )
    ORDER BY CASE WHEN i.name = N'IX_siparisler_oturum_id' THEN 0 ELSE 1 END;

    IF @mevcut IS NULL
    BEGIN
        CREATE NONCLUSTERED INDEX IX_siparisler_oturum_id
            ON dbo.siparisler (oturum_id)
            INCLUDE (siparis_id, durum, kaynak, toplam_tutar, siparis_tarihi);

        PRINT 'IX_siparisler_oturum_id oluşturuldu.';
    END
    ELSE
    BEGIN
        PRINT 'siparisler(oturum_id) için indeks zaten var: '
              + @mevcut + ' - yeni indeks oluşturulmadı.';
    END

    -- -----------------------------------------------------------------
    -- 2) siparis_detay (siparis_id)
    -- -----------------------------------------------------------------

    SET @mevcut = NULL;

    SELECT TOP (1) @mevcut = i.name
    FROM sys.indexes i
    INNER JOIN sys.index_columns ic
        ON ic.object_id = i.object_id
       AND ic.index_id = i.index_id
    INNER JOIN sys.columns c
        ON c.object_id = ic.object_id
       AND c.column_id = ic.column_id
    WHERE i.object_id = OBJECT_ID(N'dbo.siparis_detay')
      AND
      (
          i.name = N'IX_siparis_detay_siparis_id'
          OR
          (
              ic.key_ordinal = 1
              AND ic.is_included_column = 0
              AND c.name = N'siparis_id'
          )
      )
    ORDER BY CASE WHEN i.name = N'IX_siparis_detay_siparis_id' THEN 0 ELSE 1 END;

    IF @mevcut IS NULL
    BEGIN
        CREATE NONCLUSTERED INDEX IX_siparis_detay_siparis_id
            ON dbo.siparis_detay (siparis_id)
            INCLUDE (detay_id, urun_id, adet, birim_fiyat, mutfak_durumu);

        PRINT 'IX_siparis_detay_siparis_id oluşturuldu.';
    END
    ELSE
    BEGIN
        PRINT 'siparis_detay(siparis_id) için indeks zaten var: '
              + @mevcut + ' - yeni indeks oluşturulmadı.';
    END

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0
        ROLLBACK TRANSACTION;

    THROW;
END CATCH;
GO
