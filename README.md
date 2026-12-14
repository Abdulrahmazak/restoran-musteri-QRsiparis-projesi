# RestoranProjesi (QR menü web uygulaması)

## Gereksinimler (.NET 10)

- **Derlemek için:** .NET 10 SDK. Sürüm `global.json` ile sabitlenmiştir
  (`10.0.405`, `rollForward: latestFeature`): 10.0.405 veya daha yeni bir
  10.0.4xx/10.0.5xx… SDK kullanılır. Yalnızca 10.0.1xx–10.0.3xx SDK'sı olan
  bir makinede derleme hata verir; .NET 8/9/11 SDK'ları kullanılmaz.
- **Başka bir makinede çalıştırmak için** iki yoldan biri:
  - **ASP.NET Core Runtime 10.0.x** kurulu olmalı (tercihen en son 10.0
    yaması). Yalnızca .NET Runtime yetmez; ASP.NET Core Runtime gerekir.
    .NET 8, 9 veya 11 runtime'ı bu uygulamayı çalıştırmaz. IIS arkasında
    çalıştırılacaksa "ASP.NET Core 10.0 Hosting Bundle" kurulur.
  - Ya da runtime gerektirmeyen **self-contained** yayın:
    `dotnet publish RestoranProjesi -c Release -r win-x64 --self-contained true`
    (bu durumda güvenlik yamaları için uygulamanın yeniden yayınlanması gerekir).

## Makineye özel ayarlar

