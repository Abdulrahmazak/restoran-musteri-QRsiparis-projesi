namespace RestoranProjesi.Guvenlik
{
    // =============================================================
    // GÜVENLİK BAŞLIKLARI
    // =============================================================
    // Her cevaba (sayfalar, statik dosyalar, /Error, boş 404'ler
    // dahil) eklenir:
    //
    //   X-Content-Type-Options: nosniff
    //       Tarayıcı dosya türünü tahmin etmez.
    //   Referrer-Policy: no-referrer
    //       Menü adresindeki QR token başka sitelere (Referer
    //       başlığıyla) sızmaz.
    //   X-Frame-Options: DENY  +  CSP: frame-ancestors 'none'
    //       Sayfalar başka bir sitenin içine (iframe) gömülemez.
    //
    // Content-Security-Policy BİLEREK yalnızca frame-ancestors
    // içerir: script/style kısıtlaması yoktur, çünkü sayfalar büyük
    // satır içi (inline) CSS ve JS kullanır.
    //
    // Başlıklar OnStarting ile eklenir; böylece UseExceptionHandler
    // cevabı temizlese (Response.Clear) bile hata sayfasında da yer
    // alırlar. Pipeline'da EN BAŞTA çağrılmalıdır.

    public static class GuvenlikBasliklari
    {
        public static IApplicationBuilder UseGuvenlikBasliklari(
            this IApplicationBuilder app)
        {
            return app.Use(async (context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    IHeaderDictionary basliklar =
                        context.Response.Headers;

                    basliklar["X-Content-Type-Options"] = "nosniff";

                    basliklar["Referrer-Policy"] = "no-referrer";

                    basliklar["X-Frame-Options"] = "DENY";

                    basliklar["Content-Security-Policy"] =
                        "frame-ancestors 'none'";

                    return Task.CompletedTask;
                });


                await next(context);
            });
        }
    }
}
