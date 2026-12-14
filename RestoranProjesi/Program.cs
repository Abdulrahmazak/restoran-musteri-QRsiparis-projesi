using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Hosting.WindowsServices;
using RestoranProjesi.Guvenlik;
using RestoranProjesi.Resimler;
using RestoranProjesi.Yonetim;
using System.Net;
using System.Text.Json.Serialization;

// Windows Hizmeti olarak çalışırken (bkz. README.md) çalışma klasörü
// C:\Windows\System32 olur; içerik kökü (appsettings*.json, wwwroot)
// bu yüzden exe'nin bulunduğu klasöre sabitlenir. Hizmet DIŞINDA
// (dotnet run, Visual Studio, konsoldan exe) varsayılan davranış
// değişmez.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,

    ContentRootPath = WindowsServiceHelpers.IsWindowsService()
        ? AppContext.BaseDirectory
        : null
});

// Hizmet olarak çalışırken: başlat/durdur komutları Windows hizmet
// yöneticisinden gelir ve loglar ayrıca Windows Olay Günlüğü'ne
// (Uygulama günlüğü, kaynak: RestoranProjesi) yazılır; düzeyleri
// appsettings.json → "Logging:EventLog". Hizmet dışında hiçbir şey
// yapmaz. (İçerik kökünü DEĞİŞTİRMEZ; o yukarıda ayarlanır.)
builder.Services.AddWindowsService();

// Makineye özel ayarlar: appsettings.Local.json (git'e girmez,
// bkz. README.md). Dosya yoksa sorun değil; değişince yeniden okunur.
// appsettings.json ve appsettings.{Environment}.json'dan HEMEN SONRA
// yer alır ve onların üzerine yazar; ortam değişkenleri ve komut
// satırı argümanları ise yine bu dosyanın da üzerine yazar.
builder.Configuration.AddJsonFile(
    "appsettings.Local.json",
    optional: true,
    reloadOnChange: true);

{
    IList<IConfigurationSource> kaynaklar =
        builder.Configuration.Sources;

    IConfigurationSource yerelKaynak =
        kaynaklar[^1];

    string ortamDosyasi =
        $"appsettings.{builder.Environment.EnvironmentName}.json";

    int ortamDosyasiSirasi = -1;

    for (int i = 0; i < kaynaklar.Count - 1; i++)
    {
        if (kaynaklar[i] is JsonConfigurationSource json &&
            string.Equals(
                json.Path,
                ortamDosyasi,
                StringComparison.OrdinalIgnoreCase))
        {
            ortamDosyasiSirasi = i;
        }
    }

    // Bulunamazsa dosya en sonda kalır (yine de yüklenir).
    if (ortamDosyasiSirasi >= 0)
    {
        kaynaklar.RemoveAt(kaynaklar.Count - 1);

        kaynaklar.Insert(ortamDosyasiSirasi + 1, yerelKaynak);
    }
}

// Port numaraları appsettings.json → "Endpoints" bölümünden gelir.
UcNoktaAyarlari ucNoktalar =
    UcNoktaAyarlari.Oku(builder.Configuration);

builder.Services.AddRazorPages()
    .AddJsonOptions(options =>
    {
        // Sipariş JSON'undaki sayılar (urunId, adet, fiyat) yalnızca
        // JSON SAYISI olarak kabul edilir; "2" veya "180,00" gibi
        // metinler sayıya çevrilmez. Böylece sunucu hiçbir zaman
        // kültüre göre biçimlenmiş bir metni ayrıştırmaz.
        options.JsonSerializerOptions.NumberHandling =
            JsonNumberHandling.Strict;
    });

// Menü ve sipariş için IP / masa başına hız limiti.
// appsettings.json → "RateLimit" (bkz. Guvenlik/HizLimiti.cs).
builder.Services.AddHizLimiti(builder.Configuration);

// Buradaki Listen çağrıları launchSettings applicationUrl,
// ASPNETCORE_URLS ve --urls değerlerini geçersiz kılar; uygulama
// her zaman yalnızca bu iki uçta dinler.
builder.WebHost.ConfigureKestrel(options =>
{
    // Müşteri ucu: tüm ağ arayüzleri (QR menü).
    options.ListenAnyIP(ucNoktalar.PublicPort);

    // Yönetim ucu: YALNIZCA 127.0.0.1 (QR kodları, ürün listesi).
    options.Listen(IPAddress.Loopback, ucNoktalar.AdminPort);
});

// appsettings.json → "Security:RequireHttps" (varsayılan false).
bool httpsZorunlu =
    builder.Configuration.GetValue<bool>("Security:RequireHttps");

var app = builder.Build();

// Güvenlik başlıkları (nosniff, no-referrer, çerçeveleme yasağı).
// En başta: hata sayfası ve boş 404'ler de bu başlıkları alır.
app.UseGuvenlikBasliklari();

// TÜM ortamlarda (Development dahil) yakalanmayan hatalar /Error
// sayfasına yönlenir; müşterinin telefonunda yığın izi, SQL metni,
// dosya yolu veya sunucu adı görünmez. Hata ayrıntısı yalnızca
// sunucu loglarına yazılır (ExceptionHandlerMiddleware loglar).
// Not: Development'ta .NET otomatik olarak DeveloperExceptionPage
// ekler; bu middleware ondan SONRA (içte) çalıştığı için hatayı
// önce o yakalar ve geliştirici sayfasına ulaşmaz.
app.UseExceptionHandler("/Error");

// Security:RequireHttps = true ise HSTS + HTTPS yönlendirmesi.
// false iken (varsayılan) hiçbiri yok; LAN'da düz HTTP çalışır.
// Yönetim ucu (127.0.0.1:<AdminPort>) bilerek HARİÇ tutulur:
// yalnızca loopback'te düz HTTP dinler; oraya gelen istek başka
// bir porta yönlendirilseydi yönetim sayfaları 404 verirdi.
if (httpsZorunlu)
{
    app.UseWhen(
        context => context.Connection.LocalPort != ucNoktalar.AdminPort,
        musteriUcu =>
        {
            musteriUcu.UseHsts();

            musteriUcu.UseHttpsRedirection();
        });
}

// appsettings → "UrunResimleri:Klasor" doluysa /UrunResimleri/...
// o klasörden sunulur (bkz. Resimler/UrunResimleriKlasoru.cs);
// boşsa hiçbir şey eklenmez ve aşağıdaki wwwroot sunumu geçerlidir.
app.UseUrunResimleriKlasoru();

app.UseStaticFiles();

app.UseRouting();

// Yönlendirmeden SONRA: hangi sayfaya gidildiği bilinmeli.
// Statik dosyalar (resimler vb.) yukarıda sunulduğu için sayılmaz.
// 429 cevabı da güvenlik başlıklarını alır (en başta eklenir).
app.UseRateLimiter();

// [YalnizcaYonetimUcNoktasi] sayfaları yönetim ucu dışında 404.
app.UseYonetimUcNoktasiKorumasi(ucNoktalar.AdminPort);

app.MapRazorPages();

app.Run();
