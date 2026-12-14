# RestoranProjesi (QR menü web uygulaması)

## Makineye özel ayarlar

Makineye özel ayarlar `RestoranProjesi/appsettings.Local.json` içine yazılır (git'e girmez).
Bu dosyadaki değerler `appsettings.json` ve `appsettings.{Environment}.json` üzerine yazar;
ortam değişkenleri ve komut satırı argümanları ise yine bu dosyanın da üzerine yazar.

Örnek:

```json
{ "PublicBaseUrl": "http://<IP>:5000" }
```
