# Çırak nasıl çalışır?

> Şefim'in menüsünü QR menüye taşıyan küçük yardımcı.
> Restoran Şefim'de bir fiyatı değiştirir, en geç bir dakika sonra QR menüde de değişmiş olur. Kimsenin bir şey yapmasına gerek kalmaz.

---

## 1. Kısaca

Restoranlar menülerini **Vega Şefim**'de tutuyor. Biz de onlara **QR menü** veriyoruz. Şimdiye kadar bir ürünün fiyatı değişince iki yerde ayrı ayrı güncellemek gerekiyordu.

**Çırak** bu işi kendisi yapıyor:

```
   Şefim                      Çırak                        QR Menü
 (kasa bilgisayarı)  ──okur──▶  (aynı bilgisayarda)  ──gönderir──▶  (internetteki sunucumuz)
```

İsmi buradan geliyor: Şefim **şef**, Çırak da onun menüsünü taşıyan **çırak**.

---

## 2. Neden araya bir program gerekiyor?

Şefim bulutta değil, restoranın **kendi bilgisayarında** çalışıyor. Bütün ürünler, fiyatlar ve adisyonlar o bilgisayardaki bir veritabanında duruyor.

QR menü ise internette, bizim sunucumuzda. Sunucumuz restoranın bilgisayarına uzanıp veri alamaz. Alabilseydi bu ciddi bir güvenlik açığı olurdu.

Bu yüzden veriyi **içeriden dışarıya** taşıyacak birine ihtiyaç var. O kişi Çırak. Şefim'in Trendyol ve Yemeksepeti bağlantıları da aynı mantıkla çalışıyor.

---

## 3. Bir dakikada ne olur?

Çırak her dakika şu turu atar:

1. **Şefim'e bakar.** Menüyü baştan sona okur: ürünler, fiyatlar, gruplar, porsiyonlar.
2. **Parmak izi alır.** Okuduğu menünün kısa bir özetini çıkarır ve geçen dakikanın özetiyle karşılaştırır.
3. **Hiçbir şey değişmediyse** sunucuya yalnızca *"buradayım, her şey aynı"* der. Bu birkaç baytlık bir mesajdır.
4. **Bir şey değiştiyse** menünün güncel halini sunucuya gönderir.
5. **Sunucu farkı bulur:** "şu ürün yeni, şunun fiyatı değişmiş, şu Şefim'den silinmiş".
6. **Restoranın ayarlarına göre** QR menüyü günceller.

> 🔧 **Teknik:** Parmak izi, menünün JSON halinin **SHA-256** özetidir. Aynı menü her zaman aynı özeti verir, tek bir kuruş değişse özet tamamen değişir. Böylece Çırak menü değişmedikçe sunucuya veri yüklemez.

---

## 4. Şefim'den neyi, nasıl okur?

Şefim'in veritabanı **Microsoft SQL Server**. Çırak ona yalnızca **okuma sorguları** (`SELECT`) gönderir.

### Bağlantıyı nereden bulur?

Şefim her bilgisayarda aynı yere kurulur. Bağlantı bilgisi şu dosyada durur:

```
C:\VEGA\Sefim\connectionstring.txt
```

Çırak bu dosyayı kendisi bulur. Bulamazsa (Şefim başka bir sürücüye kurulmuşsa) dosyayı Çırak'ın penceresine sürükleyip bırakmak yeterli. Bu bir kere yapılır.

### Hangi tablolara bakar?

| Şefim tablosu | Ne var içinde | Menüde neye dönüşür |
|---|---|---|
| `Product` | Ürün adı, grubu, fiyatı, KDV, sıra | Ürün ve grup |
| `Choice1` | Porsiyonlar (80 gr, 100 gr…) | "Porsiyon" seçimi |
| `Choice2` | Porsiyonun altındaki seçimler (pizzada Küçük / Orta / Büyük) | Seçim grubu |
| `OptionCats` | Ekstra kategorileri (Soslar…) | Seçenek başlığı |
| `Options` | Ekstralar (Mayonez +10 ₺…) | Seçenekler |
| `ProductTemplate` | Fiyat şablonu adları (PAKET…) | Panelde "hangi fiyat?" seçenekleri |
| `ProductTemplatePrice` | Şablona göre fiyatlar | Paket fiyatı seçilirse menü fiyatı |

**Hiç dokunmadıkları:** adisyonlar (`BillHeader`), ödemeler (`Payment`), müşteriler (`Customer`), kullanıcılar (`User`) ve paket platformu şifrelerinin durduğu `PaketEntegrasyon` tablosu. Çırak bu tabloları açmaz bile.

> 🔧 **Teknik:** Örnek bir sorgu:
> ```sql
> SELECT Id, ProductName, ProductGroup, Price, VatRate, [Order]
> FROM Product
> WHERE ProductGroup IN ('İÇECEKLER', 'KLASİK DÜRÜMLER', …)
> ```
> Porsiyonlar ürüne `JOIN` ile bağlanır: `Choice1.ProductId = Product.Id`.

### Şefim'i yavaşlatır mı?

