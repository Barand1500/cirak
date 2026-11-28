# Çırak

**Vega Şefim'in menüsünü QR menüye taşıyan köprü.** Restoranın kasa bilgisayarında, saatin yanında küçük bir simge olarak çalışır.
Şefim'de ürün, fiyat, porsiyon ya da grup değişince en geç bir dakika içinde QR menü güncellenir.

- Şefim veritabanını **yalnızca okur**: hiçbir sorgu yazmaz, adisyonu kilitlemez (`READ UNCOMMITTED`).
- Tek dosya: `Cirak.exe` (~160 KB). .NET Framework 4.8 kullanır; her Şefim bilgisayarında zaten bulunur, ek kurulum yok.
- Yönetici izni istemez. Kendini `%LOCALAPPDATA%\Cirak` altına kurar, Başlat menüsü ve masaüstü kısayolu açar, Windows açılınca arka planda başlar.
- Asıl kurallar ve sunucu tarafı: `qr-menu/docs/sefim-entegrasyon/YOL-HARITASI.md`.

## Restoranda kurulum (2 dakika)

1. Yönetim paneli → **Ayarlar → Bağlantılar → Vega Şefim** → "Çırak'ı indir".
2. Şefim'in kurulu olduğu bilgisayarda `Cirak.exe`'ye çift tıklayın.
   Windows "bilinmeyen yayımcı" derse **Ek bilgi → Yine de çalıştır** (exe imzalı değil).
3. Çırak `C:\VEGA\Sefim\connectionstring.txt` dosyasını kendisi bulur. Bulamazsa dosyayı pencereye sürükleyin.
4. Panelde **Eşleştirme kodu al** → kodu Çırak'a yazın → **Bağla**. Bitti.

Ne alınacağı (tüm ürünler / sadece yeniler / sadece fiyatlar), hangi fiyat (masa / paket şablonu), hangi gruplar, silinen ürünün ne olacağı gibi seçimler **panelden** yapılır; Çırak'ta ayar yok.

## Güvenlik

- Şefim bağlantı metni (SQL şifresi içerir) ve menü anahtarı **Windows DPAPI** ile yalnızca o Windows kullanıcısının açabileceği şekilde şifrelenir. Sunucuya Şefim şifresi gitmez.
- Pencere yalnızca `127.0.0.1` üzerinde çalışan gömülü bir sayfadır. Yabancı Host/Origin reddedilir, işlem yapan uçlar `X-Cirak: 1` başlığı ister (başka web siteleri tetikleyemez). Bunların hepsinin testi var.
- Öneri: Şefim için `sa` yerine yalnızca okuma yetkili ayrı SQL kullanıcısı açıp `connectionstring.txt` kopyasında onu kullanmak. SQL Server Management Studio'da (sa ile):

  ```sql
  CREATE LOGIN cirak_okur WITH PASSWORD = 'GüçlüBirŞifre!123', CHECK_POLICY = ON;
  USE sefim;
  CREATE USER cirak_okur FOR LOGIN cirak_okur;
  ALTER ROLE db_datareader ADD MEMBER cirak_okur;
  ```

  Sonra bir metin dosyasına `Data Source=(local);Initial Catalog=sefim;User ID=cirak_okur;Password=…;` yazıp Çırak'a sürükleyin.

## Sorun giderme

| Belirti | Ne yapmalı |
|---|---|
| "Şefim'in veritabanı hizmetine ulaşılamadı" | Şefim açılıyor mu? Bilgisayar yeni açıldıysa SQL Server birkaç dakika gecikebilir; Çırak her dakika yeniden dener. |
| "Şefim veritabanı şifreyi kabul etmedi" | Şefim şifresi değişmiş. `connectionstring.txt`'yi Çırak penceresine yeniden sürükleyin (otomatik bulunduysa kendisi yeniden okur). |
| "Menü panelinden bağlantı kesilmiş" | Panelden yeni eşleştirme kodu alıp Çırak'a yazın. |
| Seçenekler gelmiyor | Çırak → Ayarlar → **Teşhis çalıştır** → "Kopyala" ile sonucu destek ekibine gönderin (ürün bilgisi ve şifre içermez). |

Günlük dosyası: `%LOCALAPPDATA%\Cirak\gunluk.txt`. Kaldırmak için: Çırak → Ayarlar → **Kaldır**.

## Geliştirici

```
Cirak/
  Cirak.csproj          tek exe, net48, WinExe (ui/ ve tepsi simgeleri gömülü kaynak)
  src/Program.cs        tek kopya kontrolü, kendini kurma, tepsi simgesi
  src/Engine.cs         dakikalık döngü: oku → özet → gönder / "değişmedi" sinyali / sorun bildir
  src/SefimReader.cs    SQL (yalnızca SELECT); sütunları INFORMATION_SCHEMA'dan bulur
  src/SnapshotBuilder.cs satırlar → sunucunun beklediği görüntü (saf, testli)
  src/SefimSource.cs    connectionstring.txt bulma/çözme, anlaşılır SQL hataları
  src/MenuApi.cs        /api/sefim/pair ve /api/sefim/push
  src/LocalServer.cs    127.0.0.1 pencere sunucusu + güvenlik kontrolleri
  src/Store.cs          ayarlar (DPAPI şifreli alanlar)
  src/Installer.cs      %LOCALAPPDATA% kurulumu, kısayollar, Windows ile başlama, kaldırma
  ui/                   pencere: "Rota" tasarımı (harita, kurye, açılış animasyonu); HTML/CSS/JS, kütüphanesiz
  design/konseptler/    seçim için çizilen 5 taslak (Fiş, Rota, Pas rayı, Sakin, Defter) ve ekran görüntüleri
  tools/make-icons.mjs  ui/logo.svg → assets/cirak.ico + tepsi PNG'leri
  tests/                birim + uçtan uca + ekran görüntüsü testleri
```

Gereken: .NET 8 SDK (net48 hedefini derler), Node (testler qr-menu backend'inin `node_modules`'ünü kullanır).

```bash
dotnet build -c Release                 # → bin/Release/net48/Cirak.exe
dotnet build tests -c Release
tests/bin/Release/net48/Cirak.Tests.exe # birim testleri
node tests/e2e.mjs                      # Çırak ↔ gerçek /api/sefim kodu (bellek içi veritabanı)
node tests/ui-shots.mjs <playwright/index.mjs>   # tests/shots/*.png
```

Yeni sürüm yayınlarken: `Cirak.csproj` içindeki `Version`/`FileVersion`/`AssemblyVersion` artırılır, exe `qr-menu/frontend/public/indir/Cirak.exe` üzerine kopyalanır. Restoranda yeni exe çalıştırılınca eskisini kapatıp yerine geçer.

### Yapılmayan/denenmeyen (dürüst liste)

- Gerçek bir Şefim SQL Server'ında okuma denenmedi (geliştirme bilgisayarında SQL Server yok). Sorgular sahadan gelen tablo/sütun listesine göre yazıldı; ilk kurulumda **Teşhis** sonucuna bakılmalı.
- `Options` tablosunun sütunları sahada görülmedi; bilinen adlar deneniyor, tanınmazsa seçenekler atlanıp panelde not çıkıyor.
- Kendini kurma, kısayollar, Windows ile başlama ve Edge uygulama penceresi gerçek kullanıcı oturumunda denenmedi (geliştirme bilgisayarını kirletmemek için). Duman testinde exe açıldı, yerel sunucu ve döngü çalıştı, `/api/quit` ile kapandı.
- Exe imzalı değil; SmartScreen uyarısı çıkar. Kod imzalama sertifikası alınırsa kaldırılır.
