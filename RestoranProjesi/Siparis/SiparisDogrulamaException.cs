namespace RestoranProjesi.Siparis
{
    // =============================================================
    // SİPARİŞ DOĞRULAMA HATASI
    // =============================================================
    // Yalnızca MÜŞTERİYE GÖSTERİLMESİ AMAÇLANAN mesajlar için
    // kullanılır (stokta yok, ürün artık aktif değil, tutar sınırı
    // vb.). Mesaj Türkçe ve kullanıcı dostu olmalı; teknik detay,
    // SQL metni veya müşterinin yazdığı serbest metin İÇERMEMELİ.
    //
    // Bu türden OLMAYAN her hata müşteriye genel mesajla döner.

    public sealed class SiparisDogrulamaException : Exception
    {
        public SiparisDogrulamaException(string musteriMesaji)
            : base(musteriMesaji)
        {
        }
    }
}
