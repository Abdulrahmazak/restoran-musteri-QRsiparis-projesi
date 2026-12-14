using System.Net;

namespace RestoranProjesi.Yonetim
{
    // =============================================================
    // YALNIZCA YÖNETİM UCU
    // =============================================================
    // Bu attribute'u taşıyan sayfalar yalnızca yönetim ucundan
    // (127.0.0.1:<AdminPort>) açılabilir. Başka bir uçtan gelen
    // istek, sayfa hiç yokmuş gibi 404 alır.

    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class YalnizcaYonetimUcNoktasiAttribute : Attribute
    {
    }


    public static class YonetimUcNoktasiKorumasi
    {
        // ---------------------------------------------------------
        // UseRouting() ile MapRazorPages() ARASINA eklenmeli:
        // eşleşen sayfa (endpoint) bilindikten sonra, sayfa
        // çalışmadan önce karar verir.
        //
        // Karar, isteğin GELDİĞİ YEREL PORTA göre verilir
        // (HttpContext.Connection.LocalPort). İstemci IP'si ve
        // X-Forwarded-* başlıkları KULLANILMAZ: uygulama ileride
        // aynı makinede çalışan bir tünel üzerinden dışarı
        // açıldığında tüm istekler localhost'tan geliyor gibi
        // görünür; IP kontrolü bu durumda atlatılırdı. Tünel
        // müşteri portuna bağlandığı sürece yerel port onu ele verir.
        //
        // Ek olarak yerel adresin loopback olması da istenir: yönetim
        // portu bir gün başka bir sunucu (ör. IIS) tarafından genel
        // bir arayüzde dinlenirse sayfalar yine açılmaz.
        //
        // Sayfa eşleşmesine (endpoint metadata) bakıldığı için
        // "/qrcodes", "/QRCodes/" gibi yazım farkları da kapsanır.
        // ---------------------------------------------------------

        public static IApplicationBuilder UseYonetimUcNoktasiKorumasi(
            this IApplicationBuilder app,
            int yonetimPortu)
        {
            return app.Use(async (context, next) =>
            {
                bool yonetimSayfasi =
                    context.GetEndpoint()?
                        .Metadata
                        .GetMetadata<YalnizcaYonetimUcNoktasiAttribute>()
                    != null;


                if (yonetimSayfasi &&
                    !YonetimUcundanMi(context.Connection, yonetimPortu))
                {
                    context.Response.StatusCode =
                        StatusCodes.Status404NotFound;

                    return;
                }


                await next(context);
            });
        }


        private static bool YonetimUcundanMi(
            ConnectionInfo baglanti,
            int yonetimPortu)
        {
            if (baglanti.LocalPort != yonetimPortu)
            {
                return false;
            }


            IPAddress? yerelAdres =
                baglanti.LocalIpAddress;


            if (yerelAdres == null)
            {
                return false;
            }


            if (yerelAdres.IsIPv4MappedToIPv6)
            {
                yerelAdres = yerelAdres.MapToIPv4();
            }


            return IPAddress.IsLoopback(yerelAdres);
        }
    }
}
