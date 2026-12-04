using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;

namespace Cirak.Tests
{
    /// <summary>
    /// Kullanım:
    ///   Cirak.Tests.exe                      → birim testleri (görüntü, bağlantı metni, yerel pencere güvenliği)
    ///   Cirak.Tests.exe e2e &lt;url&gt; &lt;kod&gt;     → tests/e2e.mjs çağırır: gerçek sunucu koduna eşleşme + gönderim
    /// </summary>
    static class Tests
    {
        static int _fail;

        static void Eq<T>(T actual, T expected, string what)
        {
            if (EqualityComparer<T>.Default.Equals(actual, expected)) Console.WriteLine("  ✓ " + what);
            else
            {
                _fail++;
                Console.WriteLine($"  ✗ {what}: beklenen <{expected}>, gelen <{actual}>");
            }
        }

        static void True(bool ok, string what) => Eq(ok, true, what);

        static int Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            var dir = Path.Combine(Path.GetTempPath(), "cirak-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Environment.SetEnvironmentVariable("CIRAK_DIR", dir); // gerçek %LOCALAPPDATA%\Cirak'a dokunma
            try
            {
                if (args.Length >= 3 && args[0] == "e2e") E2E(args[1], args[2]).GetAwaiter().GetResult();
                else if (args.Length >= 3 && args[0] == "ui") Ui(args[1], args[2]).GetAwaiter().GetResult();
                else
                {
                    InstallationMigration();
                    Builder();
                    Source();
                    Writer();
                    WaiterCalls();
                    WindowSecurity().GetAwaiter().GetResult();
                }
            }
            catch (Exception e)
            {
                _fail++;
                Console.WriteLine("  ✗ beklenmeyen hata: " + e);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
            Console.WriteLine(_fail == 0 ? "Çırak testleri geçti" : $"{_fail} test başarısız");
            return _fail == 0 ? 0 : 1;
        }

        static void InstallationMigration()
        {
            var source = Path.Combine(Store.Dir, "Cirak");
            var destination = Path.Combine(Store.Dir, "Runner");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(destination);
            var key = new Store { Token = "paired-key" };
            File.WriteAllText(Path.Combine(source, "ayarlar.json"), key.TokenProtected);
            File.WriteAllText(Path.Combine(source, "gunluk.txt"), "old log");
            File.WriteAllText(Path.Combine(source, "syscall-connectionstring.txt"), "old SQL");
            File.WriteAllText(Path.Combine(destination, "gunluk.txt"), "new log");

            Installer.CopyLegacyData(source, destination);
            Installer.CopyLegacyData(source, destination);

            var migrated = new Store { TokenProtected = File.ReadAllText(Path.Combine(destination, "ayarlar.json")) };
            Eq(migrated.Token, "paired-key", "Runner preserves the protected pairing key");
            Eq(File.ReadAllText(Path.Combine(destination, "syscall-connectionstring.txt")), "old SQL", "Runner copies the waiter call connection file");
            Eq(File.ReadAllText(Path.Combine(destination, "gunluk.txt")), "new log", "Runner preserves existing destination files");
            Eq(Path.GetFileName(Installer.InstalledExe), "Runner.exe", "Runner executable name");
        }

        /// <summary>Örnek restoranın (sahadan gelen) Şefim verisi, sadeleştirilmiş.</summary>
        public static Raw Sample(double ayran = 40)
        {
            var raw = new Raw();
            raw.Groups.AddRange(new[]
            {
                new KeyValuePair<string, int>("$Trendyol", 24673),
                new KeyValuePair<string, int>("$KUVER", 1),
                new KeyValuePair<string, int>("[R]Rezervasyon", 1),
                new KeyValuePair<string, int>("İÇECEKLER", 2),
                new KeyValuePair<string, int>("KLASİK DÜRÜMLER", 1),
                new KeyValuePair<string, int>("PIZZALAR", 1),
            });
            raw.Templates.Add(new KeyValuePair<int, string>(1, "PAKET"));
            raw.Templates.Add(new KeyValuePair<int, string>(2, "deneme"));
            raw.Products.AddRange(new[]
            {
                new PRow { Id = 41, Name = "AYRAN", Group = "İÇECEKLER", Price = ayran, Vat = 10, Code = "00000", Order = 2 },
                new PRow { Id = 40, Name = "SOĞUK ÇAY", Group = "İÇECEKLER", Price = 60, Vat = 10, Order = 1 },
                new PRow { Id = 1021, Name = "TAVUK DÖNER", Group = "KLASİK DÜRÜMLER", Price = 0, Vat = 10 },
                new PRow { Id = 76857, Name = "PİZZA", Group = "PIZZALAR", Price = 0, Vat = 10 },
            });
            raw.Choice1.AddRange(new[]
            {
                new CRow { Id = 1, ProductId = 40, Name = "ŞEFTALİ" },
                new CRow { Id = 2, ProductId = 40, Name = "MANGO ANANAS" },
                new CRow { Id = 1003, ProductId = 1021, Name = "100 GR", Price = 315, Order = 0 },
                new CRow { Id = 1002, ProductId = 1021, Name = "80 GR", Price = 275, Order = 0 },
                new CRow { Id = 1044, ProductId = 76857, Name = "BOY" },
                new CRow { Id = 1045, ProductId = 76857, Name = "ÇEŞİT" },
            });
            raw.Choice2.AddRange(new[]
            {
                new CRow { Id = 1, ProductId = 76857, Choice1Id = 1044, Name = "KÜÇÜK", Price = 200, Order = 1 },
                new CRow { Id = 3, ProductId = 76857, Choice1Id = 1044, Name = "BÜYÜK", Price = 400, Order = 3 },
                new CRow { Id = 2, ProductId = 76857, Choice1Id = 1044, Name = "ORTA", Price = 300, Order = 2 },
                new CRow { Id = 4, ProductId = 76857, Choice1Id = 1045, Name = "KARIŞIK", Order = 1 },
            });
            raw.OptionCats.Add(new OCat { Key = "c7", ProductId = 76857, Name = "SOSLAR", Min = 0, Max = 3 });
            raw.Options.Add(new ORow { Id = "90", ProductId = 76857, CatKey = "c7", Name = "MAYONEZ", Price = 10 });
            raw.Options.Add(new ORow { Id = "91", ProductId = 76857, CatKey = "c7", Name = "KETÇAP", Price = 0 });
            raw.TemplatePrices.Add(new TRow { T = 1, ProductId = 41, P = 45 });
            return raw;
        }

        static void Builder()
        {
            Console.WriteLine("Görüntü (Şefim satırları → menü verisi)");
            True(SnapshotBuilder.IsSystemGroup("$Trendyol"), "$ ile başlayan grup sistem grubu");
            True(SnapshotBuilder.IsSystemGroup(" [r]Rezervasyon"), "[R] ile başlayan grup sistem grubu");
            True(!SnapshotBuilder.IsSystemGroup("İÇECEKLER"), "normal grup");
            Eq(string.Join(",", SnapshotBuilder.WantedGroups(new[] { "$A", "B", "[R]C", "D" }, null)), "B,D", "varsayılan: sistem grupları hariç");
            Eq(string.Join(",", SnapshotBuilder.WantedGroups(new[] { "$A", "B" }, new List<string> { "$A" })), "$A", "panel seçimi geçerli");

            var withDefaults = Sample();
            withDefaults.Choice1.First(x => x.Id == 1044).IsDefault = true;
            withDefaults.Choice2.First(x => x.Id == 2).IsDefault = true;
            withDefaults.Options[0].IsDefault = true;
            var marked = J.List(SnapshotBuilder.Build(withDefaults)["products"]).Select(J.D).First(p => J.Int(p["id"]) == 76857);
            var markedChoice = J.D(J.List(marked["choices"])[0]);
            var markedSub = J.D(J.List(markedChoice["subs"])[1]);
            var markedExtra = J.D(J.List(J.D(J.List(marked["options"])[0])["items"])[0]);
            True(J.Bool(markedChoice["isDefault"]) && J.Bool(markedSub["isDefault"]) && J.Bool(markedExtra["isDefault"]), "all three default selection flags reach the snapshot");
            var snap = SnapshotBuilder.Build(Sample());
            var json = J.Ser(snap);
            var products = J.List(snap["products"]).Select(J.D).ToList();
            Eq(products.Count, 4, "4 ürün");
            Eq(string.Join(",", products.Where(p => J.Str(p["group"]) == "İÇECEKLER").Select(p => J.Str(p["name"]))), "SOĞUK ÇAY,AYRAN", "grup içinde Şefim sırası korunur");
            var doner = products.First(p => J.Int(p["id"]) == 1021);
            Eq(string.Join(",", J.List(doner["choices"]).Select(c => J.Str(J.D(c)["name"]))), "80 GR,100 GR", "porsiyonlar sıra/Id ile dizilir");
            var pizza = products.First(p => J.Int(p["id"]) == 76857);
            var boy = J.D(J.List(pizza["choices"])[0]);
            Eq(string.Join(",", J.List(boy["subs"]).Select(c => J.Str(J.D(c)["name"]))), "KÜÇÜK,ORTA,BÜYÜK", "Choice2 alt seçenekleri Choice1 altına girer");
            var sos = J.D(J.List(pizza["options"])[0]);
            var nuts = new OCat { Key = "c5", ProductId = 76860, Name = "KURUYEMİŞ", Max = 99 };
            Eq(SnapshotBuilder.FindOptionCategory(new[] { nuts }, 0, "kuruyemiş")?.Key, "c5", "Turkish category");
            Eq(SnapshotBuilder.FindOptionCategory(new[] { nuts }, 0, "5")?.Key, "c5", "category id in text");
            Eq(J.Str(sos["name"]), "SOSLAR", "seçenek kategorisi adı OptionCats'ten");
            Eq(J.Int(sos["max"]), 3, "en çok seçim");
            Eq(J.List(sos["items"]).Count, 2, "2 sos");
            var ayran = products.First(p => J.Int(p["id"]) == 41);
            Eq(J.Str(J.D(J.List(ayran["tpl"])[0])["p"]), "45", "PAKET şablon fiyatı");
            Eq(J.List(snap["groups"]).Count, 6, "grup listesi tam (sistem grupları dahil, sayılarıyla)");
            Eq(SnapshotBuilder.Hash(json), SnapshotBuilder.Hash(J.Ser(SnapshotBuilder.Build(Sample()))), "aynı veri → aynı özet");
            True(SnapshotBuilder.Hash(json) != SnapshotBuilder.Hash(J.Ser(SnapshotBuilder.Build(Sample(41)))), "fiyat değişince özet değişir");
            True(json.Contains("\"price\":40") && !json.Contains("40.00"), "fiyatlar sade sayı (40, 40.00 değil)");

            var dup = Sample();
            dup.Products.Add(new PRow { Id = 41, Name = "Kopya", Group = "İÇECEKLER" });
            dup.Products.Add(new PRow { Id = 0, Name = "Bozuk", Group = "X" });
            Eq(J.List(SnapshotBuilder.Build(dup)["products"]).Count, 4, "aynı Id ve bozuk satır atlanır");

            Eq(J.Money("12,5"), 12.5, "virgüllü sayı");
            Eq(J.Money(-3m), 0.0, "eksi fiyat 0");
            Eq(J.Int("  7 "), 7, "nvarchar sıra numarası");
            Eq(Engine.Describe(new Dictionary<string, object> { ["create"] = 2, ["price"] = 1 }), "2 yeni ürün · 1 fiyat", "özet metni");
            Eq(Engine.Describe(new Dictionary<string, object>()), "Değişiklik yok, menü Şefim ile aynı", "boş özet");
        }

        static void WaiterCalls()
        {
            var current = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["B-1"] = 0, ["b-2"] = 2 };
            var active = SefimCallWriter.ParseCalls(J.Obj(@"{""enabled"":true,""calls"":[{""table"":""b-1"",""status"":2},{""table"":""b-2"",""status"":1}]}"));
            var changed = SefimCallWriter.Changes(current, active, new Dictionary<string, int>(), out var owned);
            Eq(changed.Keys.Single(), "B-1", "preserve SQL spelling and leave the physical call untouched");
            Eq(changed["B-1"], 2, "write QR bill");
            current["B-1"] = 2;
            var waiter = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["b-1"] = 1 };
            changed = SefimCallWriter.Changes(current, waiter, owned, out var stillOwned);
            Eq(changed["B-1"], 1, "restore remaining QR waiter request");
            current["B-1"] = 1;
            var off = SefimCallWriter.ParseCalls(J.Obj(@"{""enabled"":false,""calls"":[]}"));
            changed = SefimCallWriter.Changes(current, off, stillOwned, out _);
            Eq(changed.Keys.Single(), "B-1", "clear only the status Runner wrote");
            Eq(changed["B-1"], 0, "closed QR request is cleared");
            current["B-1"] = 2;
            Eq(SefimCallWriter.Changes(current, off, stillOwned, out _).Count, 0, "preserve status changed by a physical button");
            try
            {
                SefimCallWriter.ParseCalls(J.Obj(@"{""enabled"":true}"));
                True(false, "missing snapshot must not clear calls");
            }
            catch (InvalidDataException) { True(true, "missing snapshot must not clear calls"); }
            var named = SefimCallWriter.ParseCalls(J.Obj(@"{""enabled"":true,""calls"":[{""table"":""S-1"",""status"":1}]}"));
            var legacy = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { ["s-1"] = 1 };
            Eq(SefimCallWriter.Changes(legacy, named, legacy, out _).Keys.Single(), "s-1", "previous QR row is updated to the actual Sefim spelling");
            Eq(SefimCallWriter.Changes(legacy, named, new Dictionary<string, int>(), out _).Count, 0, "do not rename an active row owned by another source");
            var target = SefimCallWriter.BuildConnection("Server=pos-test;Initial Catalog=sefim;Integrated Security=true;", "sefim.dbo.TBLSYSCALONLINE", out var table);
            Eq(table, "[sefim].[dbo].[TBLSYSCALONLINE]", "use the configured three-part table name");
            Eq(target.InitialCatalog, "sefim", "preserve the configured call database");
            Eq(target.DataSource, "pos-test", "preserve the verified SQL server");
            True(target.IntegratedSecurity, "preserve SQL authentication settings");
        }

