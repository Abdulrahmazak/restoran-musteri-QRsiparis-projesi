using Microsoft.Extensions.Configuration.Json;
using RestoranProjesi.Yonetim;
using System.Net;

var builder = WebApplication.CreateBuilder(args);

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

builder.Services.AddRazorPages();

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

var app = builder.Build();

// TÜM ortamlarda (Development dahil) yakalanmayan hatalar /Error
// sayfasına yönlenir; müşterinin telefonunda yığın izi, SQL metni,
// dosya yolu veya sunucu adı görünmez. Hata ayrıntısı yalnızca
// sunucu loglarına yazılır (ExceptionHandlerMiddleware loglar).
// Not: Development'ta .NET otomatik olarak DeveloperExceptionPage
// ekler; bu middleware ondan SONRA (içte) çalıştığı için hatayı
// önce o yakalar ve geliştirici sayfasına ulaşmaz.
app.UseExceptionHandler("/Error");

app.UseStaticFiles();

app.UseRouting();

// [YalnizcaYonetimUcNoktasi] sayfaları yönetim ucu dışında 404.
app.UseYonetimUcNoktasiKorumasi(ucNoktalar.AdminPort);

app.MapRazorPages();

app.Run();