Makineye özel ayarlar `RestoranProjesi/appsettings.Local.json` içine yazılır (git'e girmez).
Bu dosyadaki değerler `appsettings.json` ve `appsettings.{Environment}.json` üzerine yazar;
ortam değişkenleri ve komut satırı argümanları ise yine bu dosyanın da üzerine yazar.

Örnek:

```json
{ "PublicBaseUrl": "http://<IP>:5000" }
```

`appsettings.Local.json` yayın (`dotnet publish`) çıktısına **girmez**: canlı
makinede yayın klasörünün içinde elle oluşturulur ve güncellemelerde korunur
(bkz. [Otomatik başlatma](#otomatik-başlatma-windows-hizmeti)).

### Ürün resimleri klasörü (`UrunResimleri:Klasor`)

- **Boş (varsayılan):** resimler `wwwroot/UrunResimleri` altından sunulur
  (geliştirme ortamı, `dotnet run`).
- **Tam yol** (ör. `C:\RestoranWeb\UrunResimleri`): `/UrunResimleri/...`
  adresleri yalnızca bu klasörden sunulur. Resim adresleri ve veritabanındaki
  değerler değişmez. Masaüstü uygulamasının `WebResimKlasoru` ayarı **aynı
  klasörü** göstermelidir; yeni resimler yeniden başlatma gerekmeden görünür.
- Bu klasörden yalnızca resim dosyaları sunulur (jpg, jpeg, png, gif, bmp,
  webp). Klasörde olmayan dosya 404 döner. Ayar göreli bir yolsa ya da klasör
  yoksa uygulama yine açılır, menü resimsiz çalışır ve olay günlüğüne bir hata
  yazılır.
- `wwwroot/UrunResimleri` yayın çıktısına girmez.

## Otomatik başlatma (Windows Hizmeti)

Uygulama, bilgisayar açılınca **oturum açılmasını beklemeden** başlayan bir
Windows Hizmeti olarak çalışır:

| | |
|---|---|
| Hizmet adı | `RestoranWeb` (Gecikmeli Otomatik başlatma) |
| Hesap | `NT SERVICE\RestoranWeb` (sanal hesap: parola yok, yönetici değil) |
| Veritabanı | Windows kimlik doğrulaması; bu hesaba yalnızca gereken tablolarda izin verilir |
| Ortam | `Production` (`ASPNETCORE_ENVIRONMENT` tanımlı değilse varsayılan budur) |
| Uygulama klasörü | `C:\RestoranWeb\app` (yayın çıktısı + `appsettings.Local.json`) |
| Resim klasörü | `C:\RestoranWeb\UrunResimleri` (web ve masaüstü uygulaması ortak) |
| Loglar | Olay Görüntüleyicisi → Windows Günlükleri → Uygulama, kaynak `RestoranProjesi` |
| Çökerse | 5 sn, 10 sn, 60 sn sonra yeniden başlatılır |

Yer tutucular (kendi değerlerinizi yazın):

- `KULLANICI_ADI`: masaüstü uygulamasını çalıştıran Windows kullanıcısı
- `SUNUCU_IP`: bu bilgisayarın restoran ağındaki IP adresi
- `DEPO_KLASORU`: bu deponun bilgisayardaki klasörü
- `YAYIN_KLASORU`: `dotnet publish` çıktısının bulunduğu klasör
- `ESKI_RESIM_KLASORU`: masaüstü uygulamasının şu anki `WebResimKlasoru` değeri

> **Yönetici PowerShell** gereken adımlar işaretlenmiştir (Başlat → "PowerShell"
> → sağ tık → Yönetici olarak çalıştır). PowerShell'de `sc` başka bir komuttur:
> her zaman **`sc.exe`** yazın.

### Kurulum (kontrol listesi)

- [ ] **1. Ön koşullar.** ASP.NET Core Runtime 10.0.x kurulu
  (`dotnet --list-runtimes` çıktısında `Microsoft.AspNetCore.App 10.0.x`),
  SQL Server çalışıyor, `RestoranProje` veritabanı ve `Database/` altındaki
  betikler uygulanmış, masaüstü uygulaması kurulu.
  `ASPNETCORE_ENVIRONMENT` makine düzeyinde tanımlı **olmamalı**:

  ```powershell
  [Environment]::GetEnvironmentVariable('ASPNETCORE_ENVIRONMENT', 'Machine')   # boş olmalı
  ```

- [ ] **2. Uyku ve Windows Update.** Bilgisayar uyku/hazırda bekleme moduna
  geçerse menü açılmaz. Yönetici PowerShell:

  ```powershell
  powercfg /change standby-timeout-ac 0
  powercfg /change hibernate-timeout-ac 0
  ```

  Dizüstü bilgisayarsa ayrıca `-dc` karşılıklarını ve kapak kapatma
  eylemini ("Hiçbir şey yapma") ayarlayın. Windows Update yeniden
  başlatmalarının servis saatine denk gelmemesi için **Ayarlar → Windows
  Update → Gelişmiş seçenekler → Etkin saatler**'i restoranın açık olduğu
  saatlere göre ayarlayın. Yeniden başlatmadan sonra hizmet, oturum
  açılmadan kendiliğinden başlar (gecikmeli başlatma: yaklaşık 1-2 dakika).

- [ ] **3. Yayın.** Geliştirme bilgisayarında, `DEPO_KLASORU` içinde:

  ```powershell
  dotnet publish RestoranProjesi -c Release -o publish\RestoranWeb
  ```

  Çıktıda `appsettings.Local.json` ve `wwwroot\UrunResimleri` **olmamalı**.
  Restoran bilgisayarına bu klasör (`YAYIN_KLASORU`) olarak kopyalanır.

- [ ] **4. Klasörler ve resimler.** Yönetici PowerShell:

  ```powershell
  New-Item -ItemType Directory -Force C:\RestoranWeb\app, C:\RestoranWeb\UrunResimleri
  robocopy YAYIN_KLASORU C:\RestoranWeb\app /MIR /XF appsettings.Local.json
  robocopy ESKI_RESIM_KLASORU C:\RestoranWeb\UrunResimleri *.jpg *.jpeg *.png *.gif *.bmp *.webp
  ```

  `robocopy` 0-7 arası çıkış kodlarında başarılıdır, 8 ve üstü hatadır.
  Eski klasördeki resimleri silmeyin.

- [ ] **5. Canlı ayar dosyası.** `C:\RestoranWeb\app\appsettings.Local.json`
  dosyasını oluşturun (UTF-8):

  ```json
  {
    "PublicBaseUrl": "http://SUNUCU_IP:5000",
    "UrunResimleri": { "Klasor": "C:\\RestoranWeb\\UrunResimleri" }
  }
  ```

- [ ] **6. Olay günlüğü kaynağı.** Yönetici PowerShell:

  ```powershell
  if (-not [System.Diagnostics.EventLog]::SourceExists('RestoranProjesi')) {
      [System.Diagnostics.EventLog]::CreateEventSource('RestoranProjesi', 'Application')
  }
  ```

- [ ] **7. Hizmeti oluşturun (henüz başlatmayın).** Yönetici PowerShell:

  ```powershell
  sc.exe create RestoranWeb binPath= "C:\RestoranWeb\app\RestoranProjesi.exe" start= delayed-auto obj= "NT SERVICE\RestoranWeb" DisplayName= "Restoran QR Menu Web"
  sc.exe description RestoranWeb "QR menu web uygulamasi (5000: restoran agi, 5001: yalnizca bu bilgisayar)"
  sc.exe failure RestoranWeb reset= 86400 actions= restart/5000/restart/10000/restart/60000
  sc.exe failureflag RestoranWeb 1
  sc.exe qc RestoranWeb
  ```

  `sc.exe qc` çıktısında `START_TYPE: 2 AUTO_START (DELAYED)` ve
  `SERVICE_START_NAME: NT SERVICE\RestoranWeb` görünmelidir.

- [ ] **8. Klasör izinleri.** (Hizmet oluşturulduktan sonra; hesap ancak o
  zaman tanınır.) Yönetici PowerShell:

  ```powershell
  # Kalıtım kapatılır: yalnızca SYSTEM ve Yöneticiler tam yetkili, hizmet yalnızca okur.
  icacls C:\RestoranWeb /inheritance:r /grant:r "*S-1-5-18:(OI)(CI)F" "*S-1-5-32-544:(OI)(CI)F" "NT SERVICE\RestoranWeb:(OI)(CI)RX"
  # Masaüstü uygulaması resimleri yazar/siler.
  icacls C:\RestoranWeb\UrunResimleri /grant "KULLANICI_ADI:(OI)(CI)M"
  icacls C:\RestoranWeb\app
  icacls C:\RestoranWeb\UrunResimleri
  ```

- [ ] **9. Veritabanı izinleri.** SSMS'te, sysadmin bir hesapla, aşağıdaki
  [izin betiğini](#veritabanı-izin-betiği) çalıştırın. `db_datareader`
  **verilmez**: hizmet yalnızca web uygulamasının kullandığı tabloları
  okuyabilir (personel tablosu dahil diğer tabloları okuyamaz).

- [ ] **10. Masaüstü uygulaması.** `App.Local.config` içindeki
  `WebResimKlasoru` değerini `C:\RestoranWeb\UrunResimleri` yapın ve
  masaüstü uygulamasını yeniden açın.

- [ ] **11. Güvenlik duvarı.** Aşağıdaki
  [Güvenlik duvarı](#güvenlik-duvarı) bölümünü uygulayın.

- [ ] **12. Başlatın.** 5000/5001'i başka bir şey (Visual Studio, `dotnet run`)
  dinlemiyor olmalı:

  ```powershell
  Get-NetTCPConnection -State Listen -LocalPort 5000,5001 -ErrorAction SilentlyContinue   # boş olmalı
  Start-Service RestoranWeb      # yönetici
  Get-Service RestoranWeb        # Running
  ```

- [ ] **13. Doğrulayın.**
  - [ ] Olay günlüğünde başlangıç kayıtları (`Now listening on`,
    `Application started`) ve
    `Ürün resimleri ... sunuluyor: C:\RestoranWeb\UrunResimleri` kaydı var;
    "Error" düzeyinde kayıt yok:

    ```powershell
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'RestoranProjesi' } -MaxEvents 20 |
        Format-List TimeCreated, LevelDisplayName, Message
    ```

  - [ ] 5001 yalnızca `127.0.0.1` üzerinde, 5000 tüm arayüzlerde dinleniyor:

    ```powershell
    Get-NetTCPConnection -State Listen -LocalPort 5000,5001 | Select-Object LocalAddress, LocalPort, OwningProcess
    ```

  - [ ] Bu bilgisayarda `http://127.0.0.1:5001/QRCodes` ve
    `http://127.0.0.1:5001/UrunYonetimi` açılıyor.
  - [ ] Restoran ağındaki bir telefondan QR kod ile menü açılıyor, resimler görünüyor.
  - [ ] Telefondan `http://SUNUCU_IP:5001/` **açılmıyor** (bağlantı kurulamıyor).
  - [ ] Telefondan `http://SUNUCU_IP:5000/QRCodes` **404** dönüyor.
  - [ ] Masaüstünden resimli bir ürün eklenince resim, yeniden başlatma
    olmadan menüde görünüyor.
  - [ ] Bilgisayarı yeniden başlatın, **oturum açmayın**: 2-3 dakika içinde
    menü telefondan açılıyor.

Geliştirme bilgisayarında hizmet çalışırken Visual Studio / `dotnet run` aynı
portları kullanamaz: geliştirme sırasında `Stop-Service RestoranWeb`.

### Güncelleme (kontrol listesi)

- [ ] **1.** Geliştirme bilgisayarında doğru sürümde (commit) olduğunuzu
  kontrol edin ve yayınlayın:
  `dotnet publish RestoranProjesi -c Release -o publish\RestoranWeb`.
  Çıktıda `appsettings.Local.json` ve `wwwroot\UrunResimleri` olmamalı.
- [ ] **2.** Yayını restoran bilgisayarına `YAYIN_KLASORU` olarak kopyalayın.
- [ ] **3.** Sürüm bir veritabanı betiği gerektiriyorsa önce veritabanı
  yedeği, sonra betik (`Database/` altındaki betiğin kendi açıklamasına göre).
  Betik yeni bir tabloya erişim gerektiriyorsa izin betiğini de güncelleyin.
- [ ] **4.** Yönetici PowerShell (kesinti yalnızca kopyalama süresi kadardır):

  ```powershell
  Stop-Service RestoranWeb
  robocopy C:\RestoranWeb\app C:\RestoranWeb\app.onceki /MIR
  robocopy YAYIN_KLASORU C:\RestoranWeb\app /MIR /XF appsettings.Local.json
  Start-Service RestoranWeb
  Get-Service RestoranWeb
  ```

  `/XF appsettings.Local.json` canlı ayar dosyasını korur (`/MIR` onu silmez).
- [ ] **5.** Kurulumdaki **13. Doğrulayın** adımlarını tekrarlayın.

### Geri dönüş (kontrol listesi)

- [ ] **1.** Yönetici PowerShell:

  ```powershell
  Stop-Service RestoranWeb
  robocopy C:\RestoranWeb\app.onceki C:\RestoranWeb\app /MIR /XF appsettings.Local.json
  Start-Service RestoranWeb
  ```

- [ ] **2.** Güncellemede bir veritabanı betiği çalıştırıldıysa eski sürümün
  yeni şemayla çalışıp çalışmadığını betiğin açıklamasından kontrol edin.
- [ ] **3.** Kurulumdaki **13. Doğrulayın** adımlarını tekrarlayın.

### Kaldırma (kontrol listesi)

- [ ] **1.** Önce resimleri koruyun: masaüstü uygulamasının `WebResimKlasoru`
  değerini yeni bir klasöre çevirip `C:\RestoranWeb\UrunResimleri`
  içeriğini oraya kopyalayın.
- [ ] **2.** Yönetici PowerShell:

  ```powershell
  Stop-Service RestoranWeb
  sc.exe delete RestoranWeb
  [System.Diagnostics.EventLog]::DeleteEventSource('RestoranProjesi')
  ```

- [ ] **3.** SSMS'te veritabanı kullanıcısını ve login'i silin:

  ```sql
  USE [RestoranProje];
  DROP USER IF EXISTS [NT SERVICE\RestoranWeb];
  GO
  USE [master];
  IF SUSER_ID(N'NT SERVICE\RestoranWeb') IS NOT NULL
      DROP LOGIN [NT SERVICE\RestoranWeb];
  GO
  ```

- [ ] **4.** Artık gerekmiyorsa 5000 güvenlik duvarı kuralını silin
  (aşağıdaki "önce listele, sonra sil" yöntemiyle).
- [ ] **5.** Resimlerin kopyalandığını kontrol ettikten sonra
  `C:\RestoranWeb` klasörünü silin.

### Güvenlik duvarı

- **5000** (müşteri ucu): yalnızca **Özel (Private)** ağ profilinde açık
  olmalı. Restoran ağının Windows'ta "Özel ağ" olarak ayarlandığını kontrol
  edin (Ayarlar → Ağ ve İnternet → ağın özellikleri). Kural yoksa yönetici
  PowerShell:

  ```powershell
  New-NetFirewallRule -DisplayName 'Restoran Web 5000' -Direction Inbound -Protocol TCP -LocalPort 5000 -Profile Private -Action Allow
  ```

- **5001** (yönetim ucu): **kural eklemeyin.** Uygulama bu portu yalnızca
  `127.0.0.1` üzerinde dinler; ağdan erişilemez.

- **Eski kurallar:** Geçmişte eklenmiş, 5000'i Ortak (Public) profilde de açan
  kurallar veya Windows'un "erişime izin ver" penceresinden kalan
  `restoranprojesi.exe` program kuralları (eski `bin\Debug` veya geçici
  klasör yolları) silinmelidir. Bu pencerede "İptal" seçilirse Windows
  **engelleme** kuralı da oluşturabilir; engelleme kuralı izin kuralından
  önceliklidir. Yönetici PowerShell, **önce listeleyin**:

  ```powershell
  Get-NetFirewallRule -Direction Inbound |
      Where-Object { $_.DisplayName -like '*restoran*' } |
      ForEach-Object {
          $port = $_ | Get-NetFirewallPortFilter
          $prog = $_ | Get-NetFirewallApplicationFilter
          [pscustomobject]@{
              Ad       = $_.DisplayName
              Etkin    = $_.Enabled
              Profil   = $_.Profile
              Eylem    = $_.Action
              Protokol = $port.Protocol
              Port     = $port.LocalPort
              Program  = $prog.Program
          }
      } | Format-Table -AutoSize -Wrap
  ```

  Listede yalnızca `Restoran Web 5000` (Private, TCP 5000, Allow) kalmalıdır.
  Sonra **yalnızca listede gördüğünüz** fazlalıkları adıyla silin, örneğin:

  ```powershell
  Get-NetFirewallRule -DisplayName 'Restoran QR 5000' | Remove-NetFirewallRule
  Get-NetFirewallRule -DisplayName 'restoranprojesi.exe' | Remove-NetFirewallRule
  ```

  Ardından listeleme komutunu tekrar çalıştırıp sonucu kontrol edin.

### Veritabanı izin betiği

Web uygulamasının veritabanı erişimi (tamamı `Pages/*.cshtml.cs`):

| Tablo | İşlem | Nerede |
|---|---|---|
| `masalar` | SELECT | Menü, sipariş, QRCodes (yönetim) |
| `masa_oturumlari` | SELECT (`UPDLOCK, HOLDLOCK` ile) | Menü, sipariş |
| `urunler` | SELECT | Menü, sipariş, UrunYonetimi (yönetim) |
| `kategoriler` | SELECT | Menü, UrunYonetimi (yönetim) |
| `siparisler` | SELECT, INSERT (`OUTPUT INSERTED.siparis_id`) | Sipariş |
| `siparis_detay` | INSERT | Sipariş |

UPDATE, DELETE, EXEC (saklı yordam) yoktur; yönetim sayfaları yalnızca okur.
`UPDLOCK/HOLDLOCK` kilit ipuçları ek izin gerektirmez (SELECT yeterli);
`OUTPUT INSERTED.siparis_id` için `siparisler` üzerinde SELECT gerekir (verildi).
Web uygulamasına yeni bir sorgu eklenirse bu tablo ve betik güncellenmelidir.

Hizmet **oluşturulduktan sonra** (kurulum adım 7), SSMS'te sysadmin bir
hesapla çalıştırın. Tekrar çalıştırılabilir:

```sql
/* RestoranWeb hizmeti (NT SERVICE\RestoranWeb) için en az yetkili erişim.
   db_datareader / db_datawriter VERİLMEZ. */

USE [master];
GO
IF SUSER_ID(N'NT SERVICE\RestoranWeb') IS NULL
    CREATE LOGIN [NT SERVICE\RestoranWeb] FROM WINDOWS
        WITH DEFAULT_DATABASE = [RestoranProje];
GO

USE [RestoranProje];
GO
IF DATABASE_PRINCIPAL_ID(N'NT SERVICE\RestoranWeb') IS NULL
    CREATE USER [NT SERVICE\RestoranWeb] FOR LOGIN [NT SERVICE\RestoranWeb];
GO

GRANT SELECT ON OBJECT::dbo.masalar         TO [NT SERVICE\RestoranWeb];
GRANT SELECT ON OBJECT::dbo.masa_oturumlari TO [NT SERVICE\RestoranWeb];
GRANT SELECT ON OBJECT::dbo.urunler         TO [NT SERVICE\RestoranWeb];
GRANT SELECT ON OBJECT::dbo.kategoriler     TO [NT SERVICE\RestoranWeb];
GRANT SELECT ON OBJECT::dbo.siparisler      TO [NT SERVICE\RestoranWeb];
GRANT INSERT ON OBJECT::dbo.siparisler      TO [NT SERVICE\RestoranWeb];
GRANT INSERT ON OBJECT::dbo.siparis_detay   TO [NT SERVICE\RestoranWeb];
GO

/* Kontrol: hizmetin rolleri (yalnızca "public" olmalı) ve izinleri */
SELECT r.name AS rol
FROM sys.database_role_members AS rm
JOIN sys.database_principals AS r ON r.principal_id = rm.role_principal_id
WHERE rm.member_principal_id = DATABASE_PRINCIPAL_ID(N'NT SERVICE\RestoranWeb');

SELECT OBJECT_SCHEMA_NAME(p.major_id) AS sema,
       OBJECT_NAME(p.major_id)        AS tablo,
       p.permission_name              AS izin,
       p.state_desc                   AS durum
FROM sys.database_permissions AS p
WHERE p.grantee_principal_id = DATABASE_PRINCIPAL_ID(N'NT SERVICE\RestoranWeb')
ORDER BY tablo, izin;
GO
```