Hayır. Çırak bağlanır bağlanmaz Şefim'e *"okurken hiçbir şeyi kilitleme"* der. Garson o sırada sipariş giriyor olsa bile Şefim hiçbir şey beklemez.

> 🔧 **Teknik:** `SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED; SET LOCK_TIMEOUT 5000;`
> Okuma birkaç düzine satırdan ibarettir, milisaniyeler sürer.

### Şefim'in farklı sürümleri sorun olur mu?

Olmaması için Çırak sorgu atmadan önce **hangi sütunların gerçekten var olduğuna bakar**, sorguyu ona göre kurar. Bir sütun yoksa onu atlar, hata vermez.

> 🔧 **Teknik:** Sütun listesi `INFORMATION_SCHEMA.COLUMNS` görünümünden alınır.

---

## 5. Trendyol ve Yemeksepeti kopyaları

Şefim'in içinde **44 bin** ürün satırı var ama gerçek menü bunun çok küçük bir kısmı. Geri kalanı Şefim'in paket platformları için kendi açtığı kopyalar:

| Grup | Ürün sayısı |
|---|---|
| `$Trendyol` | 24.673 |
| `$Yemeksepeti` | 18.592 |
| `$Getir` | 743 |
| `$MigrosYemek` | 610 |
| İÇECEKLER, KLASİK DÜRÜMLER, … | birkaç düzine |

Adı **`$`** ya da **`[R]`** ile başlayan gruplar Şefim'in kendi sistem gruplarıdır. Çırak bunları **varsayılan olarak almaz**. Restoran isterse panelden açabilir ama önerilmez.

---

## 6. QR menüde ne değişir, ne değişmez?

Restoran sahibi Çırak'ın ne yapacağını panelden seçer: **Ayarlar → Bağlantılar → Vega Şefim**.