        static void Writer()
        {
            Console.WriteLine("Sipariş yazıcı (QR → Şefim)");
            var o = QrOrder.From(J.Obj("{\"id\":7,\"ext\":\"QR-7\",\"table\":\"S-5\",\"print\":false,\"lines\":[{\"pid\":26,\"name\":\"ET DÜRÜM\",\"c1\":3,\"c2\":-1,\"options\":\"Acılı\",\"price\":350,\"qty\":2,\"comment\":\"\"}]}"));
            Eq(o.Lines.Count, 1, "sunucudan gelen sipariş okunur");
            Eq(o.Lines[0].C1, 3, "porsiyon");
            Eq(o.Print, false, "mutfak fişi ayarı");
            Eq(SefimWriter.Validate(o), null, "geçerli sipariş");
            Eq(SefimWriter.Validate(QrOrder.From(J.Obj("{\"id\":7,\"ext\":\"QR-7\",\"table\":\"\",\"lines\":[{\"pid\":1,\"price\":1,\"qty\":1}]}"))), "Şefim masa adı boş.", "masasız sipariş yazılmaz");
            Eq(SefimWriter.Validate(QrOrder.From(J.Obj("{\"id\":7,\"ext\":\"QR-7\",\"table\":\"S-1\",\"lines\":[{\"pid\":0,\"price\":1,\"qty\":1}]}"))), "Ürünün Şefim numarası yok.", "karşılıksız ürün yazılmaz");
            Eq(SefimWriter.Validate(QrOrder.From(J.Obj("{\"id\":7,\"ext\":\"X\",\"table\":\"S-1\",\"lines\":[{\"pid\":1,\"price\":1,\"qty\":1}]}"))), "Sipariş numarası geçersiz.", "tekrar koruma numarası şart");
            var sql = SefimWriter.BuildSql(2);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(sql, @"INSERT INTO (\w+) \(([^)]*)\) VALUES \((.*)\);"))
            {
                var cols = m.Groups[2].Value.Split(',').Length;
                var vals = System.Text.RegularExpressions.Regex.Replace(m.Groups[3].Value, @"\([^()]*\)", "()").Split(',').Length;
                Eq(vals, cols, m.Groups[1].Value + ": sütun ve değer sayısı tutar");
            }
            True(sql.Contains("@n1") && !sql.Contains("@n2"), "her satır için ayrı parametre");
            True(sql.Contains("ExtOrderNo = @ext") && sql.Contains("XACT_ABORT ON"), "tek işlem + tekrar koruması");
            True(!sql.Contains("ET DÜRÜM"), "veri SQL metnine karışmaz (parametre)");
        }

        static void Source()
        {
            Console.WriteLine("connectionstring.txt");
            var customRoot = Path.Combine(Store.Dir, "discovery-check");
            var invalid = Path.Combine(customRoot, "broken");
            var custom = Path.Combine(customRoot, "POS", "Sefim");
            Directory.CreateDirectory(invalid);
            Directory.CreateDirectory(custom);
            File.WriteAllText(Path.Combine(invalid, "connectionstring.txt"), "invalid");
            File.WriteAllText(Path.Combine(custom, "connectionstring.txt"), "Server=pos-test;Database=sefim;Integrated Security=true;");
            var found = SefimSource.DetectSources(new[] { invalid, custom, custom }).ToArray();
            Eq(found.Length, 1, "invalid and duplicate source skipped");
            Eq(found[0].Server, "pos-test", "custom installation source found");

            var line = "Data Source=(local);Initial Catalog=sefim;Persist Security Info=True;User ID=sa;Password=Gizli123!;";
            var f = SefimSource.Parse(line);
            Eq(f.Server, "(local)", "sunucu");
            Eq(f.Database, "sefim", "veritabanı");
            Eq(f.User, "sa", "kullanıcı");
            True(f.Conn.Contains("Application Name=Cirak"), "uygulama adı eklenir (SQL tarafında görünsün)");
            Eq(SefimSource.Describe(f.Conn), "(local) · sefim", "açıklamada şifre yok");
            True(!SefimSource.Describe(f.Conn).Contains("Gizli"), "şifre sızmaz");
            Eq(SefimSource.Parse("﻿\r\n\"" + line + "\"\r\n").Database, "sefim", "BOM, tırnak ve boş satır");
            var utf16 = new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes(line)).ToArray();
            Eq(SefimSource.Parse(SefimSource.ReadText(utf16)).Database, "sefim", "UTF-16 kaydedilmiş dosya");
            var ansi = Encoding.GetEncoding(1254).GetBytes("Data Source=KASA\\SQLEXPRESS;Initial Catalog=şefim;User ID=sa;Password=x");
            Eq(SefimSource.Parse(SefimSource.ReadText(ansi)).Database, "şefim", "ANSI (Türkçe) dosya");
            try
            {
                SefimSource.Parse("merhaba dünya");
                _fail++;
                Console.WriteLine("  ✗ alakasız dosya reddedilmeli");
            }
            catch (SefimSource.SourceError e)
            {
                True(e.Message.Contains("connectionstring.txt"), "alakasız dosyada anlaşılır hata");
            }
            Eq(MenuApi.NormalizeUrl("menu.ornek.com/"), "https://menu.ornek.com", "adres düzeltme");
            Eq(MenuApi.NormalizeUrl("http://localhost:3008/yonetim"), "http://localhost:3008", "yol atılır");
            Eq(MenuApi.NormalizeUrl("  "), "", "boş adres");
        }

        static async Task WindowSecurity()
        {
            Console.WriteLine("Yerel pencere (127.0.0.1) güvenliği");
            var engine = new Engine(new Store(), (c, g) => Sample());
            var server = new LocalServer(engine);
            server.Start(0);
            var port = server.Port;
            using (var http = new HttpClient())
            {
                var page = await http.GetAsync($"http://127.0.0.1:{port}/");
                Eq((int)page.StatusCode, 200, "pencere açılır");
                True((await page.Content.ReadAsStringAsync()).Contains("<title>Runner</title>"), "Runner title");
                True(page.Headers.GetValues("Content-Security-Policy").First().Contains("frame-ancestors 'none'"), "başka siteye gömülemez");

                var state = J.Obj(await http.GetStringAsync($"http://127.0.0.1:{port}/api/state"));
                Eq(J.Str(state["step"]), "source", "ilk adım: Şefim'i bul");

                var noHeader = await http.PostAsync($"http://127.0.0.1:{port}/api/unlink", new StringContent("{}"));
                Eq((int)noHeader.StatusCode, 403, "X-Cirak başlığı olmadan işlem yapılamaz");

                var evil = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/unlink") { Content = new StringContent("{}") };
                evil.Headers.Add("X-Cirak", "1");
                evil.Headers.Add("Origin", "https://kotu-site.com");
                Eq((int)(await http.SendAsync(evil)).StatusCode, 403, "başka siteden gelen istek reddedilir");

                var rebinding = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/api/state");
                rebinding.Headers.Host = "kotu-site.com";
                Eq((int)(await http.SendAsync(rebinding)).StatusCode, 403, "yabancı Host başlığı (DNS rebinding) reddedilir");

                var ok = new HttpRequestMessage(HttpMethod.Post, $"http://127.0.0.1:{port}/api/source/text")
                {
                    Content = new StringContent(J.Ser(new { text = "hiç alakası yok" }), Encoding.UTF8, "application/json"),
                };
                ok.Headers.Add("X-Cirak", "1");
                var bad = await http.SendAsync(ok);
                Eq((int)bad.StatusCode, 400, "yanlış dosya bırakılınca 400");
                True(J.Str(J.Obj(await bad.Content.ReadAsStringAsync())["message"]).Contains("connectionstring.txt"), "anlaşılır mesaj döner");

                Eq((int)(await http.GetAsync($"http://127.0.0.1:{port}/../ayarlar.json")).StatusCode, 404, "klasör dışına çıkılamaz");
            }
            server.Dispose();
        }

        /// <summary>Ekran görüntüsü için: pencereyi aşama aşama hazırlar (tests/ui-shots.mjs yönetir, stdin ile ilerler).</summary>
        static async Task Ui(string url, string code)
        {
            var store = new Store();
            var price = 40.0;
            var engine = new Engine(store, (c, g) => { var r = Sample(price); r.Scope = g; return r; });
            var server = new LocalServer(engine);
            server.Start(0);
            Console.WriteLine("PORT " + server.Port);
            Console.ReadLine(); // 1) Şefim'i bul ekranı çekildi
            engine.UseSource(SefimSource.Parse("Data Source=(local);Initial Catalog=sefim;User ID=sa;Password=x"), false);
            Console.WriteLine("STEP pair");
            Console.ReadLine(); // 2) eşleştirme ekranı çekildi
            await engine.PairAsync(url, code);
            await engine.SyncNowAsync();
            price = 45;
            await engine.SyncNowAsync();
            engine.Start();
            Console.WriteLine("STEP ready");
            Console.ReadLine();
            server.Dispose();
            engine.Dispose();
        }

        /// <summary>Gerçek sunucu kodu (sahte veritabanıyla) üzerinde uçtan uca: eşleş → gönder → değiştir → değişmedi → sorun.</summary>
        static async Task E2E(string url, string code)
        {
            Console.WriteLine("Uçtan uca (Çırak → menü sunucusu)");
            var price = 40.0;
            var fail = false;
            var store = new Store();
            var written = new List<QrOrder>();
            var engine = new Engine(store, (conn, groups) =>
            {
                if (fail) throw new SefimSource.SourceError("Şefim'in veritabanı hizmetine (SQL Server) ulaşılamadı.");
                var raw = Sample(price);
                raw.Scope = groups;
                return raw;
            }, (conn, o) =>
            {
                if (o.Table == "YOK") throw new SefimWriter.WriteError("Şefim'de böyle bir masa yok.", false);
                written.Add(o);
                return 233504;
            });
            store.Conn = SefimSource.Parse("Data Source=(local);Initial Catalog=sefim;User ID=sa;Password=x").Conn;
            store.SourceLabel = "test";

            try
            {
                await engine.PairAsync(url, "AAAA-AAAA");
                _fail++;
                Console.WriteLine("  ✗ yanlış kod kabul edildi");
            }
            catch (MenuApi.ApiError e)
            {
                True(e.Message.Contains("Kod"), "yanlış kod: sunucunun mesajı gösterilir");
            }
            var name = await engine.PairAsync(url, code.ToLowerInvariant());
            Eq(name, "Test Dürüm", "eşleşme: restoran adı gelir");
            True(store.HasToken, "anahtar şifreli saklandı");
            True(!File.ReadAllText(Path.Combine(Store.Dir, "ayarlar.json")).Contains("crk_"), "anahtar dosyada açık yazılmaz");

            await engine.SyncNowAsync();
            Eq(engine.Problem, "", "ilk gönderim sorunsuz");
            Eq(engine.Products, 4, "4 ürün gönderildi");
            True(engine.LastSummary.Contains("yeni ürün"), "menüye ürünler eklendi: " + engine.LastSummary);

            await engine.TickAsync();
            Eq(engine.LastSummary.Length > 0, true, "değişmedi sinyali hata vermez");

            price = 50;
            await engine.TickAsync();
            True(engine.LastSummary.Contains("1 fiyat"), "fiyat değişince menü güncellenir: " + engine.LastSummary);

            fail = true;
            await engine.TickAsync();
            True(engine.Problem.Contains("SQL Server"), "Şefim'e ulaşılamayınca sorun görünür");
            fail = false;
            await engine.TickAsync();
            Eq(engine.Problem, "", "sorun geçince düzelir");
            True(engine.RecentLog(20).Any(l => l.Text.Contains("Sorun çözüldü")), "günlükte iz kalır");

            True(engine.OrdersOn, "panelde sipariş yönü açık: Çırak bunu öğrendi");
            await engine.OrdersTickAsync();
            Eq(written.Count, 1, "bekleyen sipariş Şefim'e yazıldı");
            Eq(written[0].Table, "S-5", "doğru masa");
            Eq(written[0].Lines[0].Qty, 2, "adet");
            Eq(written[0].Lines[0].Comment, "Buzlu", "müşteri notu");
            Eq(written[0].Ext, "QR-1", "tekrar koruma numarası");
            True(engine.RecentLog(10).Any(l => l.Text.Contains("düştü")), "günlükte görünür");
            await engine.OrdersTickAsync();
            Eq(written.Count, 1, "yazılan sipariş tekrar gelmez");

            engine.SayBye();
            Console.WriteLine("E2E_DONE");
        }
    }
}
