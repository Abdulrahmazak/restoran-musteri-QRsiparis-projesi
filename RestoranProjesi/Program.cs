using RestoranProjesi.Yonetim;
using System.Net;

var builder = WebApplication.CreateBuilder(args);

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

app.UseStaticFiles();

app.UseRouting();

// [YalnizcaYonetimUcNoktasi] sayfaları yönetim ucu dışında 404.
app.UseYonetimUcNoktasiKorumasi(ucNoktalar.AdminPort);

app.MapRazorPages();

app.Run();