| Soru | Seçenekler |
|---|---|
| Şefim'den ne alalım? | Her şeyi eşitle · Sadece yenileri ekle · Sadece fiyatlar |
| Menüde hangi fiyat görünsün? | Masa fiyatı · Paket fiyatı (veya Şefim'deki diğer şablonlar) |
| Hangi gruplar gelsin? | Şefim'deki grupların listesinden seçilir |
| Değişiklikler nasıl uygulansın? | Kendiliğinden · Önce ben bakayım |
| Şefim'den bir ürün silinirse? | Menüde gizle · Dokunma |
| Menüde aynı adlı ürün varsa? | Birleştir · Ayrı ekle |
| Yeni gelen ürünler | Hemen görünsün · Gizli gelsin |
| İsimleri düzelt | `KLASİK DÜRÜMLER` → `Klasik Dürümler` |

### Asla yapılmayanlar

Restoranın QR menüye koyduğu emek korunur:

- ❌ **Fotoğraf, açıklama, içerik ve çeviriler ezilmez.** Şefim'de bunlar yok zaten, bizde kalır.
- ❌ **Elle eklenmiş ürünlere dokunulmaz.** Şefim'de karşılığı olmayan bir ürün olduğu gibi kalır.
- ❌ **Hiçbir ürün silinmez.** En fazla gizlenir. Ürün Şefim'e geri gelirse kendiliğinden yeniden açılır.
- ❌ **Menü bir anda boşalmaz.** Şefim'den ürünlerin çoğu birden kaybolmuş görünürse (ör. veritabanında bir sorun varsa) Çırak hiçbirini gizlemez ve panelde uyarı gösterir.

### "Önce ben bakayım" modu

Bu seçilirse hiçbir değişiklik kendiliğinden uygulanmaz. Panelde önce şöyle bir özet çıkar:

> **12** yeni ürün · **5** fiyat değişecek · **7** güncellenecek · **2** gizlenecek

Restoran listeye tek tek bakar, uygunsa **"Menüye uygula"**ya basar. İlk kurulumda bu modla başlamak önerilir.

### Ürünler nasıl eşleşiyor?

Her Şefim ürününün değişmeyen bir numarası (`Id`) var. Sunucu ilk eşitlemede *"Şefim'deki 41 numaralı ürün = menüdeki Ayran"* diye not alır. Bu sayede Şefim'de ürünün adı değişse bile aynı ürün olarak tanınır.

Menüde zaten elle eklenmiş bir "Ayran" varsa kopya açılmaz, ikisi birleştirilir. Böylece fotoğrafı ve açıklaması korunur.

---

## 7. Güvenlik

| Endişe | Çözüm |
|---|---|
| Şefim'e zarar verir mi? | Hayır. Yalnızca okur, hiçbir şey yazmaz, silmez, değiştirmez. |
| Şefim'in şifresi bir yere gider mi? | Hayır. Şifre o bilgisayardan dışarı çıkmaz, sunucuya gönderilmez. |
| Şifre bilgisayarda açıkta mı durur? | Hayır. Windows'un kendi şifrelemesiyle saklanır, yalnızca o Windows kullanıcısı açabilir. Dosya başka bilgisayara kopyalansa işe yaramaz. |
| Başkası bir restoranın menüsüne veri gönderebilir mi? | Hayır. Bağlantı paneldeki **8 haneli, 15 dakika geçerli, tek kullanımlık** kodla kurulur. Sonrasında her gönderim gizli bir anahtarla yapılır. |
| Çırak'ın penceresine dışarıdan erişilebilir mi? | Hayır. Pencere yalnızca o bilgisayarın içinden açılır. İnternetteki başka siteler ona istek gönderemez. |

> 🔧 **Teknik:**
> - Şifreleme: **Windows DPAPI** (CurrentUser).
> - Sunucu anahtarın kendisini değil, yalnızca **SHA-256 özetini** saklar.
> - İletişim **HTTPS** üzerinden yapılır.
> - Çırak'ın penceresi yalnızca `127.0.0.1` adresinde çalışan gömülü bir sayfadır. Yabancı `Host`/`Origin` başlıkları reddedilir, işlem yapan istekler özel bir `X-Cirak` başlığı ister. Bunların hepsi testli.

---

## 8. Restoranda kurulum

Yaklaşık iki dakika sürer, yönetici şifresi istemez:

1. Panel → **Ayarlar → Bağlantılar → Vega Şefim** → **Çırak'ı indir**.
2. Şefim'in kurulu olduğu bilgisayarda `Cirak.exe`'ye çift tıkla.
   Windows *"bilinmeyen yayımcı"* derse: **Ek bilgi → Yine de çalıştır**.
3. Çırak Şefim'i kendisi bulur.
4. Panelde **Eşleştirme kodu al** → kodu Çırak'a yaz → **Bağla**.

Sonrasında Çırak saatin yanında küçük turuncu bir simge olarak durur ve bilgisayar her açıldığında kendiliğinden başlar. Bir sorun olursa simge griye döner ve bir kez uyarı verir.

> 🔧 **Teknik:**
> - Tek dosya, yaklaşık 160 KB.
> - **.NET Framework 4.8** ile yazıldı. Şefim de bu altyapıyı kullandığı için her Şefim bilgisayarında zaten kurulu, ek bir şey indirmek gerekmez.
> - Kendini `%LOCALAPPDATA%\Cirak` klasörüne kopyalar.
> - Windows'la başlaması için kullanıcının kendi başlangıç kaydına (`HKCU\...\Run`) yazılır, yönetici izni gerekmez.

---

## 9. Bir şey ters giderse

| Ne görürsün | Ne demek | Ne yapmalı |
|---|---|---|
| "Şefim'in veritabanına ulaşılamadı" | Şefim'in SQL Server'ı kapalı ya da henüz açılmamış | Bilgisayar yeni açıldıysa bir-iki dakika bekle. Çırak her dakika yeniden dener. |
| "Şefim şifreyi kabul etmedi" | Şefim'in şifresi değişmiş | `connectionstring.txt`'yi Çırak'a yeniden sürükle. |
| "Menü panelinden bağlantı kesilmiş" | Panelden *Bağlantıyı kes* denmiş | Panelden yeni kod al, Çırak'a yaz. |
| Panelde "Çırak çevrimdışı" | Kasa bilgisayarı kapalı ya da Çırak kapatılmış | Bilgisayarı aç, ya da Çırak'ı masaüstündeki kısayoldan başlat. |
| Soslar / ekstralar gelmiyor | `Options` tablosu tanınmamış | Çırak → Ayarlar → **Teşhis çalıştır** → Kopyala, sonucu geliştiriciye gönder. |

**Teşhis** sonucunda yalnızca tablo adları, satır sayıları ve sütun adları bulunur. Ürün bilgisi ya da şifre bulunmaz, gönül rahatlığıyla paylaşılabilir.

Ayrıca her olay şu dosyada tutulur: `%LOCALAPPDATA%\Cirak\gunluk.txt`

---

## 10. Şu anki durum (dürüst liste)

**Hazır ve testli**
- Çırak programı, sunucu tarafı ve panel.
- Çok sayıda otomatik test: menünün okunup dönüştürülmesi, güvenlik kontrolleri, sunucuyla uçtan uca eşitleme (ürün ekleme, fiyat değişikliği, Şefim'e ulaşılamama ve düzelme).

**Henüz denenmedi**
- **Gerçek bir Şefim veritabanıyla okuma.** Geliştirme bilgisayarında Şefim yok. Sorgular sahadan alınan tablo listesine göre yazıldı. İlk gerçek deneme restoranın kasa bilgisayarında yapılacak.
- **`Options` (ekstralar) tablosu.** Yapısını hiç göremedik. Çırak bilinen sütun adlarını deniyor, tanıyamazsa ekstraları atlayıp panelde not gösteriyor.
- **Windows uyarısı.** Program imzalı olmadığı için ilk açılışta *"bilinmeyen yayımcı"* uyarısı çıkıyor. Bir kod imzalama sertifikası alınırsa bu uyarı kalkar.

---

*Ayrıntılı teknik plan ve yapılacaklar listesi: `qr-menu/docs/sefim-entegrasyon/YOL-HARITASI.md`*
