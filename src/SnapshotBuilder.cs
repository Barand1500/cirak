using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Cirak
{
    // Şefim satırları (SQL'den okunmuş, sade hali)
    public sealed class PRow { public int Id; public string Name = ""; public string Group = ""; public double Price; public double Vat; public string Code = ""; public int Order; }
    public sealed class CRow { public int Id; public int ProductId; public int Choice1Id; public string Name = ""; public double Price; public int Order; public bool IsDefault; }
    public sealed class OCat { public string Key = ""; public int ProductId; public string Name = ""; public int Min; public int Max; public int Order; }
    public sealed class ORow { public string Id = ""; public int ProductId; public string CatKey = ""; public string CatName = ""; public bool Quantitative; public string Name = ""; public double Price; public int Order; public bool IsDefault; }
    public sealed class TGRow { public int Id; public string Name = ""; public string Prefix = ""; public int Count; }
    public sealed class TRow { public int T; public int ProductId; public int C1; public int C2; public double P; }

    public sealed class Raw
    {
        public List<KeyValuePair<string, int>> Groups = new List<KeyValuePair<string, int>>();
        public List<KeyValuePair<int, string>> Templates = new List<KeyValuePair<int, string>>();
        public List<PRow> Products = new List<PRow>();
        public List<CRow> Choice1 = new List<CRow>();
        public List<CRow> Choice2 = new List<CRow>();
        public List<OCat> OptionCats = new List<OCat>();
        public List<ORow> Options = new List<ORow>();
        public List<TRow> TemplatePrices = new List<TRow>();
        public List<TGRow> Tables = new List<TGRow>();
        public List<string> Notes = new List<string>();
        /// <summary>Hangi gruplar okundu (null = varsayılan kural)</summary>
        public List<string> Scope;
    }

    /// <summary>
    /// Şefim satırlarını sunucunun beklediği görüntüye çevirir (backend/src/lib/sefim-sync.ts → parseSnapshot).
    /// Sıra kararlıdır: aynı veri her zaman aynı JSON'u ve aynı özeti verir.
    /// </summary>
    public static class SnapshotBuilder
    {
        public const int MaxProducts = 5000;

        /// <summary>"$Trendyol", "$KUVER", "[R]Rezervasyon" gibi Şefim'in kendi grupları</summary>
        public static bool IsSystemGroup(string name)
        {
            var t = (name ?? "").TrimStart();
            return t.StartsWith("$", StringComparison.Ordinal) || t.StartsWith("[R]", StringComparison.OrdinalIgnoreCase);
        }

        public static List<string> WantedGroups(IEnumerable<string> allGroups, List<string> serverChoice)
        {
            if (serverChoice != null) return serverChoice.Distinct(StringComparer.Ordinal).ToList();
            return allGroups.Where(g => !IsSystemGroup(g)).Distinct(StringComparer.Ordinal).ToList();
        }

        static Dictionary<string, object> Item(object id, string name, double price, int order, bool isDefault)
        {
            var row = new Dictionary<string, object> { ["id"] = id, ["name"] = name, ["price"] = price, ["order"] = order };
            if (isDefault) row["isDefault"] = true;
            return row;
        }

        static Dictionary<string, object> LooseOption(ORow option)
        {
            var row = Item(option.Id, option.Name.Trim(), option.Price, option.Order, option.IsDefault);
            row["quantitative"] = option.Quantitative;
            return row;
        }

        static readonly System.Globalization.CompareInfo Turkish = System.Globalization.CultureInfo.GetCultureInfo("tr-TR").CompareInfo;

        public static OCat FindOptionCategory(IEnumerable<OCat> categories, int id, string name)
        {
            var key = id > 0 ? "c" + id : "";
            var match = categories.FirstOrDefault(c => c.Key == key);
            if (match != null || string.IsNullOrWhiteSpace(name)) return match;
            return categories.FirstOrDefault(c =>
                c.Key == "c" + name ||
                Turkish.Compare(c.Name.Trim(), name, System.Globalization.CompareOptions.IgnoreCase) == 0 ||
                string.Equals(c.Name.Trim(), name, StringComparison.OrdinalIgnoreCase));
        }

        public static Dictionary<string, object> Build(Raw raw)
        {
            var c1ByProduct = raw.Choice1.GroupBy(c => c.ProductId).ToDictionary(g => g.Key, g => g.OrderBy(c => c.Order).ThenBy(c => c.Id).ToList());
            var c2ByChoice = raw.Choice2.GroupBy(c => c.Choice1Id).ToDictionary(g => g.Key, g => g.OrderBy(c => c.Order).ThenBy(c => c.Id).ToList());
            var catMeta = raw.OptionCats.GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First());
            var optByProduct = raw.Options.GroupBy(o => o.ProductId).ToDictionary(g => g.Key, g => g.ToList());
            var tplByProduct = raw.TemplatePrices.GroupBy(t => t.ProductId).ToDictionary(g => g.Key, g => g.OrderBy(t => t.T).ThenBy(t => t.C1).ThenBy(t => t.C2).ToList());

            var products = new List<object>();
            var seen = new HashSet<int>();
            foreach (var p in raw.Products.OrderBy(p => p.Group, StringComparer.Ordinal).ThenBy(p => p.Order).ThenBy(p => p.Id))
            {
                if (products.Count >= MaxProducts) break;
                if (p.Id <= 0 || string.IsNullOrWhiteSpace(p.Name) || !seen.Add(p.Id)) continue;

                var choices = new List<object>();
                if (c1ByProduct.TryGetValue(p.Id, out var c1s))
                {
                    foreach (var c in c1s)
                    {
                        var subs = c2ByChoice.TryGetValue(c.Id, out var c2s)
                            ? c2s.Where(x => x.ProductId == 0 || x.ProductId == p.Id).Select(x => (object)Item(x.Id, x.Name.Trim(), x.Price, x.Order, x.IsDefault)).ToList()
                            : new List<object>();
                        var it = Item(c.Id, c.Name.Trim(), c.Price, c.Order, c.IsDefault);
                        it["subs"] = subs;
                        choices.Add(it);
                    }
                }

                var options = new List<object>();
                if (optByProduct.TryGetValue(p.Id, out var opts))
                {
                    foreach (var cat in opts.GroupBy(o => o.CatKey).OrderBy(g => catMeta.TryGetValue(g.Key, out var m) ? m.Order : 0).ThenBy(g => g.Key, StringComparer.Ordinal))
                    {
                        catMeta.TryGetValue(cat.Key, out var meta);
                        var name = meta?.Name ?? cat.First().CatName;
                        if (string.IsNullOrWhiteSpace(name)) name = "Seçenekler";
                        options.Add(new Dictionary<string, object>
                        {
                            ["id"] = cat.Key,
                            ["name"] = name.Trim(),
                            ["min"] = meta?.Min ?? 0,
                            ["max"] = meta?.Max ?? 0,
                            ["order"] = meta?.Order ?? 0,
                            ["items"] = cat.OrderBy(o => o.Order).ThenBy(o => o.Id, StringComparer.Ordinal)
                                .Select(o => (object)LooseOption(o))
                                .ToList(),
                        });
                    }
                }

                var tpl = tplByProduct.TryGetValue(p.Id, out var ts)
                    ? ts.Select(t => (object)new Dictionary<string, object> { ["t"] = t.T, ["c1"] = t.C1, ["c2"] = t.C2, ["p"] = t.P }).ToList()
                    : new List<object>();

                products.Add(new Dictionary<string, object>
                {
                    ["id"] = p.Id,
                    ["name"] = p.Name.Trim(),
                    ["group"] = p.Group.Trim(),
                    ["price"] = p.Price,
                    ["vat"] = p.Vat,
                    ["code"] = (p.Code ?? "").Trim(),
                    ["order"] = p.Order,
                    ["choices"] = choices,
                    ["options"] = options,
                    ["tpl"] = tpl,
                });
            }

            var notes = new List<string>(raw.Notes);
            if (raw.Products.Count > MaxProducts) notes.Add($"Seçili gruplarda {raw.Products.Count} ürün var; ilk {MaxProducts} ürün gönderildi.");

            return new Dictionary<string, object>
            {
                ["groups"] = raw.Groups.OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => (object)new Dictionary<string, object> { ["name"] = g.Key, ["count"] = g.Value }).ToList(),
                ["templates"] = raw.Templates.OrderBy(t => t.Key).Select(t => (object)new Dictionary<string, object> { ["id"] = t.Key, ["name"] = t.Value }).ToList(),
                ["products"] = products,
                ["notes"] = notes,
                ["scope"] = raw.Scope,
                ["tables"] = raw.Tables.OrderBy(t => t.Id).ThenBy(t => t.Name, StringComparer.Ordinal).Select(t => (object)new Dictionary<string, object> { ["id"] = t.Id, ["name"] = t.Name, ["prefix"] = t.Prefix, ["count"] = Math.Max(0, Math.Min(500, t.Count)) }).ToList(),
            };
        }

        public static string Hash(string json)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(json))).Replace("-", "").ToLowerInvariant();
        }

        /// <summary>Panelde gösterilecek kısa özet: "82 ürün · 9 grup"</summary>
        public static int CountProducts(Dictionary<string, object> snap) => J.List(J.Get(snap, "products")).Count;
    }
}
