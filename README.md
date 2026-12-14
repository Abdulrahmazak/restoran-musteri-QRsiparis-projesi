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
